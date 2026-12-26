use crate::{
    config::{Config, GuardMode},
    native, Result,
};
use chrono::Local;
use serde::Serialize;
use std::{
    env,
    fs::{self, File, OpenOptions},
    io::{self, Read, Seek, SeekFrom, Write},
    path::PathBuf,
    thread,
    time::Duration,
};
use winreg::{enums::*, RegKey};

const PREFS: &str = r"Software\WhalePetNetworkPanel";
const RUN: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
const PANEL: &str = "WhalePetNetworkPanel";
pub const INET: &str = r"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
pub fn change_lock() -> Result<Vec<native::Mutex>> {
    let mut locks = Vec::new();
    match native::mutex(r"Global\V2NetPanel-Change") {
        Ok(lock) => locks.push(lock),
        Err(e)
            if e.downcast_ref::<io::Error>()
                .is_some_and(|e| e.kind() == io::ErrorKind::PermissionDenied) => {}
        Err(e) => return Err(e),
    }
    locks.push(native::mutex(r"Local\V2NetPanel-Change")?);
    Ok(locks)
}
fn read_key(path: &str) -> Result<Option<RegKey>> {
    match RegKey::predef(HKEY_CURRENT_USER).open_subkey(path) {
        Ok(k) => Ok(Some(k)),
        Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(e.into()),
    }
}
pub fn optional<T: winreg::types::FromRegValue>(key: &RegKey, name: &str) -> Result<Option<T>> {
    match key.get_value(name) {
        Ok(s) => Ok(Some(s)),
        Err(e) if e.kind() == io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(e.into()),
    }
}
fn value(key: &Option<RegKey>, name: &str) -> Result<Option<String>> {
    let Some(k) = key else { return Ok(None) };
    match optional::<String>(k, name) {
        Ok(v) => Ok(v),
        Err(_) => Ok(optional::<u32>(k, name)?.map(|n| n.to_string())),
    }
}
#[derive(Serialize, Clone, Debug, Default)]
#[serde(rename_all = "PascalCase")]
pub struct State {
    pub desired_mode: String,
    pub managed_port: Option<u16>,
    pub managed_tun_guid: Option<String>,
    pub guard_mode: Option<GuardMode>,
    pub watch_enabled: bool,
    pub startup_matches: bool,
    #[serde(skip)]
    pub registration: &'static str,
}
fn startup() -> Result<String> {
    Ok(format!(
        "\"{}\" --action watch",
        env::current_exe()?.display()
    ))
}
// A matching command describes registration only. It never authorizes a write.
fn registration(
    command: Option<&str>,
    current: &str,
    exe: &std::path::Path,
    system: &std::path::Path,
) -> &'static str {
    let Some(cmd) = command else {
        return "未登记登录项";
    };
    if cmd == current {
        return "登录项指向当前程序";
    }
    if let Some(root) = exe.parent().and_then(|dir| dir.parent()) {
        let shell = system.join(r"WindowsPowerShell\v1.0\powershell.exe");
        let entry = root.join(r"脚本软件\网络控制面板.ps1");
        let legacy = format!(
            r#""{}" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{}" -Action Watch"#,
            shell.display(),
            entry.display()
        );
        if cmd.eq_ignore_ascii_case(&legacy) {
            return "登录项指向旧版脚本";
        }
    }
    "同名登录项待核对"
}
impl State {
    pub fn read(c: &Config) -> Result<Self> {
        Self::read_inner(c, false)
    }
    pub fn for_panel(c: &Config) -> Result<Self> {
        Self::read_inner(c, true)
    }
    fn read_inner(c: &Config, describe: bool) -> Result<Self> {
        let k = read_key(PREFS)?;
        let mode = value(&k, "DesiredMode")?
            .or(value(&k, "Mode")?)
            .unwrap_or_default();
        let guard = value(&k, "GuardMode")?
            .and_then(|v| serde_json::from_value(serde_json::Value::String(v)).ok())
            .unwrap_or(c.guard_mode);
        let registered = value(&read_key(RUN)?, PANEL)?;
        let current = startup()?;
        let registration = if describe {
            match (native::system_tool(""), env::current_exe()) {
                (Ok(system), Ok(exe)) => {
                    registration(registered.as_deref(), &current, &exe, &system)
                }
                _ => "登录项归属未知",
            }
        } else {
            ""
        };
        Ok(Self {
            desired_mode: if ["Proxy", "Direct"].contains(&mode.as_str()) {
                mode
            } else {
                "Unset".into()
            },
            managed_port: value(&k, "ManagedPort")?
                .and_then(|p| p.parse().ok())
                .filter(|&p| p != 0),
            managed_tun_guid: value(&k, "ManagedTunGuid")?
                .and_then(|s| uuid::Uuid::parse_str(&s).ok())
                .map(|id| id.to_string()),
            guard_mode: Some(guard),
            watch_enabled: value(&k, "WatchEnabled")?.as_deref() == Some("1"),
            startup_matches: registered.as_deref() == Some(&current),
            registration,
        })
    }
}
pub fn set(name: &str, val: &str) -> Result<()> {
    RegKey::predef(HKEY_CURRENT_USER)
        .create_subkey(PREFS)?
        .0
        .set_value(name, &val)?;
    Ok(())
}
pub fn watch_enabled(on: bool, c: &Config) -> Result<()> {
    let _locks = change_lock()?;
    let previous = State::read(c)?;
    let key = RegKey::predef(HKEY_CURRENT_USER).create_subkey(RUN)?.0;
    let old: Option<String> = optional(&key, PANEL)?;
    if old.is_some() && !previous.startup_matches {
        return Err("同名登录项指向其他程序，请先核对".into());
    }
    if on {
        key.set_value(PANEL, &startup()?)?
    } else if old.is_some() {
        key.delete_value(PANEL)?
    }
    let result = (|| -> Result<()> {
        set("WatchEnabled", if on { "1" } else { "0" })?;
        if on {
            std::process::Command::new(env::current_exe()?)
                .args(["--action", "watch"])
                .spawn()?;
        }
        Ok(())
    })();
    if result.is_err() {
        if let Some(old) = old {
            key.set_value(PANEL, &old)?
        } else if on {
            key.delete_value(PANEL)?
        }
        set(
            "WatchEnabled",
            if previous.watch_enabled { "1" } else { "0" },
        )?
    }
    result
}
fn directory() -> Result<PathBuf> {
    Ok(PathBuf::from(env::var_os("LOCALAPPDATA").ok_or("缺少 LOCALAPPDATA")?).join(PANEL))
}
fn writable() -> Result<PathBuf> {
    let dir = directory()?;
    fs::create_dir_all(&dir)?;
    Ok(dir)
}
fn retry<T>(mut f: impl FnMut() -> io::Result<T>) -> io::Result<T> {
    for _ in 0..4 {
        match f() {
            Err(e) if matches!(e.raw_os_error(), Some(32 | 33)) => {
                thread::sleep(Duration::from_millis(50))
            }
            r => return r,
        }
    }
    f()
}
pub fn log(msg: &str) -> Result<()> {
    let path = writable()?.join("panel.log");
    let line = format!("{}  {}\r\n", Local::now().format("%Y-%m-%d %H:%M:%S"), msg);
    retry(|| {
        OpenOptions::new()
            .create(true)
            .append(true)
            .open(&path)?
            .write_all(line.as_bytes())
    })?;
    Ok(())
}
pub fn tail() -> Result<String> {
    let path = directory()?.join("panel.log");
    let bytes = retry(|| {
        let mut f = match File::open(&path) {
            Ok(f) => f,
            Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(Vec::new()),
            Err(e) => return Err(e),
        };
        let size = f.metadata()?.len();
        let start = size.saturating_sub(16384);
        f.seek(SeekFrom::Start(start))?;
        let mut b = Vec::with_capacity((size - start) as usize + 1);
        f.read_to_end(&mut b)?;
        Ok(b)
    })?;
    Ok(last_lines(&bytes))
}
fn last_lines(bytes: &[u8]) -> String {
    let s = String::from_utf8_lossy(bytes);
    let mut lines = s.lines().rev().take(80).collect::<Vec<_>>();
    lines.reverse();
    lines.join("\n")
}
pub fn snapshot(s: &impl Serialize) -> Result<()> {
    let dir = writable()?;
    let tmp = dir.join(format!("{}.tmp", uuid::Uuid::new_v4()));
    let result = (|| -> Result<()> {
        let mut f = File::create_new(&tmp)?;
        serde_json::to_writer_pretty(&mut f, s)?;
        f.sync_all()?;
        drop(f);
        retry(|| fs::rename(&tmp, dir.join("last-snapshot.json")))?;
        Ok(())
    })();
    if result.is_err() {
        let _ = fs::remove_file(tmp);
    }
    result
}
pub fn export(d: &impl Serialize) -> Result<PathBuf> {
    let dir = writable()?;
    let logs = tail()?;
    loop {
        let path = dir.join(format!("diag-{}.txt", Local::now().format("%Y%m%d-%H%M%S")));
        match File::create_new(&path) {
            Ok(mut f) => {
                serde_json::to_writer_pretty(&mut f, d)?;
                write!(f, "\r\n最近日志\r\n{logs}")?;
                return Ok(path);
            }
            Err(e) if e.kind() == io::ErrorKind::AlreadyExists => {
                thread::sleep(Duration::from_millis(200))
            }
            Err(e) => return Err(e.into()),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::Path;

    #[test]
    fn log_tail_matches_original_across_line_endings_and_truncation() {
        for input in [
            vec![],
            vec![b'\n'; 16384],
            b"\xffa\r\nb\r\nc\n\n".to_vec(),
            "测试\n\r\n".repeat(100).into_bytes(),
            (0..350)
                .map(|i| format!("{i}\r\n"))
                .collect::<String>()
                .into_bytes(),
        ] {
            let s = String::from_utf8_lossy(&input);
            let lines = s.lines().collect::<Vec<_>>();
            assert_eq!(
                last_lines(&input),
                lines[lines.len().saturating_sub(80)..].join("\n")
            );
        }
    }

    #[test]
    fn startup_descriptions_require_the_expected_command() {
        let exe = Path::new(r"C:\test\输出\panel.exe");
        let system = Path::new(r"C:\Windows\System32");
        let current = r#""C:\test\输出\panel.exe" --action watch"#;
        let legacy = r#""C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "C:\test\脚本软件\网络控制面板.ps1" -Action Watch"#;
        let describe = |cmd: Option<&str>| registration(cmd, current, exe, system);
        assert_eq!(describe(None), "未登记登录项");
        assert_eq!(describe(Some(current)), "登录项指向当前程序");
        assert_eq!(describe(Some(legacy)), "登录项指向旧版脚本");
        for other in [
            legacy.replace("test", "other"),
            format!("{legacy} extra"),
            current.replace("watch", "panel"),
        ] {
            assert_eq!(describe(Some(&other)), "同名登录项待核对");
        }
    }
}
