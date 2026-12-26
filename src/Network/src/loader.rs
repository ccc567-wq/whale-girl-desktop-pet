//! Supply the WebView2 SDK entry points for GNU builds without a startup DLL import.
use crate::{native, Result};
use sha2::{Digest, Sha256};
use std::{
    ffi::c_void,
    fs::{self, File, OpenOptions},
    io::{Read, Write},
    os::windows::fs::OpenOptionsExt,
    path::PathBuf,
    sync::OnceLock,
};
use windows_sys::Win32::System::LibraryLoader::{
    GetProcAddress, LoadLibraryExW, LOAD_LIBRARY_SEARCH_SYSTEM32,
};

const SDK: &[u8] = include_bytes!(env!("WHALEPET_WEBVIEW_SDK"));
static MODULE: OnceLock<Result<usize>> = OnceLock::new();
fn load() -> Result<usize> {
    let dir = PathBuf::from(std::env::var_os("LOCALAPPDATA").ok_or("缺少 LOCALAPPDATA")?)
        .join("WhalePetNetworkPanel")
        .join("WebView2Sdk");
    fs::create_dir_all(&dir)?;
    let path = dir.join(format!("{:x}.dll", Sha256::digest(SDK)));
    if !path.exists() {
        let tmp = dir.join(uuid::Uuid::new_v4().to_string());
        let mut f = OpenOptions::new().write(true).create_new(true).open(&tmp)?;
        let written = f.write_all(SDK);
        drop(f);
        let result = written.and_then(|_| fs::hard_link(&tmp, &path));
        let _ = fs::remove_file(&tmp);
        if let Err(e) = result {
            if e.kind() != std::io::ErrorKind::AlreadyExists {
                return Err(e.into());
            }
        }
    }
    let lock = File::options().read(true).share_mode(1).open(&path)?;
    let mut bytes = Vec::new();
    (&lock).take(SDK.len() as u64 + 1).read_to_end(&mut bytes)?;
    if bytes != SDK {
        return Err("WebView2 加载器内容校验失败".into());
    }
    let h = unsafe {
        LoadLibraryExW(
            native::wide(&path).as_ptr(),
            std::ptr::null_mut(),
            LOAD_LIBRARY_SEARCH_SYSTEM32,
        )
    };
    if h.is_null() {
        return Err(std::io::Error::last_os_error().into());
    }
    Ok(h as usize)
}
macro_rules! forward {
    ($name:ident($($arg:ident:$ty:ty),* $(,)?))=>{
        #[no_mangle]
        pub unsafe extern "system" fn $name($($arg:$ty),*)->i32{
            let Ok(h)=MODULE.get_or_init(load) else{return 0x8007007Eu32 as i32};
            let symbol=concat!(stringify!($name),"\0");
            let Some(f)=GetProcAddress(*h as _,symbol.as_ptr()) else{return 0x8007007Fu32 as i32};
            let f:unsafe extern "system" fn($($ty),*)->i32=std::mem::transmute(f);
            f($($arg),*)
        }
    }
}
forward!(
    CreateCoreWebView2EnvironmentWithOptions(
        browser: *const u16,
        profile: *const u16,
        options: *mut c_void,
        handler: *mut c_void,
    )
);
forward!(GetAvailableCoreWebView2BrowserVersionString(browser: *const u16, version: *mut *mut u16));
