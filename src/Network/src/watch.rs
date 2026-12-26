use crate::{
    config::Config,
    diagnostics::{self, ObservedState},
    native,
    state::{self, State},
    Result,
};
use std::{
    env,
    process::Command,
    thread,
    time::{Duration, Instant},
};
pub const INSTANCE: &str = r"Local\V2NetPanel-Watch";

fn repair(c: &Config) -> Result<()> {
    let mut child = Command::new(env::current_exe()?)
        .args(["--action", "repair", "--from-watch"])
        .spawn()?;
    let deadline = Instant::now() + Duration::from_secs(c.watch_child_timeout_seconds);
    loop {
        if let Some(status) = child.try_wait()? {
            return if status.success() {
                Ok(())
            } else {
                Err(format!("修复子进程退出码 {status}").into())
            };
        }
        if Instant::now() >= deadline {
            child.kill()?;
            child.wait()?;
            return Err("修复子进程超时".into());
        }
        thread::sleep(Duration::from_millis(250));
    }
}
pub fn run(c: &Config) -> Result<()> {
    crate::engine::user_context()?;
    let _instance = native::mutex(INSTANCE)?;
    let mut missing = 0u32;
    let mut fingerprint = None;
    let mut next_health = Instant::now();
    let mut retry_at = Instant::now();
    let mut delay = c.watch_backoff_seconds;
    loop {
        let prefs = State::read(c)?;
        if !prefs.watch_enabled {
            return Ok(());
        }
        if prefs.desired_mode == "Proxy" {
            let poll = (|| -> Result<()> {
                let d = diagnostics::collect(c, false, true)?;
                if !d.inventory_complete {
                    return Err("守护采样不完整".into());
                }
                missing = if d.has_main() {
                    0
                } else {
                    missing.saturating_add(1)
                };
                if missing == 3 {
                    state::log("UnexpectedExit · 连续三次未见受管 v2rayN")?
                }
                let changed = fingerprint.as_ref() != Some(&d.link_fingerprint);
                if changed {
                    next_health = Instant::now();
                    fingerprint = Some(d.link_fingerprint)
                }
                if Instant::now() >= retry_at
                    && (missing >= 3 || missing == 0 && Instant::now() >= next_health)
                {
                    next_health = Instant::now() + Duration::from_secs(c.watch_health_seconds);
                    if missing >= 3
                        || diagnostics::check_proxy(c, |_| true)?.observed_state
                            != ObservedState::ProxyHealthy
                    {
                        match repair(c) {
                            Ok(()) => {
                                delay = c.watch_backoff_seconds;
                                missing = 0
                            }
                            Err(e) => {
                                state::log(&format!("守护修复失败 · {e} · {delay} 秒后重试"))?;
                                retry_at = Instant::now() + Duration::from_secs(delay);
                                next_health = retry_at;
                                delay = (delay * 2).min(c.watch_max_backoff_seconds);
                                return Ok(());
                            }
                        }
                    } else {
                        delay = c.watch_backoff_seconds
                    }
                    retry_at = Instant::now() + Duration::from_secs(delay);
                }
                Ok(())
            })();
            if let Err(e) = poll {
                state::log(&format!("守护采样失败 · {e}"))?
            }
        } else {
            missing = 0;
            fingerprint = None;
            delay = c.watch_backoff_seconds;
            retry_at = Instant::now()
        }
        thread::sleep(Duration::from_secs(c.watch_interval_seconds));
    }
}
