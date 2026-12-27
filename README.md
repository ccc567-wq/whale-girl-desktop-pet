<p align="center"><img src="assets/icon.png" width="142" alt="鲸鱼娘，蓝发、白围裙，手里捧着一只杯子"></p>

# 鲸鱼娘桌宠

把鲸鱼娘拖到屏幕边上，点「陪我」听个笑话，点「工作」展开目标画板。

## 下载安装

| 系统 | 免安装包 | 版本与校验值 |
| --- | --- | --- |
| macOS 13 及以上，Apple 芯片或 Intel | **[下载 Mac 通用版 ZIP](https://github.com/ccc567-wq/whale-girl-desktop-pet/releases/download/macos-v1.0.0/WhalePet-macOS-v1.0.0-universal.zip)** | [Mac 1.0.0](https://github.com/ccc567-wq/whale-girl-desktop-pet/releases/tag/macos-v1.0.0) |
| Windows 10 / 11 x64 | **[下载 Windows x64 ZIP](https://github.com/ccc567-wq/whale-girl-desktop-pet/releases/download/v2.2.1/WhalePet-v2.2.1-win-x64.zip)** | [Windows 2.2.1](https://github.com/ccc567-wq/whale-girl-desktop-pet/releases/tag/v2.2.1) |

[所有版本](https://github.com/ccc567-wq/whale-girl-desktop-pet/releases) · [各平台功能](docs/平台兼容性.md) · [第三方项目](THIRD_PARTY.md) · [隐私与联网](docs/隐私与联网.md)

### 在 Mac 上打开

1. 下载 `WhalePet-macOS-v1.0.0-universal.zip`。双击解压，把 **鲸鱼娘桌宠.app** 拖到「应用程序」文件夹并打开。无需编译或安装额外运行时。
2. 轻点角色打招呼，按住拖动。「陪我」提供本地故事、笑话和互动，「工作」打开可拆分的目标画板。点击「…」或右键点角色，可设置专注计时、换壁纸或打开其他工具。
3. 通过屏幕上方菜单栏的波浪图标找回角色、取消置顶或退出。听写需手动开始，消息需点击「读取本机会话」。

这个版本采用临时签名（ad hoc），没有 Apple Developer ID 签名和公证。首次启动时系统可能拦截。请从本仓库下载并核对发布页的 SHA-256，确认来源后参考 [Apple 的安全打开说明](https://support.apple.com/zh-cn/102445)。可在终端运行下列命令校验下载文件。

```sh
shasum -a 256 ~/Downloads/WhalePet-macOS-v1.0.0-universal.zip
```

[Mac 使用说明](macOS/使用说明.txt) · [Swift 源码](macOS/Sources) · [双架构测试记录](https://github.com/ccc567-wq/whale-girl-desktop-pet/actions/runs/52052928550)。安装 Xcode 命令行工具后，可在仓库根目录运行 `bash macOS/build.sh` 构建并测试通用包。

### 在 Windows 上打开

1. 在 Windows 10 / 11 x64 上下载 `WhalePet-v2.2.1-win-x64.zip`，右键选择「全部解压」。请保留解压后的目录结构。
2. 打开 `WhalePet` 文件夹，双击 **`鲸鱼娘桌宠.exe`**。本地互动和目标画板无需账号、API 密钥或编译环境。
3. 工具栏点「陪我」开始互动，点「工作」打开画板。退出时右键工具栏，选择「运行状态 → 退出鲸鱼娘 → 确认退出」。下次使用时再次双击即可。全屏游戏或演示时桌宠会暂时隐藏。

需要 [.NET Framework 4.8 或 4.8.1](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)。ZIP 已包含壁纸工具和网络面板。网络面板还需要 [WebView2 运行时](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) 和自行配置的 v2rayN。「任务」依赖 Argus，听写与消息也各需对应客户端，详见[Windows 工具栏](#windows-工具栏)。

桌宠不设置开机自启。程序未做代码签名。可在下载目录用 `Get-FileHash .\WhalePet-v2.2.1-win-x64.zip -Algorithm SHA256` 核对发布页的校验值。设置、画板和收藏保存在本机用户目录，更新时请先退出桌宠，再解压到新目录。

<p align="center"><img src="assets/wave.png" width="390" alt="鲸鱼娘挥手的四帧动作"></p>

## Windows 源码构建（可选）

在 64 位 Windows 的普通用户目录中检出仓库。需要 Windows PowerShell 5.1、.NET Framework 4.8 系列及其 WPF 组件。打开仓库根目录，在 PowerShell 中运行下面的命令。

```powershell
.\build.ps1 -Test
& '.\dist\鲸鱼娘桌宠.exe'
```

第一行编译并执行离线测试，第二行才会显示桌宠。脚本不部署到开始菜单，也不设置开机启动。首次启动可以直接打开「陪我」和「工作」，本地互动与画板无需配置 API。要带上网络面板，请按下文构建。

## Windows 工具栏

| 入口 | 实际功能 | 需要准备什么 |
| --- | --- | --- |
| 陪我 | 聊聊、故事、冷笑话、打打气、名言和小游戏 | 本地内容直接用。生成新故事或在线聊天需要自行开启 DeepSeek 服务 |
| 工作 | 在桌宠中展开或唤回目标画板 | 内置，无需另装 |
| 网络 | 查看连接状态、直连与代理，打开维护面板 | 免安装版已带面板，另装并配置 v2rayN |
| 任务 | 启动 [Ray-lea/Argus](https://github.com/Ray-lea/Argus) 任务管理器 | 另装 Argus，桌宠只负责启动它 |
| 换壁纸 | 通过每日壁纸工具获取、检查和设置静态背景 | 免安装版和默认构建均包含此工具。空图库时需要联网取图 |
| 收藏 | 保存当前图库原图，去重后可用于本机推荐 | 仅支持本工具管理的图。右键菜单可打开收藏夹 |
| 麦克风 | 向当前输入框发送 `Ctrl + Win + Shift`，开始或结束听写 | 先给微信输入法配置同样的快捷键，再点目标输入框 |
| 消息跳转 | 显示最近 20 条符合条件的 Codex 会话，可筛未读、点击返回对话 | 需主动开启本地读取，安装可处理 `codex://` 的客户端 |
| 目标画板 | 管理项目、分区和多级目标，勾选叶节点后汇总进度 | 与「工作」共用一份本地画板，[源码在这里](src/GoalBoard) |

右键工具栏可以找到壁纸、收藏夹、置顶、跟随和工具入口。若看不到换壁纸和收藏，检查「展开后显示换壁纸和收藏」。[工具栏入口](src/Pet/集成.cs) 与 [菜单命令](src/Pet/Core/CommandCatalog.cs) 可直接对照。

## Windows 可选功能

使用免安装版时，以下路径中的 `dist` 对应解压出的 `WhalePet` 文件夹，即 `鲸鱼娘桌宠.exe` 所在位置。

### 任务管理器

从 [Argus v0.9.1](https://github.com/Ray-lea/Argus/releases/tag/v0.9.1) 取 Windows x64 单文件版 `Argus_0.9.1_x64.exe`。核对[来源和校验值](THIRD_PARTY.md#argus)后，放到 `dist\Argus\argus.exe`。不要把安装器改名当作单文件版。

### 网络面板

免安装版已编译好网络面板，运行时需要 Microsoft Edge WebView2。将 v2rayN 放在 `C:\Program Files\v2rayN\v2rayN.exe`，先在它自己的界面中完成配置。仓库不提供节点或订阅。

只有自己编译面板时才需要 Rust 的 `x86_64-pc-windows-gnu` 工具链、MinGW-w64 的 `gcc`、`dlltool` 和 `windres`。

```powershell
.\build.ps1 -WithNetwork -Test
```

脚本按 [Cargo.lock](src/Network/Cargo.lock) 编译，首次构建需要获取 Rust 依赖。依赖已缓存时可加 `-Offline`。生成的面板位于 `dist\Network\v2rayn-network-panel.exe`。若 MinGW 不支持当前路径中的字符，脚本会改用本地缓存。也可将 `WHALEPET_CARGO_TARGET` 指向自己的可写英文目录。

面板默认读取[内置示例](src/Network/config.example.json)。如需调整探测地址或客户端配置位置，复制一份到 `dist\Network\config.json` 后编辑。桌宠直接启动 v2rayN 和面板的管理员 TUN 操作仍限定为标准安装位置。不要在可被他人修改的目录运行管理员操作。诊断可能联网，切换和修复可能中断正在使用的连接。

### 消息和跟随

关闭已有桌宠。免安装版在 `WhalePet` 文件夹中打开 PowerShell，执行下面的两行命令。开关只影响这个终端及其子进程。

```powershell
$env:WHALEPET_CODEX = '1'
& '.\鲸鱼娘桌宠.exe'
```

从源码构建时，请先进入 `dist` 文件夹，再执行上面的命令。「消息」读取本机 Codex 的会话标题和未读状态。可另行在菜单勾选「工具栏跟随 Codex 角色」。数据库结构或跳转协议变化时，这些功能可能失效。关闭桌宠后，在未设置该变量的新终端启动，即可恢复默认。共用屏幕时请留意会话标题。

### 壁纸与聊天

运行 `dist\Wallpaper\每日壁纸.exe` 可调整「联网找图」「小红车灵感」和「按收藏推荐」。DeepSeek 服务在「搭话与隐私」里单独配置，可能产生 API 费用。详情见[数据流向与本地文件](docs/隐私与联网.md)。

## 源码和验证

- [Mac 版](macOS) 使用 Swift、AppKit、SwiftUI 和系统 SQLite，构建脚本生成包含两种架构的 `.app`。
- [Windows 版](src/Pet) 使用 C#、WPF 和 Win32。图集在 [assets](assets)，[画板](src/GoalBoard) 与桌宠一起编译。
- [每日壁纸](src/Wallpaper) 是独立的 Windows 工具，通过 `next` 或 `favorite` 接收动作。
- [网络面板](src/Network) 使用 Rust 和 WebView2，单独构建。Argus、v2rayN、微信输入法和 Codex 均未随库分发。
- [离线测试](tests/Smoke.cs) 使用临时数据，覆盖资源、画板、壁纸命令、听写键序列和消息查询。网络测试默认跳过会访问真实站点的计时用例。
- 已检出 Git 仓库且装有 Node.js 18 以上版本时，Windows、macOS 和 Linux 都可以运行 `node tests/check-release.mjs`，检查已纳入 Git 索引的文件、素材和关键入口。此检查不启动桌宠。

本仓库保留现有项目的源码和运行素材。未为整套项目另行指定开源许可证。外部项目和图源各有自己的条款，见[第三方说明](THIRD_PARTY.md)。
