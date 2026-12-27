import AppKit
import ImageIO

/// Sprite sheets have a transparent gutter. Crop once at their original resolution.
final class Sprites {
    static let shared = Sprites()
    private var frames: [String: [NSImage]] = [:]
    var still: NSImage { frame("speaker", 0) }
    func frame(_ name: String, _ index: Int) -> NSImage {
        if let cached = frames[name] { return cached[index % cached.count] }
        guard let url = Bundle.main.url(forResource: name, withExtension: "png"),
              let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let cg = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            return NSImage(size: NSSize(width: 1, height: 1))
        }
        let xs: [Int], ys: [Int]
        switch name {
        case "poses": xs = [0,314,627,942,1254]; ys = [0,314,617,938,1254]
        case "work": xs = [0,627,1254]; ys = [0,608,1254]
        case "fish": xs = [0,cg.width]; ys = [0,cg.height]
        default: xs = [0,192,384,576,768]; ys = [0,208]
        }
        var result = [NSImage]()
        for r in 1..<ys.count {
            for c in 1..<xs.count {
                let rect = CGRect(x: xs[c-1], y: ys[r-1], width: xs[c]-xs[c-1], height: ys[r]-ys[r-1])
                if let pixel = cg.cropping(to: rect) {
                    result.append(NSImage(cgImage: pixel, size: rect.size))
                }
            }
        }
        guard !result.isEmpty else { return NSImage(size: .zero) }
        frames[name] = result
        return result[index % result.count]
    }
}

@MainActor
final class MascotView: NSImageView {
    var tapped: () -> Void = {}
    var rightClick: () -> Void = {}
    var dropped: () -> Void = {}
    private var start = NSPoint.zero
    private var pointer = NSPoint.zero
    private var moved = false
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) {
        start = window?.frame.origin ?? .zero
        pointer = NSEvent.mouseLocation
        moved = false
    }
    override func mouseDragged(with event: NSEvent) {
        let mouse = NSEvent.mouseLocation
        let dx = mouse.x - pointer.x, dy = mouse.y - pointer.y
        if !moved && hypot(dx, dy) < 3 { return }
        moved = true
        window?.setFrameOrigin(NSPoint(x: start.x + dx, y: start.y + dy))
    }
    override func mouseUp(with event: NSEvent) { if moved { dropped() } else { tapped() } }
    override func rightMouseDown(with event: NSEvent) { rightClick() }
}

@MainActor
final class Pet: NSObject {
    let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 222, height: 192),
                        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    private let mascot = MascotView(frame: NSRect(x: 44, y: 41, width: 134, height: 148))
    private let bubble = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel],
                                 backing: .buffered, defer: false)
    private let line = NSTextField(wrappingLabelWithString: "")
    private var animation: Timer?
    private var idle: Timer?
    private var dismiss: Timer?
    private var clock: Timer?
    private var endTime: Date?
    private let job = NSButton()
    private let toolbar = NSView(frame: NSRect(x: 3, y: 1, width: 216, height: 39))
    var focused: Bool { endTime != nil }
    var choose: (String) -> Void = { _ in }
    var onMenu: () -> Void = {}
    var pinned: Bool {
        get { panel.level == .floating }
        set {
            panel.level = newValue ? .floating : .normal
            bubble.level = panel.level
            UserDefaults.standard.set(!newValue, forKey: "notPinned")
        }
    }

    override init() {
        super.init()
        for window in [panel, bubble] {
            window.isOpaque = false
            window.backgroundColor = .clear
            window.hasShadow = false
            window.hidesOnDeactivate = false
            window.isReleasedWhenClosed = false
            window.isExcludedFromWindowsMenu = true
            window.collectionBehavior = [.canJoinAllSpaces, .fullScreenNone, .ignoresCycle]
            window.level = UserDefaults.standard.bool(forKey: "notPinned") ? .normal : .floating
        }
        panel.title = "鲸鱼娘桌宠"
        bubble.ignoresMouseEvents = true
        let paper = NSView()
        paper.wantsLayer = true
        paper.layer?.backgroundColor = NSColor(calibratedRed: 0.97, green: 0.99, blue: 1, alpha: 0.98).cgColor
        paper.layer?.cornerRadius = 14
        paper.layer?.borderWidth = 1
        paper.layer?.borderColor = NSColor(calibratedRed: 0.68, green: 0.81, blue: 0.94, alpha: 1).cgColor
        line.font = .systemFont(ofSize: 13, weight: .medium)
        line.textColor = NSColor(calibratedRed: 0.10, green: 0.19, blue: 0.33, alpha: 1)
        line.alignment = .center
        paper.addSubview(line)
        bubble.contentView = paper

        mascot.image = Sprites.shared.still
        mascot.imageScaling = .scaleProportionallyUpOrDown
        mascot.toolTip = "轻点互动，按住拖动，右键打开菜单"
        mascot.setAccessibilityLabel("鲸鱼娘")
        mascot.tapped = { [weak self] in self?.choose("hello") }
        mascot.rightClick = { [weak self] in self?.onMenu() }
        mascot.dropped = { [weak self] in self?.place(save: true) }
        panel.contentView?.addSubview(mascot)
        toolbar.wantsLayer = true
        toolbar.layer?.cornerRadius = 18
        toolbar.layer?.backgroundColor = NSColor(calibratedRed: 0.055, green: 0.14, blue: 0.255, alpha: 0.97).cgColor
        toolbar.layer?.borderWidth = 1
        toolbar.layer?.borderColor = NSColor(calibratedRed: 0.35, green: 0.55, blue: 0.74, alpha: 0.85).cgColor
        panel.contentView?.addSubview(toolbar)
        button(NSButton(), "陪我", "bubble.left.fill", 6, 61, "talk", "陪我")
        button(job, "工作", "briefcase.fill", 70, 66, "board", "工作 · 目标画板")
        button(NSButton(), "", "mic.fill", 139, 34, "voice", "语音听写")
        button(NSButton(), "", "ellipsis", 176, 34, "more", "所有工具和设置")
    }

    private func button(_ b: NSButton, _ name: String, _ icon: String, _ x: CGFloat, _ width: CGFloat,
                        _ action: String, _ hint: String) {
        b.frame = NSRect(x: x, y: 5, width: width, height: 29)
        b.isBordered = false
        b.setButtonType(.momentaryChange)
        b.title = name
        b.font = .systemFont(ofSize: 12, weight: .semibold)
        b.image = NSImage(systemSymbolName: icon, accessibilityDescription: nil)
        b.imagePosition = name.isEmpty ? .imageOnly : .imageLeading
        b.imageScaling = .scaleProportionallyDown
        b.appearance = NSAppearance(named: .darkAqua)
        b.contentTintColor = NSColor(calibratedRed: 0.85, green: 0.97, blue: 1, alpha: 1)
        b.wantsLayer = true
        b.layer?.cornerRadius = 13
        b.layer?.backgroundColor = (action == "talk" ? NSColor.systemBlue : NSColor.white)
            .withAlphaComponent(action == "talk" ? 0.46 : 0.10).cgColor
        b.identifier = NSUserInterfaceItemIdentifier(action)
        b.target = self
        b.action = #selector(pressed(_:))
        b.toolTip = hint
        b.setAccessibilityLabel(hint)
        toolbar.addSubview(b)
    }
    @objc private func pressed(_ sender: NSButton) {
        guard let id = sender.identifier?.rawValue else { return }
        if id == "more" { onMenu() } else { choose(id) }
    }

    static func clamped(_ origin: NSPoint, size: NSSize, into area: NSRect) -> NSPoint {
        NSPoint(x: max(area.minX, min(origin.x, area.maxX - size.width)),
                y: max(area.minY, min(origin.y, area.maxY - size.height)))
    }
    func show(reset: Bool = false) {
        guard let area = NSScreen.main?.visibleFrame else { return }
        var origin = NSPoint(x: area.maxX - panel.frame.width - 35, y: area.minY + 32)
        if !reset, let saved = UserDefaults.standard.string(forKey: "origin") {
            let p = NSPointFromString(saved)
            if NSScreen.screens.contains(where: { $0.visibleFrame.contains(p) }) { origin = p }
        }
        panel.setFrameOrigin(origin)
        place(save: reset)
        panel.orderFrontRegardless()
        idle?.invalidate()
        idle = Timer.scheduledTimer(withTimeInterval: 4.5, repeats: true) { [weak self] _ in
            Task { @MainActor in
                guard let s = self, s.animation == nil, !s.focused, s.panel.isVisible else { return }
                s.play("speaker", [2, 0], interval: 0.14)
            }
        }
    }
    func place(save: Bool) {
        bubble.orderOut(nil)
        guard let area = (panel.screen ?? NSScreen.main)?.visibleFrame else { return }
        let p = Self.clamped(panel.frame.origin, size: panel.frame.size, into: area)
        panel.setFrameOrigin(p)
        if save { UserDefaults.standard.set(NSStringFromPoint(p), forKey: "origin") }
    }
    func hide() {
        bubble.orderOut(nil); panel.orderOut(nil)
        idle?.invalidate(); animation?.invalidate(); animation = nil
        mascot.image = focused ? Sprites.shared.frame("work", 0) : Sprites.shared.still
    }

    func say(_ text: String) {
        guard panel.isVisible, let area = panel.screen?.visibleFrame else { return }
        dismiss?.invalidate()
        line.stringValue = text
        let height = max(20, ceil(line.cell?.cellSize(forBounds: NSRect(x: 0, y: 0, width: 214, height: 260)).height ?? 38))
        let size = NSSize(width: 244, height: height + 21)
        let y = panel.frame.maxY + size.height + 4 < area.maxY ? panel.frame.maxY : panel.frame.minY - size.height - 4
        let origin = Self.clamped(NSPoint(x: panel.frame.midX - size.width / 2, y: y), size: size, into: area)
        bubble.setFrame(NSRect(origin: origin, size: size), display: true)
        line.frame = NSRect(x: 15, y: 10, width: 214, height: height + 1)
        bubble.orderFrontRegardless()
        dismiss = Timer.scheduledTimer(withTimeInterval: max(4.5, Double(text.count) * 0.20), repeats: false) { [weak self] _ in
            Task { @MainActor in self?.bubble.orderOut(nil) }
        }
    }
    func play(_ sheet: String, _ sequence: [Int], interval: Double = 0.17) {
        guard let first = sequence.first else { return }
        animation?.invalidate()
        mascot.image = Sprites.shared.frame(sheet, first)
        var step = 1
        animation = Timer.scheduledTimer(withTimeInterval: interval, repeats: true) { [weak self] timer in
            Task { @MainActor in
                guard let s = self, timer === s.animation else { timer.invalidate(); return }
                if step < sequence.count {
                    s.mascot.image = Sprites.shared.frame(sheet, sequence[step])
                    step += 1
                } else {
                    timer.invalidate(); s.animation = nil
                    s.mascot.image = s.focused ? Sprites.shared.frame("work", 0) : Sprites.shared.still
                }
            }
        }
    }
    func focus(minutes: Int) {
        clock?.invalidate()
        endTime = minutes > 0 ? Date().addingTimeInterval(Double(minutes) * 60) : nil
        if minutes > 0 {
            say("这一段时间交给你，我陪你安静做事。")
            play("work", [0,1,0,1])
            clock = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
                Task { @MainActor in self?.tick() }
            }
        } else {
            say("辛苦啦，抬头看看远处吧。")
            play("wave", [0,1,2,1,2])
        }
        tick()
    }
    private func tick() {
        guard let date = endTime else { job.title = "工作"; job.imagePosition = .imageLeading; return }
        let left = Int(ceil(date.timeIntervalSinceNow))
        if left <= 0 { focus(minutes: 0); return }
        job.imagePosition = .noImage
        job.title = String(format: "%02d:%02d", left / 60, left % 60)
    }
}
