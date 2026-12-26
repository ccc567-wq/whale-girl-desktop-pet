use crate::{
    config::Config,
    guard,
    native::{self, Handle, Process},
    network, Result,
};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::{
    env,
    fs::{self, File, OpenOptions},
    io::{Read, Write},
    mem::{size_of, zeroed},
    os::windows::{
        fs::OpenOptionsExt,
        io::{AsRawHandle, FromRawHandle},
        process::CommandExt,
    },
    path::{Path, PathBuf},
    process::Command,
    ptr::{null, null_mut},
};
use windows_sys::Win32::{
    Foundation::*,
    System::{Pipes::CreatePipe, Threading::*},
    UI::Shell::*,
};

#[derive(Clone, Debug, Deserialize, Serialize)]
pub enum Operation {
    SyncGuard,
    StopManagedTun(Vec<Process>),
    CleanGuard,
    EnableTun(String),
    DisableTun(String),
    RestartWifi(String),
    ClearDns,
}
#[derive(Deserialize, Serialize)]
#[serde(deny_unknown_fields)]
struct Request {
    caller: Process,
    issued: i64,
    id: String,
    reply: usize,
    operation: Operation,
}
#[derive(Deserialize, Serialize)]
struct Reply {
    ok: bool,
    message: String,
}
struct Temp(PathBuf);
impl Drop for Temp {
    fn drop(&mut self) {
        let _ = fs::remove_file(&self.0);
    }
}
pub fn invoke(c: &Config, operation: Operation) -> Result<()> {
    unsafe {
        let (mut rd, mut wr) = (null_mut(), null_mut());
        native::check(CreatePipe(&mut rd, &mut wr, null(), 8192))?;
        let mut reader = File::from_raw_handle(rd);
        let writer = File::from_raw_handle(wr);
        let id = uuid::Uuid::new_v4().to_string();
        let path = env::temp_dir().join(format!("V2NP-{id}.json"));
        let request = Request {
            caller: native::current()?,
            issued: chrono::Utc::now().timestamp(),
            id,
            reply: writer.as_raw_handle() as usize,
            operation,
        };
        let data = serde_json::to_vec(&request)?;
        let mut f = OpenOptions::new()
            .create_new(true)
            .write(true)
            .share_mode(1)
            .open(&path)?;
        let tmp = Temp(path);
        f.write_all(&data)?;
        f.sync_all()?;
        drop(f);
        let hash = format!("{:x}", Sha256::digest(&data));
        let exe = native::wide(env::current_exe()?);
        let verb = native::wide("runas");
        let args = native::wide(format!(
            "--action worker --request \"{}\" --hash {hash}",
            tmp.0.display()
        ));
        let mut info: SHELLEXECUTEINFOW = zeroed();
        info.cbSize = size_of::<SHELLEXECUTEINFOW>() as _;
        info.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC;
        info.lpFile = exe.as_ptr();
        info.lpVerb = verb.as_ptr();
        info.lpParameters = args.as_ptr();
        if let Err(e) = native::check(ShellExecuteExW(&mut info)) {
            if e.raw_os_error() == Some(1223) {
                return Err("已取消 Windows 授权，未执行本次管理员操作".into());
            }
            return Err(e.into());
        }
        let h = Handle::new(info.hProcess)?;
        if WaitForSingleObject(h.0, (c.worker_timeout_seconds * 1000) as _) != WAIT_OBJECT_0 {
            return Err("机器操作超时，需重新诊断当前状态".into());
        }
        let mut code = 1;
        native::check(GetExitCodeProcess(h.0, &mut code))?;
        drop(writer);
        let mut result = String::new();
        reader.read_to_string(&mut result)?;
        let reply: Reply = serde_json::from_str(&result)
            .map_err(|_| format!("Worker 未返回有效结果，退出码 {code}"))?;
        if !reply.ok || code != 0 {
            return Err(reply.message.into());
        }
        Ok(())
    }
}
fn netsh(name: &str, on: bool) -> Result<()> {
    let ok = Command::new(native::system_tool("netsh.exe")?)
        .creation_flags(0x08000000)
        .args([
            "interface",
            "set",
            "interface",
            &format!("name={name}"),
            if on {
                "admin=enabled"
            } else {
                "admin=disabled"
            },
        ])
        .output()?
        .status
        .success();
    if !ok {
        return Err("netsh 修改接口失败".into());
    }
    Ok(())
}
pub const INSTALLED: &str = r"C:\Program Files\v2rayN\v2rayN.exe";
fn installed_stack(owned: &[Process]) -> bool {
    let root = Path::new(INSTALLED).parent().unwrap();
    owned.iter().filter(|p| p.name == "v2rayn.exe").count() == 1
        && owned.iter().all(|p| {
            let rel = match p.name.as_str() {
                "v2rayn.exe" => "v2rayN.exe",
                "sing-box.exe" => r"bin\sing_box\sing-box.exe",
                "xray.exe" => r"bin\xray\xray.exe",
                "mihomo.exe" => r"bin\mihomo\mihomo.exe",
                _ => return false,
            };
            p.executable_path
                .as_os_str()
                .eq_ignore_ascii_case(root.join(rel).as_os_str())
        })
}
pub fn start_tun(path: &Path) -> Result<()> {
    if !path
        .as_os_str()
        .eq_ignore_ascii_case(std::ffi::OsStr::new(INSTALLED))
    {
        return Err("请从 v2rayN 启动 TUN，再刷新面板".into());
    }
    let file = native::wide(INSTALLED);
    let dir = native::wide(Path::new(INSTALLED).parent().unwrap());
    let verb = native::wide("runas");
    unsafe {
        let mut info: SHELLEXECUTEINFOW = zeroed();
        info.cbSize = size_of::<SHELLEXECUTEINFOW>() as _;
        info.fMask = SEE_MASK_NOASYNC;
        info.lpVerb = verb.as_ptr();
        info.lpFile = file.as_ptr();
        info.lpDirectory = dir.as_ptr();
        info.nShow = 1;
        if let Err(e) = native::check(ShellExecuteExW(&mut info)) {
            if e.raw_os_error() == Some(1223) {
                return Err("已取消 Windows 授权，未启动 TUN".into());
            }
            return Err(e.into());
        }
    }
    Ok(())
}

fn execute(c: &Config, op: &Operation) -> Result<()> {
    match op {
        Operation::StopManagedTun(expected) => {
            // Only the installed TUN stack, never an arbitrary PID, path or command.
            let (owned, other) = crate::diagnostics::inventory(c)?;
            if !other.is_empty() || owned != *expected || !installed_stack(&owned) {
                return Err("v2rayN 进程或安装位置已变化，请重新检查".into());
            }
            for p in &owned {
                native::stop(p, c.client_exit_seconds.min(5))?;
            }
            Ok(())
        }
        Operation::SyncGuard => guard::invoke_guard_sync(c),
        Operation::CleanGuard => guard::invoke_guard_cleanup(),
        Operation::ClearDns => {
            let out = Command::new(native::system_tool("ipconfig.exe")?)
                .creation_flags(0x08000000)
                .arg("/flushdns")
                .output()?;
            if !out.status.success() {
                return Err("刷新 DNS 失败".into());
            }
            Ok(())
        }
        Operation::EnableTun(id) | Operation::DisableTun(id) | Operation::RestartWifi(id) => {
            let uuid = uuid::Uuid::parse_str(id)?.to_string();
            let a = network::adapters(c)?
                .into_iter()
                .find(|a| a.interface_guid == uuid)
                .ok_or("目标网卡已变化")?;
            match op {
                Operation::RestartWifi(_)
                    if a.wifi
                        && a.status == "Up"
                        && c.allow_wifi_restart
                        && (c.wifi_adapter_allow_list.is_empty()
                            || c.wifi_adapter_allow_list
                                .iter()
                                .any(|n| n.eq_ignore_ascii_case(&a.name))) =>
                {
                    netsh(&a.name, false)?;
                    netsh(&a.name, true)
                }
                Operation::EnableTun(_) if a.tun => netsh(&a.name, true),
                Operation::DisableTun(_)
                    if a.tun && native::processes(&["sing-box.exe"])?.is_empty() =>
                {
                    netsh(&a.name, false)
                }
                _ => Err("网卡身份、共享状态或策略阻止此操作".into()),
            }
        }
    }
}
pub fn run(path: &Path, expected: &str) -> Result<()> {
    if !native::elevated()? || expected.len() != 64 {
        return Err("Worker 凭据无效".into());
    }
    let mut data = Vec::new();
    File::open(path)?.take(16385).read_to_end(&mut data)?;
    if data.len() > 16384 || format!("{:x}", Sha256::digest(&data)) != expected {
        return Err("请求摘要不匹配".into());
    }
    let r: Request = serde_json::from_slice(&data)?;
    let id = uuid::Uuid::parse_str(&r.id)?;
    if path.file_name().and_then(|s| s.to_str()) != Some(&format!("V2NP-{id}.json"))
        || !(0..=120).contains(&(chrono::Utc::now().timestamp().saturating_sub(r.issued)))
    {
        return Err("请求名称或有效期无效".into());
    }
    let parent = native::open(r.caller.pid, PROCESS_DUP_HANDLE | native::SYNCHRONIZE_RIGHT)?;
    let me = native::current()?;
    if native::identity(parent.0)? != r.caller
        || !native::same_user(&me, &r.caller)
        || me.executable_path != r.caller.executable_path
        || unsafe { WaitForSingleObject(parent.0, 0) } != WAIT_TIMEOUT
    {
        return Err("调用进程身份、会话或启动时间不匹配".into());
    }
    let mut h = null_mut();
    unsafe {
        native::check(DuplicateHandle(
            parent.0,
            r.reply as _,
            GetCurrentProcess(),
            &mut h,
            0,
            0,
            DUPLICATE_SAME_ACCESS,
        ))?
    }
    let mut reply = unsafe { File::from_raw_handle(h) };
    let result = (|| {
        let _lease = native::mutex(r"Local\V2NetPanel-Worker")?;
        execute(&Config::load()?, &r.operation)
    })();
    let msg = result
        .as_ref()
        .err()
        .map(|e| e.to_string().chars().take(700).collect())
        .unwrap_or_default();
    serde_json::to_writer(
        &mut reply,
        &Reply {
            ok: result.is_ok(),
            message: msg,
        },
    )?;
    reply.flush()?;
    result
}
