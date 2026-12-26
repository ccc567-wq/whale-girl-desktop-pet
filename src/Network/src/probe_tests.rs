use super::*;
use crate::engine::{get_network_plan, repair_unnecessary, Action};

fn fixture(case: u8) -> NetworkDiagnostics {
    let mut d = NetworkDiagnostics {
        inventory_complete: true,
        config_valid: true,
        enable_tun: Some(true),
        configured_port: Some(10808),
        effective_port: Some(10808),
        route_to_foreign: Some("tun".into()),
        owned_processes: vec![Process {
            name: "v2rayn.exe".into(),
            pid: 7,
            session_id: 1,
            owner_sid: "fixture".into(),
            creation_time: 10,
            executable_path: "v2rayn.exe".into(),
        }],
        listening_on_port: vec![Listener {
            local_address: "127.0.0.1".into(),
            local_port: 10808,
            owning_process: 7,
        }],
        tun_adapter: vec![Adapter {
            name: "tun".into(),
            status: "Up".into(),
            ..Default::default()
        }],
        ..Default::default()
    };
    match case {
        0 => (),
        1 => d.win_inet.auto_config_url = "pac".into(),
        2 => d.inventory_complete = false,
        3 => d.listening_on_port[0].owning_process = 8,
        4 => d.tun_adapter.push(Adapter::default()),
        5 => d.tun_adapter[0].status = "Down".into(),
        6 => d.route_to_foreign = Some("wan".into()),
        7 => d.other_processes.push(Other {
            pid: 42,
            name: "v2rayn.exe".into(),
        }),
        8 => d.other_processes.push(Other {
            pid: 42,
            name: "sing-box.exe".into(),
        }),
        9 => d.enable_tun = Some(false),
        10 => d.effective_port = None,
        11 => {
            d.owned_processes.clear();
            d.tun_adapter.clear();
            d.listening_on_port.clear();
            d.route_to_domestic = Some("wan".into());
            d.physical_adapters.push(Adapter {
                name: "wan".into(),
                status: "Up".into(),
                ..Default::default()
            });
        }
        12 => d.listening_on_port.push(Listener {
            owning_process: 9,
            ..Default::default()
        }),
        13 => d.config_valid = false,
        _ => unreachable!(),
    }
    d
}

#[test]
fn system_proxy_switch_requires_exclusive_matching_listener_and_live_proof() {
    let mut d = fixture(9);
    d.tun_adapter.clear();
    d.win_inet.proxy_server = "127.0.0.1:10808".into();
    d.win_inet.is_managed_proxy = true;
    d.physical_adapters.push(Adapter {
        name: "wan".into(),
        status: "Up".into(),
        ..Default::default()
    });
    d.route_to_domestic = Some("wan".into());
    assert!(d.system_only());
    d.derive(true);
    assert_ne!(d.observed_state, ObservedState::DirectHealthy);
    d.direct_probes.push(Probe {
        success: Some(true),
        ..Default::default()
    });
    d.derive(true);
    assert_eq!(d.observed_state, ObservedState::DirectHealthy);
    assert!(get_network_plan(Action::Repair, &d).is_ok());
    d.win_inet.proxy_enable = 1;
    d.derive(true);
    assert_ne!(d.observed_state, ObservedState::ProxyHealthy);
    d.proxy_probes.push(Probe {
        success: Some(true),
        ..Default::default()
    });
    d.derive(true);
    assert_eq!(d.observed_state, ObservedState::ProxyHealthy);
    assert!(repair_unnecessary(&d));
    d.win_inet.auto_config_url = "pac".into();
    assert!(!d.system_only());
    d.win_inet.auto_config_url.clear();
    d.listening_on_port[0].owning_process = 12;
    assert!(!d.system_only());
    d.listening_on_port[0].owning_process = 7;
    d.tun_adapter.push(Adapter {
        status: "Up".into(),
        ..Default::default()
    });
    assert!(!d.system_only());
    d.tun_adapter.clear();
    d.win_inet.proxy_server = "127.0.0.1:10809".into();
    assert!(!d.system_only());
}

fn outcome(target: &Target, bits: u16) -> Probe {
    let mut p = skipped(target);
    match bits & 3 {
        0 => {
            p.success = Some(true);
            p.http_status = Some("200".into());
            p.exit_code = Some(0);
        }
        1 => {
            p.success = Some(false);
            p.http_status = Some("501".into());
            p.exit_code = Some(0);
        }
        2 => p.error = Some("fixture".into()),
        _ => (),
    }
    p
}

#[test]
fn all_probe_outcomes_preserve_verdict_plan_and_required_evidence() {
    let targets = [0, 1, 2, 3].map(|i| Target {
        url: i.to_string(),
        status_pattern: String::new(),
    });
    let (proxy, direct) = targets.split_at(2);
    for case in 0..14 {
        for bits in 0..256u16 {
            let at = |i: usize| outcome(&targets[i], bits >> (2 * i));
            // Reference path uses the original order and the unmodified health rules.
            let mut full = fixture(case);
            full.proxy_probes = if full.effective_port.is_some() {
                vec![at(0), at(1)]
            } else {
                proxy.iter().map(skipped).collect()
            };
            full.direct_probes = vec![at(2), at(3)];
            full.derive(true);
            let plan = |d: &NetworkDiagnostics| {
                get_network_plan(Action::Repair, d)
                    .map(|p| serde_json::to_value(p).unwrap())
                    .map_err(|e| e.to_string())
            };
            let expected = plan(&full);
            for path in ["panel", "repair", "watch"] {
                let mut d = fixture(case);
                let mut next = if d.effective_port.is_some() { 0 } else { 2 };
                let mut reports = 0;
                run_probes(
                    &mut d,
                    proxy,
                    direct,
                    |target, port| {
                        assert_eq!(port, (next < 2).then_some(10808));
                        assert_eq!(target.url, targets[next].url);
                        next += 1;
                        at(next - 1)
                    },
                    |partial| {
                        reports += 1;
                        assert_eq!(partial.observed_state, ObservedState::ProxyHealthy);
                        path == "watch" || path == "repair" && repair_unnecessary(partial)
                    },
                );
                assert_eq!(d.observed_state, full.observed_state);
                assert_eq!(d.summary, full.summary);
                assert_eq!(plan(&d), expected);
                let positive = full.observed_state == ObservedState::ProxyHealthy;
                assert_eq!(reports, usize::from(positive));
                let stop = positive
                    && (path == "watch"
                        || path == "repair"
                            && expected.as_ref().is_ok_and(|p| p["no_change"] == true));
                if stop {
                    assert_eq!(next, if bits & 3 == 0 { 1 } else { 2 });
                    assert!(!d.all_failed(2, 2));
                } else {
                    assert_eq!(next, 4);
                    assert_eq!(
                        serde_json::to_value(&d).unwrap(),
                        serde_json::to_value(&full).unwrap()
                    );
                    assert_eq!(d.all_failed(2, 2), case != 10 && bits == 0x55);
                }
            }
        }
    }
}

#[test]
fn missing_or_partial_results_never_qualify_for_wifi_restart() {
    let mut d = NetworkDiagnostics::default();
    assert!(!d.all_failed(0, 0));
    let failed = || Probe {
        success: Some(false),
        ..Default::default()
    };
    d.proxy_probes = vec![failed(), failed()];
    d.direct_probes = vec![failed()];
    assert!(!d.all_failed(2, 2));
    d.direct_probes.push(failed());
    assert!(d.all_failed(2, 2));
}

#[test]
#[ignore = "Read-only live timing, uses the configured HTTPS endpoints"]
fn measure_read_only_paths() -> Result<()> {
    let c = Config::load()?;
    let start = std::time::Instant::now();
    let mut milestones = Vec::new();
    let d = inspect_panel(&c, true, |d| {
        milestones.push((start.elapsed().as_millis(), d.observed_state))
    })?;
    println!(
        "stages_ms={milestones:?} full_ms={} verdict={:?} probes={} errors={}",
        start.elapsed().as_millis(),
        d.observed_state,
        d.proxy_probes.len() + d.direct_probes.len(),
        d.errors.len()
    );
    let start = std::time::Instant::now();
    let d = check_proxy(&c, repair_unnecessary)?;
    println!(
        "precheck_ms={} verdict={:?} probes={} no_change={}",
        start.elapsed().as_millis(),
        d.observed_state,
        d.proxy_probes.len() + d.direct_probes.len(),
        repair_unnecessary(&d)
    );
    Ok(())
}
