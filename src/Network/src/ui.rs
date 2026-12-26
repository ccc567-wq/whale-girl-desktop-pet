use crate::{
    config::Config,
    diagnostics::{self, NetworkDiagnostics},
    dispatch,
    native::{self, Process},
    state, watch, Result,
};
use serde_json::{json, Value};
use std::{
    env,
    path::PathBuf,
    sync::mpsc::{channel, Sender},
    thread,
    time::{Duration, Instant},
};
use tao::{
    dpi::LogicalSize,
    event::{Event, WindowEvent},
    event_loop::{ControlFlow, EventLoopBuilder, EventLoopProxy},
    platform::{run_return::EventLoopExtRunReturn, windows::WindowExtWindows},
    window::WindowBuilder,
};
use wry::{NewWindowResponse, WebContext, WebViewBuilder};
enum Message {
    Ipc(String),
    Confirm(u64, Vec<Process>, Sender<bool>),
    Progress(u64, Value),
    Done(u64, Value),
    Log(String),
}
// Limit WebView traffic to the visible fields. Full diagnostics stay in Rust.
fn panel(d: &NetworkDiagnostics, instance: Option<bool>) -> Value {
    json!({
        "Timestamp": d.timestamp, "Summary": d.summary, "ObservedState": d.observed_state,
        "EffectivePort": d.effective_port, "ListenerCount": d.listening_on_port.len(),
        "RouteToForeign": d.route_to_foreign, "RouteToDomestic": d.route_to_domestic,
        "Tun": d.tun_adapter.first().map(|a| json!({"Name":a.name,"Status":a.status,"Description":a.description})),
        "WinInet": d.win_inet, "State": d.state, "Errors": d.errors,
        "SystemOnly": d.system_only(), "EnableTun": d.enable_tun,
        "Registration": d.state.registration, "WatchSignal": instance,
    })
}
fn background(bus: EventLoopProxy<Message>, id: u64, action: String, probe: bool) {
    thread::spawn(move || {
        let confirm = |clients: &[Process]| {
            let (tx, rx) = channel();
            bus.send_event(Message::Confirm(id, clients.to_vec(), tx))
                .is_ok()
                && rx.recv_timeout(Duration::from_secs(120)).unwrap_or(false)
        };
        let result = (|| -> Result<Value> {
            let c = Config::load()?;
            if matches!(action.as_str(), "inspect" | "diagnose") {
                let instance = native::mutex_present(watch::INSTANCE);
                let d = diagnostics::inspect_panel(&c, probe, |partial| {
                    let _ = bus.send_event(Message::Progress(
                        id,
                        json!({
                            "partial": true, "diagnostics": panel(partial, instance)
                        }),
                    ));
                })?;
                return Ok(json!({"diagnostics":panel(&d, instance)}));
            }
            let v = dispatch(&c, &action, probe, false, &confirm)?;
            let mut result = json!({"message":v["Summary"]});
            if matches!(action.as_str(), "repair" | "direct") {
                result["verified"] = json!({
                    "at": chrono::Local::now().to_rfc3339(),
                    "mode": if action == "repair" { "国外代理" } else { "国内直连" }
                });
            }
            match diagnostics::inspect_panel(&c, false, |_| {}) {
                Ok(d) => result["diagnostics"] = panel(&d, native::mutex_present(watch::INSTANCE)),
                Err(e) => result["error"] = json!(e.to_string()),
            }
            Ok(result)
        })()
        .unwrap_or_else(|e| json!({"error":e.to_string()}));
        let _ = bus.send_event(Message::Done(id, result));
    });
}
pub fn run(smoke: bool, probe: bool) -> Result<()> {
    let mut events = EventLoopBuilder::<Message>::with_user_event().build();
    let mut wb = WindowBuilder::new()
        .with_title("v2rayN 网络控制面板")
        .with_decorations(false)
        .with_visible(true)
        .with_inner_size(LogicalSize::new(570., 440.))
        .with_min_inner_size(LogicalSize::new(440., 440.));
    if smoke {
        wb = wb.with_position(tao::dpi::PhysicalPosition::new(-32000, -32000));
    }
    let window = wb.build(&events)?;
    unsafe {
        let round = 2i32;
        windows_sys::Win32::Graphics::Dwm::DwmSetWindowAttribute(
            window.hwnd() as _,
            33,
            &round as *const _ as _,
            4,
        );
    }
    let bus = events.create_proxy();
    let ipc = bus.clone();
    let profile = PathBuf::from(env::var_os("LOCALAPPDATA").ok_or("缺少 LOCALAPPDATA")?)
        .join("WhalePetNetworkPanel")
        .join("WebView2");
    let mut context = WebContext::new(Some(profile));
    let web = WebViewBuilder::new_with_web_context(&mut context)
        .with_html(include_str!("../ui/index.html"))
        .with_background_color((11, 17, 32, 255))
        .with_devtools(false)
        .with_navigation_handler(|url| url == "about:blank" || url.starts_with("data:text/html"))
        .with_new_window_req_handler(|_, _| NewWindowResponse::Deny)
        .with_ipc_handler(move |req| {
            let _ = ipc.send_event(Message::Ipc(req.into_body()));
        })
        .build(&window)?;
    let deadline = Instant::now() + Duration::from_secs(25);
    let mut ready = false;
    let mut busy = false;
    let mut preview = false;
    let mut generation = 0u64;
    let mut pending = None::<Sender<bool>>;
    let mut next_log = Instant::now();
    let mut reading = false;
    events.run_return(|ev, _, flow| {
        let now = Instant::now();
        *flow = ControlFlow::WaitUntil(if smoke { deadline } else { next_log });
        let send = |v: Value| web.evaluate_script(&format!("window.updatePanel({v})"));
        match ev {
            Event::UserEvent(Message::Ipc(s)) => match s.as_str() {
                "ready" if smoke => {
                    let _ = web.evaluate_script("if(document.querySelectorAll('.metric').length===4 && document.querySelectorAll('.mode').length===2 && typeof window.updatePanel==='function' && document.querySelector('details').open===false) window.ipc.postMessage('smoke-ok')");
                }
                "smoke-ok" if smoke => {
                    ready = true;
                    *flow = ControlFlow::Exit
                }
                _ if smoke => {}
                "ready" if !ready => {
                    ready = true;
                    preview = true;
                    busy = true;
                    let _ = send(json!({"preview":true}));
                    generation += 1;
                    background(bus.clone(), generation, "inspect".into(), probe)
                }
                "close" if !busy || preview => *flow = ControlFlow::Exit,
                "min" => window.set_minimized(true),
                "drag" => { let _ = window.drag_window(); }
                "yes" | "no" => {
                    if let Some(tx) = pending.take() {
                        let _ = tx.send(s == "yes");
                    }
                }
                _ if ready && (!busy || preview) && (matches!(s.as_str(),
                    "repair" | "direct" | "diagnose" | "export-snapshot" | "sync-guard" |
                    "clean-guard" | "watch-on" | "watch-off") || s.starts_with("guard/")) => {
                    preview = false;
                    busy = true;
                    let _ = send(json!({"busy":true,"action":s}));
                    generation += 1;
                    background(bus.clone(), generation, s, probe)
                }
                _ => {}
            },
            Event::UserEvent(Message::Progress(id, v)) if busy && id == generation => {
                let _ = send(v);
            }
            Event::UserEvent(Message::Done(id, v)) if busy && id == generation => {
                busy = false;
                preview = false;
                pending = None;
                let _ = send(v);
            }
            Event::UserEvent(Message::Confirm(id, clients, tx)) if busy && id == generation => {
                pending = Some(tx);
                let _ = send(json!({"confirm":clients}));
            }
            Event::UserEvent(Message::Log(s)) => {
                reading = false;
                let mut log = json!({});
                log["logs"] = Value::String(s);
                let _ = send(log);
            }
            Event::WindowEvent { event: WindowEvent::CloseRequested, .. } if !busy || preview => *flow = ControlFlow::Exit,
            Event::MainEventsCleared if smoke && now >= deadline => *flow = ControlFlow::Exit,
            Event::MainEventsCleared if !smoke && now >= next_log => {
                next_log = now + Duration::from_secs(2);
                *flow = ControlFlow::WaitUntil(next_log);
                if ready && !reading {
                    reading = true;
                    let sender = bus.clone();
                    thread::spawn(move || {
                        let s = state::tail().unwrap_or_else(|e|format!("日志读取失败 · {e}"));
                        let _ = sender.send_event(Message::Log(s));
                    });
                }
            }
            _ => {}
        }
    });
    if smoke && !ready {
        return Err("WebView2 页面或 IPC 往返超时".into());
    }
    Ok(())
}
