import AppKit
import SwiftUI

@main
struct WhalePet {
    @MainActor static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        if CommandLine.arguments.dropFirst().elementsEqual(["--self-test"]) {
            do { try Checks.run(); print("PASS WhalePet macOS"); return }
            catch { print("FAIL: \(error)"); exit(1) }
        }
        let delegate = Desktop()
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}

@MainActor
final class Desktop: NSObject, NSApplicationDelegate, NSWindowDelegate, NSMenuDelegate {
    private let pet = Pet()
    private let menu = NSMenu()
    private var status: NSStatusItem?
    private var windows: [String: NSWindow] = [:]
    private var voice: Dictation?
    private lazy var board = Board(folder: Library.home)
    private var nextLine: [String:Int] = [:]

    func applicationDidFinishLaunching(_ notification: Notification) {
        menus()
        let icon = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        icon.button?.image = NSImage(systemSymbolName: "water.waves", accessibilityDescription: "鲸鱼娘桌宠")
        if icon.button?.image == nil { icon.button?.title = "鲸" }
        icon.button?.toolTip = "鲸鱼娘桌宠"
        icon.menu = menu
        status = icon
        pet.choose = { [weak self] command in self?.performTool(command) }
        pet.onMenu = { [weak self] in self?.pop(all: true) }
        pet.show()
        pet.play("wave", [0, 1, 2, 3, 2, 0])
        pet.say("今天想做什么？点「陪我」聊聊，按住我就能拖动。")
    }
    func applicationDidChangeScreenParameters(_ notification: Notification) { pet.place(save: false) }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        pet.show(reset: true); return true
    }
    func applicationWillTerminate(_ notification: Notification) { voice?.stop() }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    private func menus() {
        let main = NSMenu()
        let appMenu = NSMenu()
        appMenu.addItem(withTitle: "退出鲸鱼娘", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        func attach(_ sub: NSMenu) { let entry = NSMenuItem(); main.addItem(entry); entry.submenu = sub }
        attach(appMenu)
        let edit = NSMenu(title: "编辑")
        for (title, sel, key) in [("撤销","undo:","z"),("剪切","cut:","x"),("复制","copy:","c"),
                                  ("粘贴","paste:","v"),("全选","selectAll:","a")] {
            edit.addItem(withTitle: title, action: Selector(sel), keyEquivalent: key)
        }
        attach(edit)
        let window = NSMenu(title: "窗口")
        window.addItem(withTitle: "关闭", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        attach(window)
        NSApp.mainMenu = main
        fill(menu, all: true)
        menu.delegate = self
    }

    private func fill(_ target: NSMenu, all: Bool) {
        target.removeAllItems()
        func item(_ title: String, _ action: String, _ symbol: String) {
            let row = NSMenuItem(title: title, action: #selector(chosen(_:)), keyEquivalent: "")
            row.target = self
            row.representedObject = action
            row.image = NSImage(systemSymbolName: symbol, accessibilityDescription: nil)
            target.addItem(row)
        }
        if all {
            item(pet.panel.isVisible ? "隐藏鲸鱼娘" : "显示鲸鱼娘", "visibility", "eye")
            item("回到主屏幕", "home", "rectangle.center.inset.filled")
            item(pet.pinned ? "取消置顶" : "窗口置顶", "pin", "pin")
            target.addItem(.separator())
            let play = NSMenu(title: "陪我")
            fill(play, all: false)
            let row = NSMenuItem(title: "陪我", action: nil, keyEquivalent: "")
            row.submenu = play
            row.image = NSImage(systemSymbolName: "bubble.left", accessibilityDescription: nil)
            target.addItem(row)
            item("工作 · 目标画板", "board", "checklist")
            item(pet.focused ? "结束专注" : "专注 25 分钟", "focus", "timer")
            item("网络状态", "network", "network")
            item("任务 · 活动监视器", "tasks", "waveform.path.ecg")
            target.addItem(.separator())
            item("换壁纸…", "wallpaper", "photo")
            item("收藏当前壁纸", "favorite", "heart")
            item("从收藏换壁纸…", "pickFavorite", "photo.on.rectangle")
            item("打开收藏夹", "folder", "folder")
            target.addItem(.separator())
            item("麦克风 · 中文听写", "voice", "mic")
            item("消息 · Codex 会话", "messages", "bubble.left.and.bubble.right")
            target.addItem(.separator())
            item("使用说明与隐私", "help", "questionmark.circle")
            item("退出鲸鱼娘", "quit", "power")
        } else {
            item("和我说句话", "hello", "hand.wave")
            item("讲个冷笑话", "joke", "face.smiling")
            item("给我打打气", "cheer", "sparkles")
            item("听个小故事", "story", "book")
            item("变成小鲸鱼", "fish", "water.waves")
            item("跳一跳", "jump", "arrow.up")
            item("换个表情", "pose", "theatermasks")
        }
    }
    func menuNeedsUpdate(_ menu: NSMenu) { fill(menu, all: true) }
    private func pop(all: Bool) {
        guard let view = pet.panel.contentView else { return }
        let list = NSMenu()
        fill(list, all: all)
        list.popUp(positioning: nil, at: NSPoint(x: all ? 194 : 28, y: 41), in: view)
    }
    @objc private func chosen(_ sender: NSMenuItem) {
        if let command = sender.representedObject as? String { performTool(command) }
    }

    private func reply(_ choices: [String]) {
        guard let key = choices.first else { return }
        let index = nextLine[key, default: 0]
        pet.say(choices[index])
        nextLine[key] = (index + 1) % choices.count
    }

    func performTool(_ action: String) {
        if ["hello","joke","cheer","story","fish","jump","pose","focus"].contains(action), !pet.panel.isVisible { pet.show() }
        let screen = pet.panel.screen ?? NSScreen.main
        do {
            switch action {
            case "visibility": if pet.panel.isVisible { pet.hide() } else { pet.show() }
            case "home": pet.show(reset: true)
            case "pin": pet.pinned.toggle()
            case "talk": pop(all: false)
            case "hello":
                pet.play("wave", [0,1,2,3,2,1])
                reply(["我刚才数了数浪花，数到你点我就忘啦。","这里能看到你，今天就坐这儿。","你忙你的，我在这儿看着小鱼。","想听冷笑话吗？我刚从海里捞了一个。"])
            case "joke":
                pet.play("speaker", [1,0,1,0,3,1,3])
                reply(["我给海马寄了封信。退回来了，邮差说，收件人搬到国际象棋里去了。","小虾上课总往后坐。老师问为什么。它说，我一使劲就到这儿了。","贝壳去办银行卡。柜员说要本人签字。它啪地合上了，留了个章。"])
            case "cheer":
                pet.play("work", [2,2,2,2], interval: 0.38)
                reply(["不用一次游过整片海。先划一下水，我陪着你。","今天做完的那一点，也算数。","先做五分钟吧，停下来也没关系。"])
            case "story":
                pet.play("speaker", [0,1,3,1,0,1,3,0])
                reply(["鲸鱼捡到一颗迷路的星星。它游到很远的海面，轻轻一喷。那晚，天空多了一条小小的银河。",
                       "小螃蟹开了一家钟表店。所有钟都横着走。客人却说，自从走进来，赶时间的心情就慢了。"])
            case "fish": pet.play("fish", [0], interval: 5); pet.say("噗通！认得出我吗？")
            case "jump": pet.play("jump", [0,1,2,3,0,1,2,3], interval: 0.12)
            case "pose": pet.play("poses", [Int.random(in: 0..<16)], interval: 3)
            case "focus": pet.focus(minutes: pet.focused ? 0 : 25)
            case "board":
                show("board", "目标画板", 460, 520) { BoardView(model: self.board) }
            case "network":
                show("network", "网络状态", 404, 218, resize: false) { NetworkView() }
            case "voice":
                show("voice", "麦克风 · 中文听写", 440, 320) {
                    let session = Dictation()
                    self.voice = session
                    return DictationView(voice: session)
                }
            case "messages": show("messages", "消息 · Codex", 440, 500) { InboxView() }
            case "tasks":
                guard let app = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.ActivityMonitor"),
                      NSWorkspace.shared.open(app) else { throw ToolError("请在「应用程序 → 实用工具」里打开活动监视器。") }
            case "wallpaper","pickFavorite":
                guard let screen else { throw ToolError("请先连接显示器。") }
                if try Library.choose(for: screen, fromFavorites: action == "pickFavorite") { pet.say("新壁纸换好了。") }
            case "favorite":
                guard let screen else { throw ToolError("请先连接显示器。") }
                let added = try Library.collect(on: screen)
                if !pet.panel.isVisible { pet.show() }
                pet.say(added ? "已收藏当前壁纸的原图。" : "收藏夹已经有这张图啦。")
            case "folder":
                try FileManager.default.createDirectory(at: Library.favorites, withIntermediateDirectories: true)
                if !NSWorkspace.shared.open(Library.favorites) { throw ToolError("无法打开收藏夹。") }
            case "help":
                if let url = Bundle.main.url(forResource: "使用说明", withExtension: "txt") { NSWorkspace.shared.open(url) }
            case "quit": NSApp.terminate(nil)
            default: break
            }
        } catch {
            if !pet.panel.isVisible { pet.show() }
            pet.say((error as? ToolError)?.errorDescription ?? "操作未完成。请检查图片格式、应用和访问权限。")
        }
    }

    private func show<Content: View>(_ id: String, _ title: String, _ w: CGFloat, _ h: CGFloat,
                                     resize: Bool = true, content: () -> Content) {
        NSApp.activate(ignoringOtherApps: true)
        if let window = windows[id] {
            if window.isMiniaturized { window.deminiaturize(nil) }
            window.makeKeyAndOrderFront(nil)
            return
        }
        var style: NSWindow.StyleMask = [.titled, .closable, .miniaturizable]
        if resize { style.insert(.resizable) }
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: w, height: h),
                              styleMask: style, backing: .buffered, defer: false)
        window.title = title
        window.isReleasedWhenClosed = false
        window.isRestorable = false
        window.identifier = NSUserInterfaceItemIdentifier(id)
        window.delegate = self
        let host = NSHostingView(rootView: content())
        window.contentView = host
        window.setContentSize(NSSize(width: w, height: h))
        window.contentMinSize = NSSize(width: min(w, 386), height: min(h, 377))
        window.center()
        windows[id] = window
        window.makeKeyAndOrderFront(nil)
    }
    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow, let id = window.identifier?.rawValue else { return }
        if id == "voice" { voice?.stop(); voice = nil }
        windows[id] = nil
        window.contentView = nil
    }
}
