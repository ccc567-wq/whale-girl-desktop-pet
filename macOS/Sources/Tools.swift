import AppKit
import SwiftUI
import UniformTypeIdentifiers
import ImageIO
import CryptoKit
import Network
import CFNetwork
import SQLite3

struct ToolError: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

enum Library {
    static var home: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/WhalePet", isDirectory: true)
    }
    static var favorites: URL { home.appendingPathComponent("Favorites", isDirectory: true) }

    /// Reject unsupported or misleading formats before handing them to the desktop service.
    static func image(_ url: URL) throws -> (Data, String) {
        let info = try url.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey])
        guard url.isFileURL, info.isRegularFile == true, let bytes = info.fileSize,
              bytes > 0, bytes <= 48 * 1024 * 1024 else { throw ToolError("请选一张不超过 48 MB 的本地图片。") }
        let data = try Data(contentsOf: url)
        guard data.count == bytes, let ref = CGImageSourceCreateWithData(data as CFData, nil),
              CGImageSourceGetCount(ref) == 1, let type = CGImageSourceGetType(ref),
              let ext = [UTType.png.identifier:"png", UTType.jpeg.identifier:"jpg", UTType.heic.identifier:"heic"][type as String],
              let props = CGImageSourceCopyPropertiesAtIndex(ref, 0, nil) as? [CFString: Any],
              let w = props[kCGImagePropertyPixelWidth] as? Int, let h = props[kCGImagePropertyPixelHeight] as? Int,
              w > 0, h > 0, w <= 16384, h <= 16384, w*h <= 64_000_000,
              CGImageSourceCreateThumbnailAtIndex(ref, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceThumbnailMaxPixelSize: 160
              ] as CFDictionary) != nil else {
            throw ToolError("请选择可读取的单张 PNG、JPEG 或 HEIC 静态图片。")
        }
        return (data, ext)
    }

    static func save(_ imageURL: URL, to folder: URL) throws -> Bool {
        let (data, ext) = try image(imageURL)
        let key = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        let file = folder.appendingPathComponent(key).appendingPathExtension(ext)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        if FileManager.default.fileExists(atPath: file.path) { return false }
        try data.write(to: file, options: .withoutOverwriting)
        return true
    }

    @MainActor static func choose(for screen: NSScreen, fromFavorites: Bool = false) throws -> Bool {
        let picker = NSOpenPanel()
        picker.allowedContentTypes = [.png, .jpeg, .heic]
        picker.allowsMultipleSelection = false
        picker.canChooseDirectories = false
        picker.prompt = "设为壁纸"
        picker.message = "更换 \(screen.localizedName) 上当前桌面的壁纸"
        if fromFavorites {
            try FileManager.default.createDirectory(at: favorites, withIntermediateDirectories: true)
            picker.directoryURL = favorites
        }
        NSApp.activate(ignoringOtherApps: true)
        guard picker.runModal() == .OK, let url = picker.url else { return false }
        _ = try image(url)
        try NSWorkspace.shared.setDesktopImageURL(url, for: screen, options: [:])
        return true
    }

    @MainActor static func collect(on screen: NSScreen) throws -> Bool {
        guard let original = NSWorkspace.shared.desktopImageURL(for: screen), original.isFileURL else {
            throw ToolError("系统没有提供当前壁纸的原图。请先选用一张静态图片。")
        }
        return try save(original, to: favorites)
    }
}

final class Connectivity: ObservableObject {
    private let monitor = NWPathMonitor()
    @Published var state = "正在读取网络状态…"
    @Published var detail = ""
    init() {
        monitor.pathUpdateHandler = { [weak self] path in
            DispatchQueue.main.async {
                let type = path.usesInterfaceType(.wifi) ? "Wi-Fi" :
                    path.usesInterfaceType(.wiredEthernet) ? "以太网" :
                    path.usesInterfaceType(.cellular) ? "蜂窝网络" : "其他接口"
                self?.state = path.status == .satisfied ? "已连接 · " + type : "暂无可用连接"
                self?.refresh()
            }
        }
        monitor.start(queue: DispatchQueue(label: "whalepet.path"))
    }
    func refresh() {
        guard let settings = CFNetworkCopySystemProxySettings()?.takeRetainedValue() as? [String:Any] else {
            detail = "无法读取系统代理状态"; return
        }
        let fields = [("HTTPEnable", "HTTP"), ("HTTPSEnable", "HTTPS"), ("SOCKSEnable", "SOCKS"),
                      ("ProxyAutoConfigEnable", "PAC"), ("ProxyAutoDiscoveryEnable", "自动发现")]
        let modes = fields.compactMap { (key, name) -> String? in
            (settings[key] as? NSNumber)?.boolValue == true ? name : nil
        }
        detail = modes.isEmpty ? "系统代理未启用" : "系统代理 · " + modes.joined(separator: " / ")
    }
    deinit { monitor.cancel() }
}

struct NetworkView: View {
    @StateObject private var status = Connectivity()
    @State private var notice = ""
    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            Label(status.state, systemImage: "network").font(.title2.bold())
            Text(status.detail)
            Text("这里只显示系统连接和代理开关。不会探测外部站点或更改网络设置。")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            HStack {
                Button("刷新") { status.refresh() }
                Button("系统网络设置") {
                    if !NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.Network-Settings.extension")!) {
                        notice = "请在系统设置中打开「网络」。"
                    }
                }
                Button("打开 v2rayN") {
                    let apps = [URL(fileURLWithPath: "/Applications/v2rayN.app"),
                                FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications/v2rayN.app")]
                    guard let url = apps.first(where: { FileManager.default.fileExists(atPath: $0.path) }) else {
                        notice = "请先将 v2rayN.app 放入「应用程序」文件夹。"; return
                    }
                    if !NSWorkspace.shared.open(url) { notice = "无法打开 v2rayN。" } else { notice = "" }
                }
            }
            Text(notice).font(.caption).foregroundStyle(.secondary)
        }.padding(24).frame(width: 404)
    }
}

struct Conversation: Identifiable {
    let id: UUID
    let title: String
    let unread: Bool
    var link: URL { URL(string: "codex://threads/" + id.uuidString.lowercased())! }
}

enum Messages {
    static var database: URL {
        let env = ProcessInfo.processInfo.environment["CODEX_HOME"]
        let base = env.flatMap { $0.hasPrefix("/") ? URL(fileURLWithPath: $0) : nil }
        return (base ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".codex"))
            .appendingPathComponent("state_5.sqlite")
    }

    // A single read-only snapshot. Missing account or schema columns never broaden the query.
    static func read(_ file: URL) throws -> [Conversation] {
        var handle: OpaquePointer?
        let result = sqlite3_open_v2(file.path, &handle, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, nil)
        defer { if let handle { sqlite3_close(handle) } }
        guard result == SQLITE_OK, let db = handle, sqlite3_db_readonly(db, "main") == 1 else {
            throw ToolError("找不到可读取的 Codex 本机会话。请先在 Mac 上登录 Codex。")
        }
        sqlite3_busy_timeout(db, 300)
        let sql = """
        WITH recent AS (
          SELECT t.id, t.creator_user_id AS owner, t.creator_account_id AS account,
                 substr(coalesce(nullif(trim(t.name),''),nullif(trim(t.title),''),'未命名对话'),1,90) AS label,
                 coalesce(nullif(t.recency_at_ms,0),nullif(t.recency_at,0)*1000,t.updated_at_ms,t.updated_at*1000) AS stamp
          FROM threads t
          WHERE t.archived=0 AND t.thread_source IS NOT 'guardian_review'
            AND t.attached_thread_parent_id IS NULL AND t.agent_path IS NULL
            AND t.cwd NOT LIKE '%private%' AND t.cwd NOT LIKE '%私人%'
            AND nullif(t.creator_user_id,'') IS NOT NULL AND nullif(t.creator_account_id,'') IS NOT NULL
        ), me AS (SELECT owner,account FROM recent ORDER BY stamp DESC,id DESC LIMIT 1)
        SELECT t.id,t.label,r.first_unread_turn IS NOT NULL
        FROM recent t JOIN me ON t.owner=me.owner AND t.account=me.account
          LEFT JOIN thread_read_receipts r ON t.id=r.thread_id
        ORDER BY t.stamp DESC,t.id DESC LIMIT 20
        """
        var statement: OpaquePointer?
        guard sqlite3_prepare_v2(db, sql, -1, &statement, nil) == SQLITE_OK, let query = statement else {
            throw ToolError("当前 Codex 数据格式不可用，未读取任何标题。")
        }
        defer { sqlite3_finalize(query) }
        var list = [Conversation]()
        while true {
            let rc = sqlite3_step(query)
            if rc == SQLITE_DONE { return list }
            guard rc == SQLITE_ROW else { throw ToolError("本地数据库正忙，请稍后重试。") }
            guard let raw = sqlite3_column_text(query, 0), let id = UUID(uuidString: String(cString: raw)),
                  let name = sqlite3_column_text(query, 1) else { continue }
            let title = String(cString: name).components(separatedBy: .controlCharacters).joined(separator: " ")
            list.append(Conversation(id: id, title: title, unread: sqlite3_column_int(query, 2) != 0))
        }
    }
}

struct InboxView: View {
    @State private var rows: [Conversation] = []
    @State private var note = ""
    @State private var pending = false
    @State private var unreadOnly = false
    @State private var loaded = false
    var body: some View {
        VStack(alignment: .leading, spacing: 13) {
            Label("最近会话", systemImage: "bubble.left.and.bubble.right").font(.title2.bold())
            Text("点击读取后，显示本机最近活跃账号的最多 20 条 Codex 会话标题与未读标记。共享屏幕时请留意隐私。关闭窗口即清空。")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            HStack {
                Button(loaded ? "刷新" : "读取本机会话") {
                    pending = true; rows = []; note = ""
                    DispatchQueue.global(qos: .userInitiated).async {
                        let result = Result { try Messages.read(Messages.database) }
                        DispatchQueue.main.async {
                            pending = false
                            do { rows = try result.get(); loaded = true; if rows.isEmpty { note = "没有符合条件的会话。" } }
                            catch { note = error.localizedDescription }
                        }
                    }
                }.disabled(pending).buttonStyle(.borderedProminent)
                Toggle("只看未读", isOn: $unreadOnly).disabled(!loaded)
                if pending { ProgressView().controlSize(.small) }
            }
            if !note.isEmpty { Text(note).font(.callout).foregroundStyle(.secondary) }
            List(rows.filter { !unreadOnly || $0.unread }) { row in
                Button {
                    guard let handler = NSWorkspace.shared.urlForApplication(toOpen: row.link),
                          Bundle(url: handler)?.bundleIdentifier?.lowercased() == "com.openai.codex" else {
                        note = "没有找到可处理此链接的 Codex 应用。"; return
                    }
                    NSWorkspace.shared.open([row.link], withApplicationAt: handler, configuration: .init()) { _, error in
                        if error != nil { DispatchQueue.main.async { note = "Codex 无法打开这条会话。" } }
                    }
                } label: {
                    HStack {
                        Circle().fill(row.unread ? Color.accentColor : .clear).frame(width: 7)
                        Text(row.title).lineLimit(2).multilineTextAlignment(.leading)
                        Spacer()
                        Image(systemName: "arrow.up.forward")
                    }.padding(.vertical, 5).contentShape(Rectangle())
                }.buttonStyle(.plain)
            }.listStyle(.inset)
        }.padding(22).frame(minWidth: 375, minHeight: 360)
    }
}
