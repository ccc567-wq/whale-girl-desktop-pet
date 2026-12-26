#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
mod config;
mod diagnostics;
mod engine;
mod guard;
#[cfg(target_env = "gnu")]
mod loader;
mod native;
mod network;
mod state;
mod ui;
mod watch;
mod worker;
use config::Config;
use serde_json::{json, Value};
use std::{
    env,
    io::{self, Write},
    path::PathBuf,
};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error + Send + Sync>>;

fn dispatch(
    c: &Config,
    action: &str,
    probe: bool,
    from_watch: bool,
    confirm: &engine::Confirm,
) -> Result<Value> {
    let mutating = matches!(
        action,
        "repair" | "direct" | "sync-guard" | "clean-guard" | "watch-on" | "watch-off"
    ) || action.starts_with("guard/");
    if mutating {
        engine::user_context()?
    }
    let result = (|| -> Result<Value> {
        let message = match action {
            "inspect" | "diagnose" => {
                return Ok(serde_json::to_value(diagnostics::collect(
                    c, probe, false,
                )?)?)
            }
            "export-snapshot" => {
                let d = diagnostics::collect(c, probe, false)?;
                state::export(&d)?.display().to_string()
            }
            "repair" | "direct" => engine::invoke_network_action(
                c,
                if action == "repair" {
                    engine::Action::Repair
                } else {
                    engine::Action::Direct
                },
                from_watch,
                confirm,
            )?,
            "sync-guard" | "clean-guard" => {
                let _locks = state::change_lock()?;
                worker::invoke(
                    c,
                    if action == "sync-guard" {
                        worker::Operation::SyncGuard
                    } else {
                        worker::Operation::CleanGuard
                    },
                )?;
                "护栏操作完成".into()
            }
            "watch-on" | "watch-off" => {
                state::watch_enabled(action == "watch-on", c)?;
                "守护设置已保存".into()
            }
            s if s.starts_with("guard/") => {
                let mode = &s[6..];
                let _: config::GuardMode = serde_json::from_value(json!(mode))?;
                let _locks = state::change_lock()?;
                state::set("GuardMode", mode)?;
                "护栏策略已保存".into()
            }
            _ => return Err(format!("未知操作 {action}").into()),
        };
        Ok(json!({"Summary":message}))
    })();
    if mutating {
        let message = match &result {
            Ok(v) => v["Summary"].as_str().unwrap_or_default().to_owned(),
            Err(e) => e.to_string(),
        };
        state::log(&format!("{action} · {message}"))?
    }
    result
}
fn run() -> Result<Option<Value>> {
    let mut args = env::args_os().skip(1);
    let mut action = None;
    let mut probe = true;
    let mut from_watch = false;
    let mut request = None;
    let mut hash = None;
    while let Some(a) = args.next() {
        match a.to_str() {
            Some("--action") if action.is_none() => {
                action = Some(
                    args.next()
                        .and_then(|v| v.into_string().ok())
                        .ok_or("缺少 action")?,
                )
            }
            Some("--skip-network-probe") => probe = false,
            Some("--from-watch") => from_watch = true,
            Some("--request") if request.is_none() => {
                request = Some(PathBuf::from(args.next().ok_or("缺少请求路径")?))
            }
            Some("--hash") if hash.is_none() => {
                hash = Some(
                    args.next()
                        .and_then(|v| v.into_string().ok())
                        .ok_or("缺少请求摘要")?,
                )
            }
            _ => return Err("未知或重复的命令行参数".into()),
        }
    }
    let action = action.as_deref().unwrap_or("panel");
    if from_watch && action != "repair"
        || action != "worker" && (request.is_some() || hash.is_some())
    {
        return Err("参数与操作不匹配".into());
    }
    if action == "worker" {
        worker::run(
            &request.ok_or("缺少 --request")?,
            &hash.ok_or("缺少 --hash")?,
        )?;
        return Ok(None);
    }
    if action == "ui-smoke" || action == "panel" {
        ui::run(action == "ui-smoke", probe)?;
        return Ok((action == "ui-smoke")
            .then(|| json!({"Window":true,"WebView2":true,"IpcRoundTrip":true})));
    }
    let c = Config::load()?;
    if action == "watch" {
        watch::run(&c)?;
        return Ok(None);
    }
    if !matches!(
        action,
        "inspect"
            | "diagnose"
            | "repair"
            | "direct"
            | "export-snapshot"
            | "sync-guard"
            | "clean-guard"
    ) {
        return Err("不支持的 CLI 操作".into());
    }
    Ok(Some(dispatch(&c, action, probe, from_watch, &|_| false)?))
}
fn output(v: &Value) {
    use windows_sys::Win32::System::Console::*;
    unsafe {
        let h = GetStdHandle(STD_OUTPUT_HANDLE);
        if h.is_null() || h == windows_sys::Win32::Foundation::INVALID_HANDLE_VALUE {
            AttachConsole(ATTACH_PARENT_PROCESS);
        }
    }
    let mut w = io::stdout().lock();
    let _ = serde_json::to_writer_pretty(&mut w, v);
    let _ = w.write_all(b"\n");
}
fn main() {
    match run() {
        Ok(Some(v)) => output(&v),
        Ok(None) => {}
        Err(e) => {
            output(&json!({"Error":e.to_string()}));
            std::process::exit(1)
        }
    }
}
