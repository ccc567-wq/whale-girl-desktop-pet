use crate::Result;
use serde::{Deserialize, Serialize};
use std::{
    ffi::{c_void, OsStr, OsString},
    io,
    mem::{size_of, zeroed},
    os::windows::ffi::{OsStrExt, OsStringExt},
    path::PathBuf,
    ptr::{null, null_mut},
};
use windows_sys::Win32::System::RemoteDesktop::ProcessIdToSessionId;
use windows_sys::Win32::{
    Foundation::*,
    Security::{Authorization::ConvertSidToStringSidW, *},
    System::{Diagnostics::ToolHelp::*, SystemInformation::GetSystemDirectoryW, Threading::*},
    UI::WindowsAndMessaging::*,
};

pub fn wide(s: impl AsRef<OsStr>) -> Vec<u16> {
    s.as_ref().encode_wide().chain(Some(0)).collect()
}
pub unsafe fn string(p: *const u16) -> String {
    if p.is_null() {
        return String::new();
    }
    let mut n = 0;
    while *p.add(n) != 0 {
        n += 1
    }
    String::from_utf16_lossy(std::slice::from_raw_parts(p, n))
}
pub fn check(ok: i32) -> io::Result<()> {
    if ok == 0 {
        Err(io::Error::last_os_error())
    } else {
        Ok(())
    }
}
pub struct Handle(pub HANDLE);
impl Handle {
    pub fn new(h: HANDLE) -> io::Result<Self> {
        if h.is_null() || h == INVALID_HANDLE_VALUE {
            Err(io::Error::last_os_error())
        } else {
            Ok(Self(h))
        }
    }
}
impl Drop for Handle {
    fn drop(&mut self) {
        unsafe {
            CloseHandle(self.0);
        }
    }
}
pub fn system_tool(name: &str) -> Result<PathBuf> {
    let mut buf = [0u16; 32768];
    let n = unsafe { GetSystemDirectoryW(buf.as_mut_ptr(), buf.len() as u32) } as usize;
    if n == 0 || n >= buf.len() {
        return Err(io::Error::last_os_error().into());
    }
    Ok(PathBuf::from(OsString::from_wide(&buf[..n])).join(name))
}
pub fn buffer(bytes: u32) -> Vec<usize> {
    vec![0; (bytes as usize).div_ceil(size_of::<usize>())]
}
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Process {
    pub name: String,
    pub pid: u32,
    pub session_id: u32,
    pub owner_sid: String,
    pub creation_time: u64,
    pub executable_path: PathBuf,
}
pub fn open(pid: u32, rights: u32) -> io::Result<Handle> {
    Handle::new(unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | rights, 0, pid) })
}
pub fn token(h: HANDLE) -> Result<Handle> {
    unsafe {
        let mut t = null_mut();
        check(OpenProcessToken(h, TOKEN_QUERY, &mut t))?;
        Ok(Handle::new(t)?)
    }
}
pub fn elevated() -> Result<bool> {
    unsafe {
        let t = token(GetCurrentProcess())?;
        let mut v: TOKEN_ELEVATION = zeroed();
        let mut n = 0;
        check(GetTokenInformation(
            t.0,
            TokenElevation,
            &mut v as *mut _ as _,
            size_of::<TOKEN_ELEVATION>() as _,
            &mut n,
        ))?;
        Ok(v.TokenIsElevated != 0)
    }
}
pub fn identity(h: HANDLE) -> Result<Process> {
    unsafe {
        let pid = GetProcessId(h);
        let mut session = 0;
        check(ProcessIdToSessionId(pid, &mut session))?;
        let mut path = vec![0u16; 32768];
        let mut n = path.len() as u32;
        check(QueryFullProcessImageNameW(h, 0, path.as_mut_ptr(), &mut n))?;
        let executable_path = PathBuf::from(OsString::from_wide(&path[..n as usize]));
        let mut times = [FILETIME {
            dwLowDateTime: 0,
            dwHighDateTime: 0,
        }; 4];
        let p = times.as_mut_ptr();
        check(GetProcessTimes(h, p, p.add(1), p.add(2), p.add(3)))?;
        let t = token(h)?;
        n = 0;
        GetTokenInformation(t.0, TokenUser, null_mut(), 0, &mut n);
        let mut data = buffer(n);
        check(GetTokenInformation(
            t.0,
            TokenUser,
            data.as_mut_ptr() as _,
            n,
            &mut n,
        ))?;
        let mut sid = null_mut();
        check(ConvertSidToStringSidW(
            (*(data.as_ptr() as *const TOKEN_USER)).User.Sid,
            &mut sid,
        ))?;
        let owner_sid = string(sid);
        LocalFree(sid as _);
        Ok(Process {
            name: executable_path
                .file_name()
                .unwrap_or_default()
                .to_string_lossy()
                .to_lowercase(),
            pid,
            session_id: session,
            owner_sid,
            creation_time: ((times[0].dwHighDateTime as u64) << 32) | times[0].dwLowDateTime as u64,
            executable_path,
        })
    }
}
pub fn current() -> Result<Process> {
    identity(unsafe { GetCurrentProcess() })
}
pub fn processes(names: &[&str]) -> Result<Vec<(u32, String)>> {
    unsafe {
        let h = Handle::new(CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0))?;
        let mut row: PROCESSENTRY32W = zeroed();
        row.dwSize = size_of::<PROCESSENTRY32W>() as _;
        check(Process32FirstW(h.0, &mut row))?;
        let mut list = Vec::new();
        loop {
            let name = string(row.szExeFile.as_ptr()).to_lowercase();
            if names.contains(&name.as_str()) {
                list.push((row.th32ProcessID, name))
            }
            if Process32NextW(h.0, &mut row) == 0 {
                if GetLastError() != ERROR_NO_MORE_FILES {
                    return Err(io::Error::last_os_error().into());
                }
                break;
            }
        }
        Ok(list)
    }
}
#[link(name = "ntdll")]
extern "system" {
    fn NtQueryInformationProcess(
        h: HANDLE,
        class: u32,
        out: *mut c_void,
        size: u32,
        needed: *mut u32,
    ) -> i32;
}
pub fn command_line(h: HANDLE) -> Result<String> {
    unsafe {
        let mut needed = 0;
        NtQueryInformationProcess(h, 60, null_mut(), 0, &mut needed);
        if !(1..=1024 * 1024).contains(&needed) {
            return Err("无法读取 Node 命令行大小".into());
        }
        let mut buf = buffer(needed);
        if NtQueryInformationProcess(h, 60, buf.as_mut_ptr() as _, needed, &mut needed) < 0 {
            return Err("无法核实 Node 命令行".into());
        }
        let u = &*(buf.as_ptr() as *const UNICODE_STRING);
        let start = u.Buffer as usize;
        let base = buf.as_ptr() as usize;
        if start < base
            || start.saturating_add(u.Length as usize) > base + buf.len() * size_of::<usize>()
        {
            return Err("命令行缓冲区无效".into());
        }
        Ok(String::from_utf16_lossy(std::slice::from_raw_parts(
            u.Buffer,
            u.Length as usize / 2,
        )))
    }
}
unsafe extern "system" fn close_window(hwnd: HWND, param: LPARAM) -> BOOL {
    let mut pid = 0;
    GetWindowThreadProcessId(hwnd, &mut pid);
    if pid == param as u32 {
        PostMessageW(hwnd, WM_CLOSE, 0, 0);
    }
    1
}
pub fn stop(expected: &Process, grace: u64) -> Result<bool> {
    unsafe {
        let h = match open(expected.pid, PROCESS_TERMINATE | SYNCHRONIZE_RIGHT) {
            Ok(h) => h,
            Err(e) if e.raw_os_error() == Some(87) => return Ok(false),
            Err(e) => return Err(e.into()),
        };
        let me = current()?;
        let now = identity(h.0)?;
        if &now != expected || now.owner_sid != me.owner_sid || now.session_id != me.session_id {
            return Err("进程身份已改变，已取消关闭".into());
        }
        if WaitForSingleObject(h.0, 0) == WAIT_OBJECT_0 {
            return Ok(false);
        }
        check(EnumWindows(Some(close_window), expected.pid as _))?;
        match WaitForSingleObject(h.0, (grace * 1000) as _) {
            WAIT_OBJECT_0 => return Ok(true),
            WAIT_TIMEOUT => {}
            _ => return Err(io::Error::last_os_error().into()),
        }
        check(TerminateProcess(h.0, 1))?;
        if WaitForSingleObject(h.0, (grace * 1000) as _) != WAIT_OBJECT_0 {
            return Err("进程未退出".into());
        }
        Ok(true)
    }
}
pub const SYNCHRONIZE_RIGHT: u32 = 0x00100000;
pub fn same_user(p: &Process, me: &Process) -> bool {
    p.owner_sid == me.owner_sid && p.session_id == me.session_id
}
// Observe existence only. Never create, wait for or acquire the watch lock.
pub fn mutex_present(name: &str) -> Option<bool> {
    let name = wide(name);
    match Handle::new(unsafe { OpenMutexW(SYNCHRONIZE_RIGHT, 0, name.as_ptr()) }) {
        Ok(_) => Some(true),
        Err(e) if e.raw_os_error() == Some(ERROR_FILE_NOT_FOUND as i32) => Some(false),
        Err(_) => None,
    }
}
pub fn mutex(name: &str) -> Result<Mutex> {
    unsafe {
        let h = Handle::new(CreateMutexW(null(), 0, wide(name).as_ptr()))?;
        match WaitForSingleObject(h.0, 0) {
            WAIT_OBJECT_0 | WAIT_ABANDONED => Ok(Mutex(h)),
            WAIT_TIMEOUT => Err("另一项操作正在执行".into()),
            _ => Err(io::Error::last_os_error().into()),
        }
    }
}
pub struct Mutex(Handle);
impl Drop for Mutex {
    fn drop(&mut self) {
        unsafe {
            ReleaseMutex(self.0 .0);
        }
    }
}
