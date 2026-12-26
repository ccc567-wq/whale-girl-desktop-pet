use crate::{
    config::{Config, GuardMode},
    diagnostics::{self, NetworkDiagnostics as Diagnostics, ObservedState, WinInet},
    guard,
    native::{self, Process},
    state,
    worker::{self, Operation},
    Result,
};
use serde::Serialize;
use std::{path::Path, process::Command, ptr::null_mut, thread, time::Duration};
use windows_sys::Win32::Networking::WinInet::InternetSetOptionW;
use winreg::{enums::*, RegKey};
#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
pub enum Action {
    Repair,
    Direct,
}
impl Action {
    fn desired(self) -> &'static str {
        match self {
            Self::Repair => "Proxy",
            Self::Direct => "Direct",
        }
    }
}
#[derive(Debug, Serialize)]
pub struct Plan {
    port: u16,
    tun_guid: Option<String>,
    no_change: bool,
    interrupt: bool,
}
fn check_inventory(d: &Diagnostics) -> Result<()> {
    if !d.inventory_complete
        || d.win_inet.conflict()
        || d.other_processes.iter().any(|p| p.name == "v2rayn.exe")
        || d.listening_on_port
            .iter()
            .any(|l| !d.owned_processes.iter().any(|p| p.pid == l.owning_process))
    {
        return Err("代理归属不明、外部代理冲突或端口已被占用".into());
    }
    if d.tun_adapter.len() > 1
        || !d.tun_adapter.is_empty()
            && d.other_processes
                .iter()
                .any(|p| matches!(p.name.as_str(), "sing-box.exe" | "mihomo.exe"))
    {
        return Err("存在多个或共享 TUN 网卡".into());
    }
    Ok(())
}
pub fn get_network_plan(action: Action, d: &Diagnostics) -> Result<Plan> {
    let port = d
        .configured_port
        .or(d.state.managed_port)
        .ok_or("缺少受管端口")?;
    check_inventory(d)?;
    let tun = d.tun_adapter.first();
    let owned = tun.filter(|a| {
        Some(&a.interface_guid) == d.state.managed_tun_guid.as_ref()
            || a.status == "Up"
                && Some(&a.name) == d.route_to_foreign.as_ref()
                && d.owned_processes
                    .iter()
                    .any(|p| matches!(p.name.as_str(), "sing-box.exe" | "mihomo.exe"))
    });
    let active = tun.is_some_and(|a| a.status == "Up");
    if action == Action::Direct && active && owned.is_none() {
        return Err("活动 TUN 缺少受管身份证据".into());
    }
    if !d.system_only() && d.enable_tun == Some(false) && (action == Action::Repair || d.has_main())
    {
        return Err(
            "请在 v2rayN 开启自动配置系统代理，并检查本地端口。若要接管全机流量，请启用 TUN".into(),
        );
    }
    if action == Action::Repair
        && !d.system_only()
        && (!d.config_valid || d.enable_tun != Some(true))
    {
        return Err("请核对 v2rayN 配置和 TUN 状态".into());
    }
    let no_change = matches!(
        (action, d.observed_state),
        (Action::Repair, ObservedState::ProxyHealthy)
            | (Action::Direct, ObservedState::DirectHealthy)
    );
    Ok(Plan {
        port,
        tun_guid: owned.map(|a| a.interface_guid.clone()),
        no_change,
        interrupt: !no_change
            && (!d.owned_processes.is_empty()
                || action == Action::Direct && (active || d.win_inet.proxy_enable != 0)),
    })
}
pub type Confirm<'a> = dyn Fn(&[Process]) -> bool + 'a;
fn protect(c: &Config, mode: GuardMode, confirm: &Confirm) -> Result<()> {
    let clients = guard::sensitive_clients()?;
    if clients.is_empty() {
        return Ok(());
    }
    match mode {
        GuardMode::ManualOnly => Err("请手动关闭敏感客户端后重试".into()),
        GuardMode::FirewallOnly => {
            let p = guard::get_guard_plan(c)?;
            if p.effective
                && clients.iter().all(|s| {
                    p.keep
                        .iter()
                        .any(|r| r.program == s.executable_path.to_string_lossy().to_lowercase())
                })
            {
                Ok(())
            } else {
                Err("现行护栏未覆盖所有敏感客户端".into())
            }
        }
        GuardMode::FirewallAndConfirmOnInterrupt => {
            if !confirm(&clients) {
                return Err("未确认关闭敏感客户端，操作已取消".into());
            }
            for p in clients {
                native::stop(&p, c.client_exit_seconds)?;
            }
            if !guard::sensitive_clients()?.is_empty() {
                return Err("有新的敏感客户端出现，已停止切换".into());
            }
            Ok(())
        }
    }
}
fn refresh() -> Result<()> {
    for n in [39, 37] {
        native::check(unsafe { InternetSetOptionW(null_mut(), n, null_mut(), 0) })?
    }
    Ok(())
}
fn flag(n: u32) -> Result<()> {
    RegKey::predef(HKEY_CURRENT_USER)
        .open_subkey_with_flags(state::INET, KEY_SET_VALUE)?
        .set_value("ProxyEnable", &n)?;
    Ok(())
}
#[derive(Serialize)]
enum Change {
    ProxyEnable(WinInet),
    Stopped(Process),
    Disabled(String),
}
#[derive(Serialize)]
struct Snapshot<'a> {
    before: &'a Diagnostics,
    plan: &'a Plan,
    action: Action,
    changes: Vec<Change>,
    result: String,
}
impl Snapshot<'_> {
    fn record(&mut self, change: Change) -> Result<()> {
        self.changes.push(change);
        state::snapshot(self)
    }
    fn clear_proxy(&mut self) -> Result<()> {
        let w = diagnostics::wininet(&self.before.ports())?;
        if w.conflict() {
            return Err("发现新的外部代理或 PAC".into());
        }
        if w.proxy_enable != 0 {
            flag(0)?;
            self.record(Change::ProxyEnable(w))?;
            refresh()?
        }
        Ok(())
    }
    fn rollback(&self, c: &Config) -> Vec<String> {
        let mut errors = Vec::new();
        for change in self.changes.iter().rev() {
            let result = (|| -> Result<()> {
                match change {
                    Change::ProxyEnable(w) => {
                        let now = diagnostics::wininet(&self.before.ports())?;
                        if now.conflict()
                            || !now.is_managed_proxy
                            || now.proxy_server != w.proxy_server
                        {
                            return Err("WinINET 归属已变化".into());
                        }
                        if now.proxy_enable != w.proxy_enable {
                            flag(w.proxy_enable)?;
                            refresh()?
                        }
                    }
                    Change::Disabled(id) => worker::invoke(c, Operation::EnableTun(id.clone()))?,
                    Change::Stopped(p) if p.name == "v2rayn.exe" => {
                        let d = diagnostics::collect(c, false, true)?;
                        check_inventory(&d)?;
                        if !d.has_main() {
                            if self.before.enable_tun == Some(true) {
                                worker::start_tun(&p.executable_path)?;
                            } else {
                                start(c, &p.executable_path)?;
                            }
                        }
                    }
                    Change::Stopped(_) => {}
                }
                Ok(())
            })();
            if let Err(e) = result {
                errors.push(e.to_string())
            }
        }
        errors
    }
}
fn start(c: &Config, path: &Path) -> Result<()> {
    Command::new(path).current_dir(&c.directory).spawn()?;
    Ok(())
}
fn recover(c: &Config) -> Result<Diagnostics> {
    for attempt in 1..=c.recovery_attempts {
        thread::sleep(Duration::from_secs(c.recovery_delay_seconds));
        let d = diagnostics::verify_switch(c, true)?;
        check_inventory(&d)?;
        if d.observed_state == ObservedState::ProxyHealthy || attempt == c.recovery_attempts {
            return Ok(d);
        }
    }
    Err("恢复尝试次数无效".into())
}
fn perform(
    c: &Config,
    s: &mut Snapshot,
    confirm: &Confirm,
    interactive: bool,
) -> Result<Diagnostics> {
    let mode = s.before.state.guard_mode.unwrap_or(c.guard_mode);
    if s.action == Action::Repair && !c.executable_path.is_file() {
        return Err("找不到受管 v2rayN.exe".into());
    }
    if mode != GuardMode::ManualOnly {
        let p = guard::get_guard_plan(c)?;
        if !p.effective || !p.stale.is_empty() {
            worker::invoke(c, Operation::SyncGuard)?
        }
    }
    let live = diagnostics::collect(c, false, true)?;
    check_inventory(&live)?;
    if s.before.system_only() || live.system_only() {
        if !s.before.system_only()
            || !live.system_only()
            || live.configured_port != Some(s.plan.port)
        {
            return Err("系统代理状态已变化，请刷新后再试".into());
        }
        let desired = u32::from(s.action == Action::Repair);
        if desired == 0 {
            protect(c, mode, confirm)?;
        }
        let latest = diagnostics::collect(c, false, true)?;
        if !latest.system_only()
            || latest.configured_port != Some(s.plan.port)
            || latest.win_inet.proxy_enable != live.win_inet.proxy_enable
            || latest.owned_processes != live.owned_processes
        {
            return Err("代理已更换，取消切换".into());
        }
        if latest.win_inet.proxy_enable != desired {
            s.record(Change::ProxyEnable(latest.win_inet))?;
            flag(desired)?;
            refresh()?;
        }
        let verified = diagnostics::verify_switch(c, desired == 1)?;
        check_inventory(&verified)?;
        if !verified.system_only()
            || verified.configured_port != Some(s.plan.port)
            || !get_network_plan(s.action, &verified)?.no_change
        {
            return Err("系统代理切换后验证失败，已尝试恢复原设置".into());
        }
        return Ok(verified);
    }
    if live.enable_tun != s.before.enable_tun || live.configured_port != s.before.configured_port {
        return Err("切换期间配置已变化，请刷新后重试".into());
    }
    if s.plan.interrupt || !live.owned_processes.is_empty() {
        protect(c, mode, confirm)?
    }
    let requires_consent = live.owned_processes.iter().any(|p| {
        native::open(
            p.pid,
            windows_sys::Win32::System::Threading::PROCESS_TERMINATE,
        )
        .is_err_and(|e| e.kind() == std::io::ErrorKind::PermissionDenied)
    });
    if requires_consent {
        if !interactive || live.enable_tun != Some(true) {
            return Err("请打开面板手动切换管理员模式的 v2rayN".into());
        }
        worker::invoke(c, Operation::StopManagedTun(live.owned_processes.clone()))?;
        for p in live.owned_processes {
            s.record(Change::Stopped(p))?;
        }
    } else {
        if s.action == Action::Direct {
            s.clear_proxy()?;
        }
        for p in live.owned_processes {
            if native::stop(&p, c.client_exit_seconds)? {
                s.record(Change::Stopped(p))?
            }
        }
    }
    let after = diagnostics::collect(c, false, true)?;
    check_inventory(&after)?;
    if !after.owned_processes.is_empty() {
        return Err("仍有受管代理正在运行".into());
    }
    if s.action == Action::Direct {
        s.clear_proxy()?;
        for a in after.tun_adapter.iter().filter(|a| a.status == "Up") {
            if !after.other_processes.is_empty()
                || Some(&a.interface_guid) != s.plan.tun_guid.as_ref()
            {
                return Err("切换期间 TUN 归属发生变化".into());
            }
            worker::invoke(c, Operation::DisableTun(a.interface_guid.clone()))?;
            s.record(Change::Disabled(a.interface_guid.clone()))?;
        }
        let d = diagnostics::verify_switch(c, false)?;
        if d.observed_state != ObservedState::DirectHealthy {
            return Err(format!("国内直连验证失败 · {}", d.summary).into());
        }
        return Ok(d);
    }
    if let Some(a) = after.tun_adapter.first().filter(|a| {
        a.status == "Disabled"
            && Some(&a.interface_guid) == s.before.state.managed_tun_guid.as_ref()
    }) {
        worker::invoke(c, Operation::EnableTun(a.interface_guid.clone()))?;
    }
    if interactive && s.before.enable_tun == Some(true) {
        worker::start_tun(&c.executable_path)?;
    } else {
        start(c, &c.executable_path)?;
    }
    let mut d = recover(c)?;
    if d.observed_state != ObservedState::ProxyHealthy
        && c.allow_wifi_restart
        && d.all_failed(c.proxy_targets.len(), c.direct_targets.len())
    {
        let wifi = d
            .physical_adapters
            .iter()
            .filter(|a| {
                a.wifi
                    && a.status == "Up"
                    && (c.wifi_adapter_allow_list.is_empty()
                        || c.wifi_adapter_allow_list
                            .iter()
                            .any(|n| n.eq_ignore_ascii_case(&a.name)))
            })
            .collect::<Vec<_>>();
        if let [a] = wifi.as_slice() {
            protect(c, mode, confirm)?;
            worker::invoke(c, Operation::RestartWifi(a.interface_guid.clone()))?;
            worker::invoke(c, Operation::ClearDns)?;
            d = recover(c)?
        }
    }
    if d.observed_state != ObservedState::ProxyHealthy {
        return Err(format!("代理未恢复 · {}", d.summary).into());
    }
    Ok(d)
}
pub fn user_context() -> Result<()> {
    if native::elevated()? {
        Err("请以普通用户身份启动面板，机器级操作将单独请求提升权限".into())
    } else {
        Ok(())
    }
}
pub(crate) fn repair_unnecessary(d: &Diagnostics) -> bool {
    get_network_plan(Action::Repair, d).is_ok_and(|p| p.no_change)
}
pub fn invoke_network_action(
    c: &Config,
    action: Action,
    from_watch: bool,
    confirm: &Confirm,
) -> Result<String> {
    user_context()?;
    let _locks = state::change_lock()?;
    drop(native::mutex(r"Local\V2NetPanel-Worker")?);
    let before = match action {
        Action::Repair => diagnostics::check_proxy(c, repair_unnecessary)?,
        Action::Direct => diagnostics::switch_check(c)?,
    };
    if from_watch
        && (action != Action::Repair
            || !before.state.watch_enabled
            || before.state.desired_mode != "Proxy")
    {
        return Ok("守护意图已改变，跳过修复".into());
    }
    let plan = get_network_plan(action, &before)?;
    let (summary, guid) = if plan.no_change {
        (
            if action == Action::Repair {
                "代理当前健康，无需中断客户端"
            } else {
                "国内直连已验证，无需切换"
            }
            .to_string(),
            plan.tun_guid.clone(),
        )
    } else {
        if before.proxy_probes.len() != c.proxy_targets.len()
            || before.direct_probes.len() != c.direct_targets.len()
        {
            return Err("变更前探测记录不完整".into());
        }
        let mut s = Snapshot {
            before: &before,
            plan: &plan,
            action,
            changes: Vec::new(),
            result: "执行中".into(),
        };
        state::snapshot(&s)?;
        match perform(c, &mut s, confirm, !from_watch) {
            Ok(d) => {
                s.result = d.summary.clone();
                state::snapshot(&s)?;
                (
                    d.summary,
                    if action == Action::Repair && d.other_processes.is_empty() {
                        d.tun_adapter.first().map(|a| a.interface_guid.clone())
                    } else {
                        plan.tun_guid.clone()
                    },
                )
            }
            Err(e) => {
                let rollback = if action == Action::Direct || before.system_only() {
                    s.rollback(c)
                } else {
                    Vec::new()
                };
                s.result = if rollback.is_empty() {
                    e.to_string()
                } else {
                    format!("{e}；回滚未完成：{}", rollback.join(" / "))
                };
                state::snapshot(&s)?;
                return Err(s.result.into());
            }
        }
    };
    state::set("ManagedPort", &plan.port.to_string())?;
    if let Some(id) = guid {
        state::set("ManagedTunGuid", &id)?
    }
    if !from_watch {
        state::set("DesiredMode", action.desired())?
    }
    Ok(summary)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn healthy_skips_interruption() {
        let d = Diagnostics {
            config_valid: true,
            enable_tun: Some(true),
            inventory_complete: true,
            configured_port: Some(10808),
            observed_state: ObservedState::ProxyHealthy,
            ..Default::default()
        };
        let p = get_network_plan(Action::Repair, &d).unwrap();
        assert!(p.no_change && !p.interrupt)
    }
    #[test]
    fn direct_falls_back_to_managed_port() {
        let mut d = Diagnostics {
            inventory_complete: true,
            ..Default::default()
        };
        d.state.managed_port = Some(10809);
        assert_eq!(get_network_plan(Action::Direct, &d).unwrap().port, 10809);
        assert!(get_network_plan(Action::Repair, &d).is_err())
    }
}
