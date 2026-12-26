fn main() {
    for key in ["WHALEPET_ICON", "WHALEPET_IMPORT_LIB", "WHALEPET_WEBVIEW_SDK"] {
        println!("cargo:rerun-if-env-changed={key}");
    }
    let icon = std::env::var("WHALEPET_ICON").expect("Use build.ps1 -WithNetwork");
    println!("cargo:rerun-if-changed={icon}");
    let out = std::path::PathBuf::from(std::env::var_os("OUT_DIR").unwrap());
    let archive = std::env::var("WHALEPET_IMPORT_LIB").expect("Use build.ps1 -WithNetwork");
    println!("cargo:rerun-if-changed={archive}");
    std::fs::copy(archive, out.join("libwindows.0.52.0.a")).expect("stage Windows import library");
    println!("cargo:rustc-link-search=native={}", out.display());
    let staged = out.join("panel-icon.ico");
    std::fs::copy(icon, &staged).expect("copy icon to ASCII build directory");
    let mut res = winresource::WindowsResource::new();
    res.set_toolkit_path(out.to_str().unwrap())
        .set_icon(staged.to_str().unwrap())
        .set("ProductName", "v2rayN 网络控制面板")
        .set("FileDescription", "v2rayN 网络控制中心 (Rust + WebView2)");
    res.write_resource_file(out.join("panel.rc"))
        .expect("write resource file");
    let ok = std::process::Command::new("windres")
        .current_dir(&out)
        .args([
            "--use-temp-file",
            "-i",
            "panel.rc",
            "-O",
            "coff",
            "-o",
            "panel.o",
        ])
        .status()
        .expect("run windres");
    assert!(ok.success(), "windres failed");
    println!("cargo:rustc-link-arg={}", out.join("panel.o").display());
}
