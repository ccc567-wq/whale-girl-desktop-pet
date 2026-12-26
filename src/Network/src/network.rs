use crate::{config::Config, native, Result};
use serde::Serialize;
use std::{
    collections::BTreeMap,
    io,
    net::{Ipv4Addr, Ipv6Addr},
    ptr::{null, null_mut},
};
use windows_sys::Win32::{Foundation::*, NetworkManagement::IpHelper::*, Networking::WinSock::*};

#[derive(Debug, Clone, Serialize, Default)]
#[serde(rename_all = "PascalCase")]
pub struct Adapter {
    pub interface_guid: String,
    pub name: String,
    pub description: String,
    pub index: u32,
    pub status: String,
    pub physical: bool,
    pub wifi: bool,
    pub tun: bool,
    pub addresses: Vec<String>,
    pub gateways: Vec<String>,
}
pub fn status(code: u32) -> Result<()> {
    if code == 0 {
        Ok(())
    } else {
        Err(io::Error::from_raw_os_error(code as i32).into())
    }
}
fn table(mut read: impl FnMut(*mut usize, &mut u32) -> u32) -> Result<Vec<usize>> {
    let mut size = 16384;
    for _ in 0..5 {
        let mut buf = native::buffer(size);
        let code = read(buf.as_mut_ptr(), &mut size);
        if code == ERROR_BUFFER_OVERFLOW || code == ERROR_INSUFFICIENT_BUFFER {
            continue;
        }
        if code == ERROR_NO_DATA {
            return Ok(Vec::new());
        }
        status(code)?;
        return Ok(buf);
    }
    Err("网卡或监听表在读取期间持续变化".into())
}
unsafe fn ip(addr: SOCKET_ADDRESS) -> Option<String> {
    if addr.lpSockaddr.is_null() {
        return None;
    }
    match (*addr.lpSockaddr).sa_family {
        AF_INET => Some(
            Ipv4Addr::from(
                (*(addr.lpSockaddr as *const SOCKADDR_IN))
                    .sin_addr
                    .S_un
                    .S_addr
                    .to_ne_bytes(),
            )
            .to_string(),
        ),
        AF_INET6 => Some(
            Ipv6Addr::from((*(addr.lpSockaddr as *const SOCKADDR_IN6)).sin6_addr.u.Byte)
                .to_string(),
        ),
        _ => None,
    }
}
pub fn adapters(c: &Config) -> Result<Vec<Adapter>> {
    unsafe {
        let names = Config::pattern(&c.tun_name_pattern)?;
        let descriptions = Config::pattern(&c.tun_description_pattern)?;
        let mut ptr = null_mut();
        status(GetIfTable2(&mut ptr))?;
        let mut rows = BTreeMap::new();
        for r in std::slice::from_raw_parts((*ptr).Table.as_ptr(), (*ptr).NumEntries as usize) {
            let name = native::string(r.Alias.as_ptr());
            let description = native::string(r.Description.as_ptr());
            let physical = r.InterfaceAndOperStatusFlags._bitfield & 3 == 1;
            let g = r.InterfaceGuid;
            let id = uuid::Uuid::from_fields(g.data1, g.data2, g.data3, &g.data4);
            rows.insert(
                r.InterfaceIndex,
                Adapter {
                    interface_guid: id.to_string(),
                    tun: !physical && names.is_match(&name) && descriptions.is_match(&description),
                    name,
                    description,
                    index: r.InterfaceIndex,
                    status: if r.AdminStatus == 2 {
                        "Disabled"
                    } else if r.OperStatus == 1 {
                        "Up"
                    } else {
                        "Down"
                    }
                    .into(),
                    physical,
                    wifi: physical && r.Type == IF_TYPE_IEEE80211,
                    ..Default::default()
                },
            );
        }
        FreeMibTable(ptr as _);
        let buf = table(|p, n| {
            GetAdaptersAddresses(
                AF_UNSPEC as _,
                GAA_FLAG_INCLUDE_GATEWAYS | GAA_FLAG_INCLUDE_ALL_INTERFACES,
                null(),
                p as _,
                n,
            )
        })?;
        if !buf.is_empty() {
            let mut ptr = buf.as_ptr() as *const IP_ADAPTER_ADDRESSES_LH;
            while let Some(r) = ptr.as_ref() {
                if let Some(a) = rows.get_mut(&r.Anonymous1.Anonymous.IfIndex) {
                    let mut u = r.FirstUnicastAddress;
                    while let Some(n) = u.as_ref() {
                        if let Some(s) = ip(n.Address) {
                            a.addresses.push(s)
                        }
                        u = n.Next
                    }
                    let mut g = r.FirstGatewayAddress;
                    while let Some(n) = g.as_ref() {
                        if let Some(s) = ip(n.Address) {
                            a.gateways.push(s)
                        }
                        g = n.Next
                    }
                    a.addresses.sort();
                    a.gateways.sort();
                }
                ptr = r.Next;
            }
        }
        Ok(rows.into_values().collect())
    }
}
pub fn route(addr: [u8; 4], adapters: &[Adapter]) -> Result<String> {
    let mut index = 0;
    status(unsafe { GetBestInterface(u32::from_ne_bytes(addr), &mut index) })?;
    adapters
        .iter()
        .find(|a| a.index == index)
        .map(|a| a.name.clone())
        .ok_or_else(|| "路由网卡不在清单中".into())
}
#[derive(Debug, Serialize, Default)]
#[serde(rename_all = "PascalCase")]
pub struct Listener {
    pub local_address: String,
    pub local_port: u16,
    pub owning_process: u32,
}
pub fn listeners(port: u16) -> Result<Vec<Listener>> {
    unsafe {
        let mut found = Vec::new();
        for family in [AF_INET, AF_INET6] {
            let buf = table(|p, n| {
                GetExtendedTcpTable(p as _, n, 0, family as _, TCP_TABLE_OWNER_PID_LISTENER, 0)
            })?;
            if buf.is_empty() {
                continue;
            }
            let n = *(buf.as_ptr() as *const u32) as usize;
            let rows = (buf.as_ptr() as *const u32).add(1);
            for i in 0..n {
                let (addr, raw, pid) = if family == AF_INET {
                    let r = &*(rows as *const MIB_TCPROW_OWNER_PID).add(i);
                    (
                        Ipv4Addr::from(r.dwLocalAddr.to_ne_bytes()).to_string(),
                        r.dwLocalPort,
                        r.dwOwningPid,
                    )
                } else {
                    let r = &*(rows as *const MIB_TCP6ROW_OWNER_PID).add(i);
                    (
                        Ipv6Addr::from(r.ucLocalAddr).to_string(),
                        r.dwLocalPort,
                        r.dwOwningPid,
                    )
                };
                if u16::from_be(raw as u16) == port {
                    found.push(Listener {
                        local_address: addr,
                        local_port: port,
                        owning_process: pid,
                    })
                }
            }
        }
        Ok(found)
    }
}
