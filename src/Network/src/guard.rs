use crate::{
    config::Config,
    native::{self, Process},
    network, Result,
};
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::{
    collections::{BTreeMap, BTreeSet},
    env, fs,
    os::windows::fs::MetadataExt,
    path::{Path, PathBuf},
};
use windows::{
    core::{Interface, BSTR, HSTRING},
    Management::Deployment::PackageManager,
    Win32::{
        Foundation::VARIANT_TRUE,
        NetworkManagement::WindowsFirewall::*,
        System::{
            Com::*,
            Ole::*,
            Variant::*,
            WinRT::{RoInitialize, RoUninitialize, RO_INIT_MULTITHREADED},
        },
    },
};
use winreg::{enums::HKEY_LOCAL_MACHINE, RegKey};

const GROUP: &str = "WhalePetNetworkPanel";
struct Apartment;
impl Apartment {
    fn enter() -> Result<Self> {
        unsafe { RoInitialize(RO_INIT_MULTITHREADED)? }
        Ok(Self)
    }
}
impl Drop for Apartment {
    fn drop(&mut self) {
        unsafe { RoUninitialize() }
    }
}

pub fn sensitive_clients() -> Result<Vec<Process>> {
    let me = native::current()?;
    let mut list = Vec::new();
    let pattern = regex::Regex::new(
        r#"(?i)(?:\bwb-proxy\b|@anthropic-ai[\\/]claude-code(?:[\\/"\s]|$)|[\\/]claude-code[\\/])"#,
    )?;
    for (pid, name) in native::processes(&["claude.exe", "node.exe"])? {
        let mut session = 0;
        native::check(unsafe {
            windows_sys::Win32::System::RemoteDesktop::ProcessIdToSessionId(pid, &mut session)
        })?;
        if session != me.session_id {
            continue;
        }
        let h = match native::open(pid, 0) {
            Err(e) if e.raw_os_error() == Some(87) => continue,
            r => r?,
        };
        let p = native::identity(h.0)?;
        if native::same_user(&p, &me)
            && p.name == name
            && (name == "claude.exe" || pattern.is_match(&native::command_line(h.0)?))
        {
            list.push(p)
        }
    }
    list.sort_by_key(|p| p.pid);
    Ok(list)
}
fn scan(dir: &Path, all_exe: bool, paths: &mut Vec<PathBuf>) -> Result<()> {
    let mut dirs = vec![dir.to_owned()];
    while let Some(d) = dirs.pop() {
        for entry in fs::read_dir(d)? {
            let e = entry?;
            let m = e.metadata()?;
            if m.file_attributes() & 0x400 != 0 {
                continue;
            }
            let p = e.path();
            if m.is_dir() {
                dirs.push(p)
            } else if p
                .file_name()
                .is_some_and(|n| n.eq_ignore_ascii_case("claude.exe"))
                || (all_exe && p.extension().is_some_and(|n| n.eq_ignore_ascii_case("exe")))
            {
                paths.push(p)
            }
        }
    }
    Ok(())
}
fn programs(c: &Config) -> Result<Vec<String>> {
    let mut paths = c.claude_paths.clone();
    if let Some(path) = env::var_os("PATH") {
        paths.extend(
            env::split_paths(&path)
                .filter(|p| p.is_absolute())
                .map(|p| p.join("claude.exe")),
        )
    }
    for (pid, _) in native::processes(&["claude.exe"])? {
        if let Ok(h) = native::open(pid, 0) {
            if let Ok(p) = native::identity(h.0) {
                paths.push(p.executable_path)
            }
        }
    }
    if c.claude_npm_directory.try_exists()? {
        scan(&c.claude_npm_directory, false, &mut paths)?
    }
    let packages = PackageManager::new()?
        .FindPackagesByUserSecurityId(&HSTRING::new())?
        .First()?;
    while packages.HasCurrent()? {
        let p = packages.Current()?;
        if p.Id()?
            .Name()?
            .to_string()
            .to_lowercase()
            .contains("claude")
        {
            scan(Path::new(&p.InstalledPath()?.to_string()), true, &mut paths)?
        }
        packages.MoveNext()?;
    }
    let mut found = BTreeSet::new();
    for p in paths {
        if p.is_file() {
            found.insert(p.to_string_lossy().to_lowercase());
        }
    }
    Ok(found.into_iter().collect())
}
#[derive(Debug, Clone, PartialEq, Eq, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct Rule {
    pub name: String,
    pub program: String,
}
fn wanted(program: &str) -> Rule {
    let key = program.to_lowercase();
    let hash = format!("{:X}", Sha256::digest(key.as_bytes()));
    Rule {
        name: format!("V2NP-{}", &hash[..24]),
        program: key,
    }
}
#[derive(Default, Debug, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct Plan {
    pub add: Vec<Rule>,
    pub update: Vec<Rule>,
    pub keep: Vec<Rule>,
    pub stale: Vec<String>,
    pub aliases: Vec<String>,
    pub profiles_ready: bool,
    pub effective: bool,
}
fn diff(
    paths: &[String],
    current: &BTreeMap<String, (String, bool)>,
    aliases: Vec<String>,
    profiles_ready: bool,
) -> Plan {
    let mut p = Plan {
        profiles_ready,
        aliases,
        ..Default::default()
    };
    let mut names = BTreeSet::new();
    for path in paths {
        let rule = wanted(path);
        names.insert(rule.name.clone());
        match current.get(&rule.name) {
            None => p.add.push(rule),
            Some((path, true)) if *path == rule.program => p.keep.push(rule),
            _ => p.update.push(rule),
        }
    }
    p.stale = current
        .keys()
        .filter(|k| !names.contains(*k))
        .cloned()
        .collect();
    p.effective = !paths.is_empty()
        && !p.aliases.is_empty()
        && profiles_ready
        && p.add.is_empty()
        && p.update.is_empty();
    p
}
unsafe fn alias_array(names: &[String]) -> Result<VARIANT> {
    let array = SafeArrayCreateVector(VT_VARIANT, 0, names.len() as u32);
    if array.is_null() {
        return Err("无法分配接口列表".into());
    }
    let mut v = VARIANT::default();
    let inner = &mut *v.Anonymous.Anonymous;
    inner.vt = VT_ARRAY | VT_VARIANT;
    inner.Anonymous.parray = array;
    for (i, s) in names.iter().enumerate() {
        let value = VARIANT::from(s.as_str());
        SafeArrayPutElement(array, &(i as i32), &value as *const _ as _)?
    }
    Ok(v)
}
unsafe fn read_aliases(v: VARIANT) -> Result<Vec<String>> {
    if v.is_empty() || v.vt() == VT_NULL {
        return Ok(Vec::new());
    }
    let t = v.vt();
    if t != VT_ARRAY | VT_VARIANT && t != VT_ARRAY | VT_BSTR {
        return Err("防火墙网卡绑定格式未知".into());
    }
    let a = v.Anonymous.Anonymous.Anonymous.parray;
    let mut result = Vec::new();
    for i in SafeArrayGetLBound(a, 1)?..=SafeArrayGetUBound(a, 1)? {
        let s = if t == VT_ARRAY | VT_BSTR {
            let mut s = BSTR::new();
            SafeArrayGetElement(a, &i, &mut s as *mut _ as _)?;
            s.to_string()
        } else {
            let mut elem = VARIANT::default();
            SafeArrayGetElement(a, &i, &mut elem as *mut _ as _)?;
            if elem.vt() != VT_BSTR {
                return Err("网卡名格式未知".into());
            }
            elem.Anonymous.Anonymous.Anonymous.bstrVal.to_string()
        };
        result.push(s)
    }
    result.sort();
    Ok(result)
}
unsafe fn policy() -> Result<INetFwPolicy2> {
    Ok(CoCreateInstance(&NetFwPolicy2, None, CLSCTX_INPROC_SERVER)?)
}
type RuleInventory = (Vec<(String, INetFwRule)>, BTreeMap<String, usize>);
unsafe fn rules(rules: &INetFwRules) -> Result<RuleInventory> {
    let iter: IEnumVARIANT = rules._NewEnum()?.cast()?;
    let mut owned = Vec::new();
    let mut counts = BTreeMap::new();
    loop {
        let mut values = [VARIANT::default()];
        let mut n = 0;
        iter.Next(&mut values, &mut n).ok()?;
        if n == 0 {
            break;
        }
        let v = &values[0];
        let rule: INetFwRule = match v.vt() {
            VT_DISPATCH => v
                .Anonymous
                .Anonymous
                .Anonymous
                .pdispVal
                .as_ref()
                .ok_or("空规则")?
                .cast()?,
            VT_UNKNOWN => v
                .Anonymous
                .Anonymous
                .Anonymous
                .punkVal
                .as_ref()
                .ok_or("空规则")?
                .cast()?,
            _ => return Err("未知规则类型".into()),
        };
        let name = rule.Name()?.to_string();
        *counts.entry(name.to_lowercase()).or_default() += 1;
        if rule.Grouping()? == GROUP {
            owned.push((name, rule))
        }
    }
    Ok((owned, counts))
}
unsafe fn read_plan(c: &Config, paths: &[String]) -> Result<Plan> {
    let aliases = network::adapters(c)?
        .into_iter()
        .filter(|a| a.physical)
        .map(|a| a.name)
        .collect();
    plan_for_interfaces(paths, aliases)
}

// Reuse only the current diagnostic inventory. Writers and protection checks
// always call read_plan and acquire fresh adapter and firewall data.
pub fn diagnostic_plan(c: &Config, physical: &[network::Adapter]) -> Result<Plan> {
    let _apt = Apartment::enter()?;
    let aliases = physical.iter().map(|a| a.name.clone()).collect();
    unsafe { plan_for_interfaces(&programs(c)?, aliases) }
}
unsafe fn plan_for_interfaces(paths: &[String], mut aliases: Vec<String>) -> Result<Plan> {
    let fw = policy()?;
    aliases.sort();
    aliases.dedup();
    let mut ready = fw.LocalPolicyModifyState()? == NET_FW_MODIFY_STATE_OK;
    for (ty, key) in [
        (NET_FW_PROFILE2_DOMAIN, "DomainProfile"),
        (NET_FW_PROFILE2_PRIVATE, "PrivateProfile"),
        (NET_FW_PROFILE2_PUBLIC, "PublicProfile"),
    ] {
        ready &= fw.get_FirewallEnabled(ty)?.as_bool();
        let excluded = read_aliases(fw.get_ExcludedInterfaces(ty)?)?;
        ready &= !excluded
            .iter()
            .any(|e| aliases.iter().any(|a| a.eq_ignore_ascii_case(e)));
        match RegKey::predef(HKEY_LOCAL_MACHINE).open_subkey(format!(
            r"SOFTWARE\Policies\Microsoft\WindowsFirewall\{key}"
        )) {
            Ok(k) => {
                ready &= crate::state::optional::<u32>(&k, "AllowLocalPolicyMerge")? != Some(0)
            }
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => {}
            Err(e) => return Err(e.into()),
        }
    }
    let (owned, counts) = rules(&fw.Rules()?)?;
    let mut current = BTreeMap::new();
    let targets: BTreeSet<_> = paths.iter().map(|p| wanted(p).name).collect();
    let mut legacy = Vec::new();
    for (name, r) in owned {
        if !targets.contains(&name) {
            legacy.push(name);
            continue;
        }
        if counts[&name.to_lowercase()] != 1 {
            return Err(format!("存在同名防火墙规则：{name}").into());
        }
        let matched = r.Enabled()?.as_bool()
            && r.Direction()? == NET_FW_RULE_DIR_OUT
            && r.Action()? == NET_FW_ACTION_BLOCK
            && r.Profiles()? == NET_FW_PROFILE2_ALL.0
            && r.Protocol()? == NET_FW_IP_PROTOCOL_ANY.0
            && r.LocalAddresses()? == "*"
            && r.RemoteAddresses()? == "*"
            && r.InterfaceTypes()?.to_string().eq_ignore_ascii_case("All")
            && r.ServiceName()?.is_empty()
            && read_aliases(r.Interfaces()?)? == aliases;
        current.insert(
            name,
            (r.ApplicationName()?.to_string().to_lowercase(), matched),
        );
    }
    let mut p = diff(paths, &current, aliases, ready);
    p.stale = legacy;
    p.stale.sort();
    if p.add
        .iter()
        .any(|r| counts.contains_key(&r.name.to_lowercase()))
    {
        return Err("目标规则名与其他组冲突".into());
    }
    Ok(p)
}
pub fn get_guard_plan(c: &Config) -> Result<Plan> {
    let _apt = Apartment::enter()?;
    unsafe { read_plan(c, &programs(c)?) }
}
unsafe fn remove(names: &[String], store: &INetFwRules) -> Result<()> {
    for name in names {
        let (owned, counts) = rules(store)?;
        let key = name.to_lowercase();
        let Some(total) = counts.get(&key) else {
            continue;
        };
        if owned
            .iter()
            .filter(|(n, _)| n.to_lowercase() == key)
            .count()
            != *total
        {
            return Err("清理前规则归属发生变化".into());
        }
        store.Remove(&name.as_str().into())?
    }
    Ok(())
}
pub fn invoke_guard_sync(c: &Config) -> Result<()> {
    let _apt = Apartment::enter()?;
    let paths = programs(c)?;
    unsafe {
        let p = read_plan(c, &paths)?;
        if paths.is_empty() || p.aliases.is_empty() || !p.profiles_ready {
            return Err("缺少可保护程序、物理网卡或有效防火墙策略".into());
        }
        let store = policy()?.Rules()?;
        let aliases = alias_array(&p.aliases)?;
        for r in p.add.iter().chain(&p.update) {
            let rule: INetFwRule = CoCreateInstance(&NetFwRule, None, CLSCTX_INPROC_SERVER)?;
            rule.SetName(&r.name.as_str().into())?;
            rule.SetGrouping(&GROUP.into())?;
            rule.SetApplicationName(&r.program.as_str().into())?;
            rule.SetDirection(NET_FW_RULE_DIR_OUT)?;
            rule.SetAction(NET_FW_ACTION_BLOCK)?;
            rule.SetProtocol(NET_FW_IP_PROTOCOL_ANY.0)?;
            rule.SetProfiles(NET_FW_PROFILE2_ALL.0)?;
            rule.SetInterfaces(&aliases)?;
            rule.SetEnabled(VARIANT_TRUE)?;
            store.Add(&rule)?;
        }
        let checked = read_plan(c, &paths)?;
        if !checked.effective {
            return Err("新规则未通过核验，已保留旧规则".into());
        }
        remove(&checked.stale, &store)?;
        let final_plan = read_plan(c, &paths)?;
        if !final_plan.effective || !final_plan.stale.is_empty() {
            return Err("护栏最终核验未通过".into());
        }
        Ok(())
    }
}
pub fn invoke_guard_cleanup() -> Result<()> {
    let _apt = Apartment::enter()?;
    unsafe {
        let store = policy()?.Rules()?;
        let names = rules(&store)?
            .0
            .into_iter()
            .map(|(n, _)| n)
            .collect::<Vec<_>>();
        remove(&names, &store)?;
        if !rules(&store)?.0.is_empty() {
            return Err("规则组仍有残留".into());
        }
        Ok(())
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn rule_diff_partitions_changes() {
        let paths = vec!["a".into(), "b".into(), "c".into()];
        let current = BTreeMap::from([
            (wanted("a").name, ("a".into(), true)),
            (wanted("b").name, ("b".into(), false)),
            ("obsolete".into(), ("d".into(), true)),
        ]);
        let p = diff(&paths, &current, vec!["Wi-Fi".into()], true);
        assert_eq!(p.keep, [wanted("a")]);
        assert_eq!(p.update, [wanted("b")]);
        assert_eq!(p.add, [wanted("c")]);
        assert_eq!(p.stale, ["obsolete"]);
        assert!(!p.effective)
    }
}
