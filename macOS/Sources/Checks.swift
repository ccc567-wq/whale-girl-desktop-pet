import AppKit
import SwiftUI
import SQLite3

@MainActor
enum Checks {
    static func require(_ ok: Bool, _ message: String) throws {
        if !ok { throw ToolError(message) }
    }

    static func run() throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent("WhalePet-" + UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }

        let model = Board(folder: root)
        model.add("   ")
        try require(model.items.isEmpty, "Blank entry")
        model.add("试验项目")
        guard let top = model.items.first else { throw ToolError("Create project") }
        model.add("第一步", parent: top.id)
        model.add("第二步", parent: top.id)
        guard let leaf = model.items.first?.children.first else { throw ToolError("Create child") }
        model.update(leaf.id) { $0.mark(true) }
        let loaded = Board(folder: root)
        try require(Goal.total(loaded.items) == (1, 2), "Persistence or parent progress")
        model.update(top.id) { $0.mark(true) }
        try require(Goal.total(model.items) == (2, 2), "Bulk progress")
        model.remove(top.id)
        try require(model.items.isEmpty, "Delete project")
        model.undo()
        try require(model.items.count == 1, "Undo")
        loaded.add("过期写入")
        try require(loaded.locked, "Concurrent edit protection")
        let boardURL = root.appendingPathComponent("board.json")
        let broken = Data("invalid".utf8)
        try broken.write(to: boardURL)
        let corrupt = Board(folder: root)
        corrupt.add("被拒绝的写入")
        try require(corrupt.locked && corrupt.items.isEmpty, "Broken board write")
        try require(try Data(contentsOf: boardURL) == broken, "Broken board overwrite")
        print("PASS local goals, undo, disk recovery, concurrent writes")

        try inbox(root.appendingPathComponent("fixtures.sqlite"))
        guard let photo = Bundle.main.url(forResource: "speaker", withExtension: "png") else {
            throw ToolError("Missing sprite")
        }
        try require(try Library.save(photo, to: root), "Favorite")
        try require(try !Library.save(photo, to: root), "Duplicate")
        let bad = root.appendingPathComponent("bad.png")
        try broken.write(to: bad)
        try require((try? Library.image(bad)) == nil, "Non-image accepted")
        print("PASS image validation and duplicate prevention")

        for (name, count) in [("speaker",4),("wave",4),("jump",4),("work",4),("poses",16),("fish",1)] {
            for i in 0..<count {
                let frame = Sprites.shared.frame(name, i)
                try require(frame.size.width > 100 && frame.size.height > 100 && frame.isValid, "Sprite " + name)
            }
        }
        let p = Pet.clamped(NSPoint(x: -9999, y: 9999), size: NSSize(width: 222, height: 192),
                            into: NSRect(x: -1200, y: 0, width: 1200, height: 790))
        try require(p == NSPoint(x: -1200, y: 598), "Multiple displays")
        let pet = Pet()
        guard let content = pet.panel.contentView else { throw ToolError("Pet content") }
        try require(content.subviews.flatMap { $0.subviews }.compactMap { $0 as? NSButton }.count == 4, "Toolbar")
        let host = NSHostingView(rootView: BoardView(model: model))
        host.frame = NSRect(x: 0, y: 0, width: 460, height: 520)
        host.layoutSubtreeIfNeeded()
        try require(host.fittingSize.width > 0, "Board view")
        try require(Bundle.main.object(forInfoDictionaryKey: "NSMicrophoneUsageDescription") != nil &&
                    Bundle.main.object(forInfoDictionaryKey: "NSSpeechRecognitionUsageDescription") != nil, "Permissions")
        let mic = Dictation()
        try require(!mic.active && !mic.requesting, "Microphone is not opt-in")
        print("PASS artwork, tool buttons, placement, SwiftUI, inactive microphone")
    }

    private static func inbox(_ file: URL) throws {
        var db: OpaquePointer?
        guard sqlite3_open(file.path, &db) == SQLITE_OK else { throw ToolError("Fixture database") }
        let first = UUID(), other = UUID(), excluded = UUID()
        let sql = """
        CREATE TABLE threads(id TEXT,name TEXT,title TEXT,recency_at_ms INT,recency_at INT,updated_at_ms INT,
        updated_at INT,archived INT DEFAULT 0,thread_source TEXT,attached_thread_parent_id TEXT,agent_path TEXT,
        cwd TEXT DEFAULT 'sample',creator_user_id TEXT DEFAULT 'a',creator_account_id TEXT DEFAULT 'a');
        CREATE TABLE thread_read_receipts(thread_id TEXT,first_unread_turn TEXT);
        INSERT INTO threads(id,title,updated_at) VALUES('\(first.uuidString)','fixture',9),('malformed','skip',5);
        INSERT INTO threads(id,title,updated_at,creator_account_id) VALUES('\(other.uuidString)','unrelated',7,'b');
        INSERT INTO threads(id,title,updated_at,cwd) VALUES('\(excluded.uuidString)','skip',12,'private');
        INSERT INTO thread_read_receipts VALUES('\(first.uuidString)','unread');
        """
        let rc = sqlite3_exec(db, sql, nil, nil, nil)
        sqlite3_close(db)
        try require(rc == SQLITE_OK, "Fixture creation")
        let rows = try Messages.read(file)
        guard rows.count == 1, let row = rows.first else { throw ToolError("Filtering") }
        try require(row.id == first && row.unread && row.link.absoluteString == "codex://threads/" + first.uuidString.lowercased(), "Message link")
        let missing = file.appendingPathExtension("missing")
        try require((try? Messages.read(missing)) == nil && !FileManager.default.fileExists(atPath: missing.path), "Read-only database")
        print("PASS read-only fixtures, filters, unread, deep links")
    }
}
