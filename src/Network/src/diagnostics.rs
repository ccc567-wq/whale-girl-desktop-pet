use crate::{
    config::{self, Config, Target},
    guard,
    native::{self, Process},
    network::{self, Adapter, Listener},
    state::{self, State},
    Result,
};
use serde::Serialize;
use serde_json::Value;
use std::{os::windows::process::CommandExt, process::Command};
use winreg::{enums::HKEY_CURRENT_USER, RegKey};
pub const NAMES: &[&str] = &[
    "v2rayn.exe",
    "xray.exe",
    "sing-box.exe",
    "mihomo.exe",
    "v2ray.exe",
];

#[derive(Debug, Default, Serialize, Clone)]
#[serde(rename_all = "PascalCase")]
pub struct WinInet {
    pub proxy_enable: u32,
    pub proxy_server: String,
    #[serde(rename = "AutoConfigURL")]
    pub auto_config_url: String,
    pub is_managed_proxy: bool,
}
impl WinInet {
    pub fn conflict(&self) -> bool {
        !self.auto_config_url.is_empty() || self.proxy_enable != 0 && !self.is_managed_proxy
    }
}
fn managed(server: &str, ports: &[u16]) -> bool {
    let re = std::sync::LazyLock::force(&ENDPOINT);
    let mut any = false;
    for part in server.split(';').map(str::trim).filter(|p| !p.is_empty()) {
        let Some(m) = re.captures(part) else {
            return false;
        };
        if !m[1]
            .parse::<u16>()
            .ok()
            .is_some_and(|p| p != 0 && ports.contains(&p))
        {
            return false;
        }
        any = true;
    }
    any
}
static ENDPOINT: std::sync::LazyLock<regex::Regex> = std::sync::LazyLock::new(|| {
    regex::Regex::new(
        r"(?i)^(?:(?:https?|socks)=)?(?:127\.0\.0\.1|localhost|\[::1\]):([0-9]{1,5})$",
    )
    .unwrap()
});
pub fn wininet(ports: &[u16]) -> Result<WinInet> {
    let k = RegKey::predef(HKEY_CURRENT_USER).open_subkey(state::INET)?;
    let server = state::optional::<String>(&k, "ProxyServer")?.unwrap_or_default();
    Ok(WinInet {
        proxy_enable: state::optional(&k, "ProxyEnable")?.unwrap_or_default(),
        is_managed_proxy: managed(&server, ports),
        proxy_server: server,
        auto_config_url: state::optional(&k, "AutoConfigURL")?.unwrap_or_default(),
    })
}
#[derive(Debug, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct Other {
    pub pid: u32,
    pub name: String,
}
pub fn inventory(c: &Config) -> Result<(Vec<Process>, Vec<Other>)> {
    let mut owned = Vec::new();
    let mut other = Vec::new();
    let me = native::current()?;
    for (pid, name) in native::processes(NAMES)? {
        let item = native::open(pid, 0)
            .ok()
            .and_then(|h| native::identity(h.0).ok());
        match item {
            Some(p)
                if p.name == name
                    && native::same_user(&p, &me)
                    && c.managed_path(&name, &p.executable_path) =>
            {
                owned.push(p)
            }
            _ => other.push(Other { pid, name }),
        }
    }
    owned.sort_by_key(|p| (p.name != "v2rayn.exe", p.pid));
    Ok((owned, other))
}
fn gui(raw: &str) -> Result<(u16, bool)> {
    let v: Value = serde_json::from_str(raw)?;
    let port = v
        .pointer("/Inbound/0/LocalPort")
        .and_then(Value::as_u64)
        .and_then(|v| u16::try_from(v).ok())
        .filter(|&p| p != 0)
        .ok_or("guiNConfig 端口超出 1–65535 或缺失")?;
    Ok((
        port,
        v.pointer("/TunModeItem/EnableTun")
            .and_then(Value::as_bool)
            .ok_or("EnableTun 不是布尔值")?,
    ))
}
#[derive(Default, Debug, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct Probe {
    pub url: String,
    pub http_status: Option<String>,
    pub exit_code: Option<i32>,
    pub success: Option<bool>,
    pub error: Option<String>,
}
fn probe(c: &Config, t: &Target, proxy: Option<u16>) -> Probe {
    let mut p = skipped(t);
    let result = (|| -> Result<_> {
        let mut cmd = Command::new(native::system_tool("curl.exe")?);
        cmd.creation_flags(0x08000000).args([
            "-q",
            "--globoff",
            "--silent",
            "--output",
            "NUL",
            "--write-out",
            "%{http_code}",
            "--connect-timeout",
            &c.connect_timeout_seconds.to_string(),
            "--max-time",
            &c.probe_timeout_seconds.to_string(),
        ]);
        if let Some(port) = proxy {
            cmd.args([
                "--proxy",
                &format!("socks5h://127.0.0.1:{port}"),
                "--noproxy",
                "never-bypass.invalid",
            ]);
        } else {
            cmd.args(["--noproxy", "*"]);
        }
        let out = cmd.arg("--url").arg(&t.url).output()?;
        let s = String::from_utf8(out.stdout)?.trim().to_string();
        p.exit_code = out.status.code();
        p.success =
            Some(out.status.success() && regex::Regex::new(&t.status_pattern)?.is_match(&s));
        p.http_status = Some(s);
        Ok(())
    })();
    if let Err(e) = result {
        p.error = Some(e.to_string())
    }
    p
}

fn skipped(t: &Target) -> Probe {
    Probe {
        url: t.url.clone(),
        ..Default::default()
    }
}

#[derive(Debug, Default, Serialize, Clone, Copy, PartialEq, Eq)]
pub enum ObservedState {
    ProxyHealthy,
    ProxyDegraded,
    DirectHealthy,
    ExternalProxyConflict,
    #[default]
    Unknown,
}
#[derive(Default, Debug, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct NetworkDiagnostics {
    pub timestamp: String,
    pub config_valid: bool,
    pub configured_port: Option<u16>,
    pub effective_port: Option<u16>,
    pub enable_tun: Option<bool>,
    pub owned_processes: Vec<Process>,
    pub other_processes: Vec<Other>,
    pub listening_on_port: Vec<Listener>,
    pub tun_adapter: Vec<Adapter>,
    pub physical_adapters: Vec<Adapter>,
    pub link_fingerprint: String,
    pub route_to_foreign: Option<String>,
    pub route_to_domestic: Option<String>,
    pub win_inet: WinInet,
    pub guard_status: Option<guard::Plan>,
    pub proxy_probes: Vec<Probe>,
    pub direct_probes: Vec<Probe>,
    pub uncovered_scopes: [&'static str; 3],
    pub observed_state: ObservedState,
    pub summary: String,
    pub errors: Vec<String>,
    pub inventory_complete: bool,
    pub state: State,
}
impl NetworkDiagnostics {
    pub fn ports(&self) -> Vec<u16> {
        self.effective_port
            .into_iter()
            .chain(self.state.managed_port)
            .collect()
    }
    pub fn all_failed(&self, proxy_count: usize, direct_count: usize) -> bool {
        proxy_count > 0
            && direct_count > 0
            && self.proxy_probes.len() == proxy_count
            && self.direct_probes.len() == direct_count
            && self
                .proxy_probes
                .iter()
                .chain(&self.direct_probes)
                .all(|p| p.success == Some(false))
    }
    pub fn has_main(&self) -> bool {
        self.owned_processes.iter().any(|p| p.name == "v2rayn.exe")
    }
    // Fast switching is only for a live, exclusively owned loopback proxy.
    // Never infer this from the saved intent or from a disabled proxy alone.
    pub fn system_only(&self) -> bool {
        self.inventory_complete
            && self.config_valid
            && self.enable_tun == Some(false)
            && self.tun_adapter.iter().all(|a| a.status != "Up")
            && self.has_main()
            && self.other_processes.is_empty()
            && !self.win_inet.conflict()
            && self.configured_port.is_some_and(|port| {
                self.win_inet.proxy_server == format!("127.0.0.1:{port}")
                    && self.listening_on_port.iter().any(|l| {
                        l.local_port == port
                            && matches!(l.local_address.as_str(), "127.0.0.1" | "0.0.0.0")
                    })
            })
            && self.listening_on_port.iter().all(|l| {
                self.owned_processes
                    .iter()
                    .any(|p| p.pid == l.owning_process)
            })
    }
    fn derive(&mut self, ran: bool) {
        use ObservedState::*;
        let owned_listener = self.listening_on_port.iter().any(|l| {
            ["127.0.0.1", "0.0.0.0", "::", "::1"].contains(&l.local_address.as_str())
                && self
                    .owned_processes
                    .iter()
                    .any(|p| p.pid == l.owning_process)
        });
        let active_tun = self.tun_adapter.iter().any(|a| a.status == "Up");
        let (observed, msg) = if self.win_inet.conflict() {
            (ExternalProxyConflict, "存在外部代理或 PAC")
        } else if self.system_only()
            && self.win_inet.proxy_enable == 1
            && self.proxy_probes.iter().any(|p| p.success == Some(true))
        {
            (
                ProxyHealthy,
                "系统代理与代理 HTTPS 已验证，仅影响遵循系统代理的应用",
            )
        } else if self.system_only()
            && self.win_inet.proxy_enable == 0
            && self
                .physical_adapters
                .iter()
                .any(|a| a.status == "Up" && Some(&a.name) == self.route_to_domestic.as_ref())
            && self.direct_probes.iter().any(|p| p.success == Some(true))
        {
            (
                DirectHealthy,
                "系统代理已关闭，国内物理路由与直连 HTTPS 已验证",
            )
        } else if self.inventory_complete
            && self.config_valid
            && self.enable_tun == Some(true)
            && self.has_main()
            && owned_listener
            && self.tun_adapter.len() == 1
            && active_tun
            && self.route_to_foreign.as_ref() == Some(&self.tun_adapter[0].name)
            && self.proxy_probes.iter().any(|p| p.success == Some(true))
        {
            (ProxyHealthy, "代理监听、TUN 路由及代理 HTTPS 已验证")
        } else if self.inventory_complete
            && (!self.owned_processes.is_empty() || self.win_inet.proxy_enable != 0 || active_tun)
            && ran
        {
            (
                ProxyDegraded,
                "代理进程、监听、隧道路由或 HTTPS 尚未全部通过",
            )
        } else if self.inventory_complete
            && self.owned_processes.is_empty()
            && !active_tun
            && self.win_inet.proxy_enable == 0
            && self.effective_port.is_some()
            && self.listening_on_port.is_empty()
            && self
                .physical_adapters
                .iter()
                .any(|a| a.status == "Up" && Some(&a.name) == self.route_to_domestic.as_ref())
            && self.direct_probes.iter().any(|p| p.success == Some(true))
        {
            (DirectHealthy, "国内物理路由及直连 HTTPS 已验证")
        } else {
            (
                Unknown,
                if ran {
                    "证据不足，尚未确认连通状态"
                } else {
                    "尚未执行 HTTPS 探测"
                },
            )
        };
        self.observed_state = observed;
        self.summary = msg.into()
    }
}
fn local(c: &Config, skip_guard: bool, state: State) -> Result<NetworkDiagnostics> {
    let mut d = NetworkDiagnostics {
        state,
        inventory_complete: true,
        timestamp: chrono::Local::now().to_rfc3339(),
        uncovered_scopes: ["WinHTTP", "WSL", "ProcessEnvVars"],
        ..Default::default()
    };
    match config::read_utf8(&c.gui_config_path).and_then(|raw| gui(&raw)) {
        Ok((p, t)) => {
            d.configured_port = Some(p);
            d.enable_tun = Some(t);
            d.config_valid = true
        }
        Err(e) => d.errors.push(format!("guiNConfig · {e}")),
    }
    d.effective_port = d.configured_port.or(d.state.managed_port);
    macro_rules! inventory_read {
        ($expr:expr,$name:expr,$f:expr) => {
            match $expr {
                Ok(value) => ($f)(value),
                Err(e) => {
                    d.inventory_complete = false;
                    d.errors.push(format!("{} · {e}", $name))
                }
            }
        };
    }
    inventory_read!(inventory(c), "进程", |(owned, other)| {
        d.owned_processes = owned;
        d.other_processes = other
    });
    inventory_read!(wininet(&d.ports()), "WinINET", |v| d.win_inet = v);
    if let Some(p) = d.effective_port {
        inventory_read!(network::listeners(p), "TCP", |v| d.listening_on_port = v)
    }
    inventory_read!(network::adapters(c), "网卡", |rows: Vec<Adapter>| {
        for (ip, label, dest) in [
            ([8, 8, 8, 8], "国外路由", &mut d.route_to_foreign),
            ([223, 5, 5, 5], "国内路由", &mut d.route_to_domestic),
        ] {
            match network::route(ip, &rows) {
                Ok(s) => *dest = Some(s),
                Err(e) => d.errors.push(format!("{label} · {e}")),
            }
        }
        for a in rows {
            if a.physical {
                d.physical_adapters.push(a)
            } else if a.tun {
                d.tun_adapter.push(a)
            }
        }
        d.link_fingerprint = d
            .physical_adapters
            .iter()
            .filter(|a| a.status == "Up")
            .map(|a| {
                format!(
                    "{}:{}:{}",
                    a.interface_guid,
                    a.gateways.join(","),
                    a.addresses.join(",")
                )
            })
            .collect::<Vec<_>>()
            .join("|");
    });
    if !skip_guard {
        let plan = if d.inventory_complete {
            guard::diagnostic_plan(c, &d.physical_adapters)
        } else {
            guard::get_guard_plan(c)
        };
        match plan {
            Ok(p) => d.guard_status = Some(p),
            Err(e) => d.errors.push(format!("护栏 · {e}")),
        }
    }
    Ok(d)
}

// Only a positive proxy verdict is conclusive before the full pass. The other
// paths may need every result for a snapshot, a failure or an export.
fn run_probes(
    d: &mut NetworkDiagnostics,
    proxy: &[Target],
    direct: &[Target],
    mut request: impl FnMut(&Target, Option<u16>) -> Probe,
    mut on_healthy: impl FnMut(&NetworkDiagnostics) -> bool,
) {
    let mut reported = false;
    for target in proxy {
        let p = match d.effective_port {
            Some(port) => request(target, Some(port)),
            None => skipped(target),
        };
        let passed = p.success == Some(true);
        d.proxy_probes.push(p);
        if passed && !reported {
            d.derive(true);
            if d.observed_state == ObservedState::ProxyHealthy {
                reported = true;
                if on_healthy(d) {
                    return;
                }
            }
        }
    }
    d.direct_probes = direct.iter().map(|t| request(t, None)).collect();
    d.derive(true);
}

pub fn collect(c: &Config, probe: bool, skip_guard: bool) -> Result<NetworkDiagnostics> {
    let d = local(c, skip_guard, State::read(c)?)?;
    Ok(complete(c, d, probe, |_| {}))
}

// Post-switch checks only need one successful probe of the selected path.
// Failure still collects every result before a recovery decision.
pub fn verify_switch(c: &Config, proxy: bool) -> Result<NetworkDiagnostics> {
    if proxy {
        return check_proxy(c, |_| true);
    }
    let mut d = local(c, true, State::read(c)?)?;
    for target in &c.direct_targets {
        d.direct_probes.push(probe(c, target, None));
        d.derive(true);
        if d.observed_state == ObservedState::DirectHealthy {
            break;
        }
    }
    Ok(d)
}

// During an explicit switch collect both complete groups concurrently.
pub fn switch_check(c: &Config) -> Result<NetworkDiagnostics> {
    let mut d = local(c, true, State::read(c)?)?;
    let port = d.effective_port;
    let (p, q) = std::thread::scope(|scope| {
        let proxy = scope.spawn(|| {
            c.proxy_targets
                .iter()
                .map(|t| port.map_or_else(|| skipped(t), |n| probe(c, t, Some(n))))
                .collect()
        });
        let direct = c.direct_targets.iter().map(|t| probe(c, t, None)).collect();
        (proxy.join(), direct)
    });
    d.proxy_probes = p.map_err(|_| "代理探测中断")?;
    d.direct_probes = q;
    d.derive(true);
    Ok(d)
}

pub fn inspect_panel(
    c: &Config,
    include_network_probe: bool,
    progress: impl FnMut(&NetworkDiagnostics),
) -> Result<NetworkDiagnostics> {
    let d = local(c, false, State::for_panel(c)?)?;
    Ok(complete(c, d, include_network_probe, progress))
}

fn complete(
    c: &Config,
    mut d: NetworkDiagnostics,
    include_network_probe: bool,
    mut progress: impl FnMut(&NetworkDiagnostics),
) -> NetworkDiagnostics {
    d.derive(false);
    if include_network_probe {
        progress(&d);
        run_probes(
            &mut d,
            &c.proxy_targets,
            &c.direct_targets,
            |t, port| probe(c, t, port),
            |d| {
                progress(d);
                false
            },
        );
    } else {
        d.proxy_probes = c.proxy_targets.iter().map(skipped).collect();
        d.direct_probes = c.direct_targets.iter().map(skipped).collect();
    }
    d
}

/// Callers must never persist a partial result as a pre-change snapshot.
pub fn check_proxy(
    c: &Config,
    can_finish: impl FnMut(&NetworkDiagnostics) -> bool,
) -> Result<NetworkDiagnostics> {
    let mut d = local(c, true, State::read(c)?)?;
    run_probes(
        &mut d,
        &c.proxy_targets,
        &c.direct_targets,
        |t, port| probe(c, t, port),
        can_finish,
    );
    Ok(d)
}
#[cfg(test)]
#[path = "probe_tests.rs"]
mod probe_tests;

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn wininet_checks_every_endpoint() {
        for yes in ["localhost:10808", "http=127.0.0.1:10808;https=[::1]:10809"] {
            assert!(managed(yes, &[10808, 10809]))
        }
        for no in [
            "",
            "127.0.0.1:99999",
            "http=localhost:10808;socks=remote:10808",
            "localhost:0",
        ] {
            assert!(!managed(no, &[10808]))
        }
    }
    #[test]
    fn gui_port_bounds() {
        for p in [0, 65536] {
            assert!(gui(&format!(
                r#"{{"Inbound":[{{"LocalPort":{p}}}],"TunModeItem":{{"EnableTun":true}}}}"#
            ))
            .is_err())
        }
    }
}
