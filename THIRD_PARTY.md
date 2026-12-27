# 第三方项目和素材来源

## macOS 原生组件

[Mac 版](macOS/Sources) 使用系统提供的 AppKit、SwiftUI、AVFoundation、Speech、Network、ImageIO、CryptoKit 和 SQLite。角色图集沿用原桌宠项目，Mac 本地台词单独编写。「任务」打开 Apple 活动监视器。网络窗口只读取连接类型和代理开关，提供已安装的 v2rayN 打开入口。没有打包 Argus、v2rayN、Codex 或第三方语音服务。下文描述的 Windows 配套程序仅适用于 Windows。

## Argus

Windows 工具栏「任务」使用 **[Ray-lea/Argus](https://github.com/Ray-lea/Argus)**。进程列表、资源监控和进程管理由 Argus 提供，鲸鱼娘只在 [集成.cs](src/Pet/集成.cs) 里启动 `Argus\argus.exe`。本库没有复制 Argus 源码，也没有附带其可执行文件。

- 对照版本为 [Argus v0.9.1](https://github.com/Ray-lea/Argus/releases/tag/v0.9.1)。上游 README 声明 `AGPL-3.0-or-later`，可查阅 [Argus 许可证](https://github.com/Ray-lea/Argus/blob/v0.9.1/LICENSE)。
- 对照的是 [Windows x64 单文件版](https://github.com/Ray-lea/Argus/releases/download/v0.9.1/Argus_0.9.1_x64.exe)。文件的 SHA-256 与 [GitHub 发布记录](https://api.github.com/repos/Ray-lea/Argus/releases/tags/v0.9.1) 一致，值为 `5a31d747612d70aaa94b4ea3822defb1ca948f0c1aa236446dc56589cd53d541`。该值仅适用于这个版本的单文件版。
- 放入目标目录后，可用 `Get-FileHash .\dist\Argus\argus.exe -Algorithm SHA256` 复核。

## 网络面板与 v2rayN

Windows 版提供 [Rust 网络面板](src/Network) 及 [v2rayN 启动入口](src/Pet/Platform/V2rayNLauncher.cs)。代理客户端由 [2dust/v2rayN](https://github.com/2dust/v2rayN) 提供，采用 [GPL-3.0](https://github.com/2dust/v2rayN/blob/master/LICENSE)。面板读取本机客户端的配置与进程状态，按用户操作调用客户端和 Windows 网络接口。仓库不分发 v2rayN 或代理内核。

下表按 [Cargo.toml](src/Network/Cargo.toml) 和 [Cargo.lock](src/Network/Cargo.lock) 中的依赖整理，许可标识取自锁定版本的包元数据。完整的传递依赖可运行 `cargo tree --locked --target x86_64-pc-windows-gnu --manifest-path src/Network/Cargo.toml` 查看。

| 依赖与版本 | 用途 | 许可 |
| --- | --- | --- |
| [tao](https://github.com/tauri-apps/tao) 0.34.8 | 窗口和事件循环 | Apache-2.0 |
| [wry](https://github.com/tauri-apps/wry) 0.53.5 | WebView 和本地页面通信 | Apache-2.0 OR MIT |
| [windows 0.61.3、windows-sys 0.59.0、windows_x86_64_gnu 0.52.6](https://github.com/microsoft/windows-rs) | Windows API 与 GNU 导入库 | MIT OR Apache-2.0 |
| [webview2-com-sys](https://github.com/wravery/webview2-rs) 0.38.2 | WebView2 COM 绑定及 SDK 加载器来源 | Rust 绑定为 MIT，SDK 另见下文 |
| [winreg](https://github.com/gentoo90/winreg-rs) 0.55.0、[winresource](https://github.com/BenjaminRi/winresource) 0.1.34 | 注册表与构建资源 | MIT |
| [serde](https://github.com/serde-rs/serde) 1.0.230、[serde_json](https://github.com/serde-rs/json) 1.0.157 | 结构与 JSON 的转换 | MIT OR Apache-2.0 |
| [chrono](https://github.com/chronotope/chrono) 0.4.46、[uuid](https://github.com/uuid-rs/uuid) 1.29.3 | 时间与请求标识 | MIT OR Apache-2.0 |
| [regex](https://github.com/rust-lang/regex) 1.13.2、[url](https://github.com/servo/rust-url) 2.5.9、[sha2](https://github.com/RustCrypto/hashes) 0.10.9 | 配置校验与文件摘要 | MIT OR Apache-2.0 |

网络面板构建时从 Cargo 依赖获取并校验 `WebView2Loader.dll`，再嵌入本机构建产物。Microsoft WebView2 SDK 和运行时适用[微软提供的条款](https://developer.microsoft.com/microsoft-edge/webview2/)。Git 源码中没有提交 DLL、导入库或 Rust 依赖源码目录。Windows 免安装包内的网络面板嵌入了 [Microsoft.Web.WebView2 1.0.3650.58](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3650.58) 的 x64 加载器，未打包 WebView2 运行时。解压后可在 `WhalePet\Licenses` 查看 SDK 及 Rust 依赖的许可和声明。

## 组件、客户端与内容

| 部分 | 来源和边界 |
| --- | --- |
| 工作、目标画板 | [GoalBoard 桌面代码](src/GoalBoard) 来自同一套本地工具中的学习目标画板。发布版使用[内置画板窗口](src/Pet/UI/GoalBoardHost.cs)，仅带通用功能，不包含项目和进度 |
| 每日壁纸与收藏 | [每日壁纸工具](src/Wallpaper) 来自配套项目。图源为 [Wallhaven](https://wallhaven.cc/help/api)、[Bing](https://www.bing.com/)。[Steam 创意工坊](https://steamcommunity.com/workshop/browse/?appid=431960) 只提供主题灵感，不安装或执行作品。壁纸仍归各自权利人 |
| 麦克风 | [微信输入法](https://z.weixin.qq.com/) 负责听写。[桌宠](src/Pet/Platform/WeTypeVoice.cs) 只发送快捷键，可选收起状态栏 |
| 消息和跟随 | [Codex](https://developers.openai.com/codex/) 客户端提供本地状态与协议处理。桌宠通过系统 SQLite 库只读查询，使用 `codex://threads/` 跳转。依赖客户端内部数据结构 |
| 在线聊天和故事 | 按需请求 [DeepSeek API](https://api-docs.deepseek.com/zh-cn/)。没有附带模型权重、账户或 API 密钥 |
| 角色及动作图 | [图标与动作图集](assets) 来自原桌宠项目。图标和部分动作素材由 OpenAI 图像工具生成，发布时保留像素数据，移除文件中的生成事件标识。没有附带用户桌面截图 |

这里列出的是项目实际用到的组件。第三方没有为本项目背书。仓库未统一变更第三方许可，也未代替原作者为代码、美术或内容授予新的许可。
