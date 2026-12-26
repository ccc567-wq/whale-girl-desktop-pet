use crate::Result;
use regex::{Regex, RegexBuilder};
use serde::{Deserialize, Serialize};
use std::{
    collections::HashSet,
    env, fs,
    path::{Path, PathBuf},
};

#[derive(Clone, Copy, Debug, PartialEq, Eq, Deserialize, Serialize)]
pub enum GuardMode {
    FirewallAndConfirmOnInterrupt,
    FirewallOnly,
    ManualOnly,
}
#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Target {
    pub url: String,
    pub status_pattern: String,
}
#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Config {
    #[serde(rename = "V2rayNDirectory")]
    pub directory: PathBuf,
    pub executable_path: PathBuf,
    pub gui_config_path: PathBuf,
    pub additional_main_paths: Vec<PathBuf>,
    pub tun_name_pattern: String,
    pub tun_description_pattern: String,
    pub guard_mode: GuardMode,
    pub claude_paths: Vec<PathBuf>,
    pub claude_npm_directory: PathBuf,
    pub proxy_targets: Vec<Target>,
    pub direct_targets: Vec<Target>,
    pub connect_timeout_seconds: u64,
    pub probe_timeout_seconds: u64,
    pub recovery_attempts: u64,
    pub recovery_delay_seconds: u64,
    pub client_exit_seconds: u64,
    pub allow_wifi_restart: bool,
    pub wifi_adapter_allow_list: Vec<String>,
    pub watch_interval_seconds: u64,
    pub watch_health_seconds: u64,
    pub watch_backoff_seconds: u64,
    pub watch_max_backoff_seconds: u64,
    pub watch_child_timeout_seconds: u64,
    pub worker_timeout_seconds: u64,
}
pub fn read_utf8(path: &Path) -> Result<String> {
    Ok(fs::read_to_string(path)
        .map_err(|e| format!("{} · {e}", path.display()))?
        .trim_start_matches('\u{feff}')
        .to_owned())
}
fn resolve(base: &Path, path: &Path) -> Result<PathBuf> {
    let mut value = path.to_str().ok_or("路径无法解析")?.to_string();
    if value.trim().is_empty() {
        return Err("配置含空路径".into());
    }
    for cap in Regex::new(r"%([^%]+)%")?.captures_iter(&path.to_string_lossy()) {
        value = value.replace(
            &cap[0],
            &env::var(&cap[1]).map_err(|_| format!("缺少环境变量 {}", &cap[1]))?,
        );
    }
    Ok(std::path::absolute(base.join(value))?)
}
impl Config {
    pub fn load() -> Result<Self> {
        let exe = env::current_exe()?;
        let root = exe.parent().ok_or("无法定位程序目录")?;
        let file = root.join("config.json");
        if file.try_exists()? {
            Self::parse(&read_utf8(&file)?, file.parent().unwrap())
        } else {
            Self::parse(
                include_str!("../config.example.json").trim_start_matches('\u{feff}'),
                root,
            )
        }
    }
    fn parse(raw: &str, base: &Path) -> Result<Self> {
        let mut c: Self = serde_json::from_str(raw.trim_start_matches('\u{feff}'))?;
        for n in [
            c.connect_timeout_seconds,
            c.probe_timeout_seconds,
            c.recovery_attempts,
            c.recovery_delay_seconds,
            c.client_exit_seconds,
            c.watch_interval_seconds,
            c.watch_health_seconds,
            c.watch_backoff_seconds,
            c.watch_max_backoff_seconds,
            c.watch_child_timeout_seconds,
            c.worker_timeout_seconds,
        ] {
            if !(1..=3600).contains(&n) {
                return Err("超时、重试次数及轮询间隔必须在 1–3600 之间".into());
            }
        }
        if c.watch_backoff_seconds > c.watch_max_backoff_seconds {
            return Err("退避上限小于初始值".into());
        }
        for targets in [&c.proxy_targets, &c.direct_targets] {
            let mut unique = HashSet::new();
            for target in targets {
                let url = url::Url::parse(&target.url)?;
                if url.scheme() != "https"
                    || url.host().is_none()
                    || target.status_pattern.is_empty()
                {
                    return Err("HTTPS 探针配置无效".into());
                }
                Regex::new(&target.status_pattern)?;
                unique.insert(url);
            }
            if unique.len() < 2 {
                return Err("每组至少需要两个不同的 HTTPS 探针".into());
            }
        }
        for pattern in [&c.tun_name_pattern, &c.tun_description_pattern] {
            if pattern.trim().is_empty() {
                return Err("TUN 匹配式为空".into());
            }
            Self::pattern(pattern)?;
        }
        c.directory = resolve(base, &c.directory)?;
        c.executable_path = resolve(&c.directory, &c.executable_path)?;
        c.gui_config_path = resolve(&c.directory, &c.gui_config_path)?;
        for p in c
            .additional_main_paths
            .iter_mut()
            .chain(c.claude_paths.iter_mut())
            .chain(std::iter::once(&mut c.claude_npm_directory))
        {
            *p = resolve(base, p)?
        }
        Ok(c)
    }
    pub fn pattern(s: &str) -> Result<Regex> {
        Ok(RegexBuilder::new(s).case_insensitive(true).build()?)
    }
    pub fn managed_path(&self, name: &str, path: &Path) -> bool {
        let key = path.to_string_lossy().to_lowercase();
        if name.eq_ignore_ascii_case("v2rayN.exe") {
            std::iter::once(&self.executable_path)
                .chain(&self.additional_main_paths)
                .any(|p| key == p.to_string_lossy().to_lowercase())
        } else {
            Path::new(&key).starts_with(self.directory.to_string_lossy().to_lowercase())
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn validates_default_config_and_rejects_invalid_policy() {
        let raw = include_str!("../config.example.json");
        let parse = |s: &str| Config::parse(s, Path::new(r"C:\fixture"));
        let c = parse(raw).unwrap();
        assert!(c.gui_config_path.starts_with(c.directory));
        for (from, to) in [
            ("https://www.qq.com/", "http://www.qq.com/"),
            ("https://www.qq.com/", "https://www.baidu.com/"),
            ("^204$", "["),
            ("ManualOnly", "Unknown"),
            ("\"WatchIntervalSeconds\": 5", "\"WatchIntervalSeconds\": 0"),
        ] {
            assert!(parse(&raw.replace(from, to)).is_err())
        }
    }
}
