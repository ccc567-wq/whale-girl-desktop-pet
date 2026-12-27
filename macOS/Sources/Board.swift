import AppKit
import SwiftUI

struct Goal: Identifiable, Codable, Equatable {
    let id: UUID
    var title: String
    var done = false
    var children: [Goal] = []

    init(_ title: String) {
        self.id = UUID()
        self.title = title
    }

    var progress: (finished: Int, total: Int) {
        if children.isEmpty { return (done ? 1 : 0, 1) }
        return Goal.total(children)
    }

    static func total(_ items: [Goal]) -> (finished: Int, total: Int) {
        items.reduce((0, 0)) { sum, item in
            let p = item.progress
            return (sum.0 + p.finished, sum.1 + p.total)
        }
    }

    mutating func mark(_ value: Bool) {
        done = value
        for i in children.indices { children[i].mark(value) }
    }

    static func edit(_ items: inout [Goal], id: UUID, change: (inout Goal) -> Void) -> Bool {
        for i in items.indices {
            if items[i].id == id { change(&items[i]); return true }
            if edit(&items[i].children, id: id, change: change) { return true }
        }
        return false
    }

    static func remove(_ items: inout [Goal], id: UUID) {
        if let i = items.firstIndex(where: { $0.id == id }) { items.remove(at: i); return }
        for i in items.indices { remove(&items[i].children, id: id) }
    }
}

final class Board: ObservableObject {
    @Published private(set) var items = [Goal]()
    @Published private(set) var previous: [Goal]?
    @Published var error = ""
    private(set) var locked = false
    private let file: URL
    private var lastRead: Data?

    init(folder: URL) {
        file = folder.appendingPathComponent("board.json")
        guard FileManager.default.fileExists(atPath: file.path) else { return }
        do {
            let raw = try Data(contentsOf: file)
            let decoded = try JSONDecoder().decode([Goal].self, from: raw)
            var known = Set<UUID>()
            func valid(_ list: [Goal], depth: Int) -> Bool {
                list.isEmpty || (depth <= 6 && list.allSatisfy {
                    known.insert($0.id).inserted && !$0.title.isEmpty && valid($0.children, depth: depth + 1)
                })
            }
            guard valid(decoded, depth: 0) else { throw CocoaError(.fileReadCorruptFile) }
            items = decoded
            lastRead = raw
        } catch {
            locked = true
            self.error = "无法读取已有画板。为保留原件，已停止写入。"
        }
    }

    func save(_ updated: [Goal]) {
        guard !locked, items != updated else { return }
        do {
            let fm = FileManager.default
            try fm.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            let onDisk = fm.fileExists(atPath: file.path) ? try Data(contentsOf: file) : nil
            guard lastRead == onDisk else {
                error = "画板文件已被其他程序修改，请重新打开桌宠。"
                locked = true
                return
            }
            let raw = try JSONEncoder().encode(updated)
            try raw.write(to: file, options: .atomic)
            lastRead = raw
            previous = items
            items = updated
            error = ""
        } catch { self.error = "保存失败，原内容已保留。请检查磁盘空间和写入权限。" }
    }

    func add(_ title: String, parent: UUID? = nil) {
        let name = String(title.trimmingCharacters(in: .whitespacesAndNewlines).prefix(120))
        guard !name.isEmpty else { return }
        var list = items
        let goal = Goal(name)
        if let id = parent {
            guard Goal.edit(&list, id: id, change: { $0.done = false; $0.children.append(goal) }) else { return }
        } else { list.append(goal) }
        save(list)
    }

    func update(_ id: UUID, change: (inout Goal) -> Void) {
        var list = items
        if Goal.edit(&list, id: id, change: change) { save(list) }
    }

    func remove(_ id: UUID) {
        var list = items
        Goal.remove(&list, id: id)
        save(list)
    }

    func undo() {
        guard let old = previous else { return }
        save(old)
        if items == old { previous = nil }
    }
}

struct BoardView: View {
    @ObservedObject var model: Board
    @State private var input = ""
    @State private var collapsed = Set<UUID>()
    @State private var editing: Goal?
    @State private var addingChild = false
    @State private var draft = ""
    @State private var deleting: Goal?
    @FocusState private var entryFocus: Bool
    private var progress: (finished: Int, total: Int) { Goal.total(model.items) }
    private let blue = Color(red: 0.18, green: 0.45, blue: 0.84)
    private struct Row: Identifiable { let goal: Goal; let depth: Int; var id: UUID { goal.id } }
    private var visible: [Row] {
        func flatten(_ items: [Goal], _ depth: Int) -> [Row] {
            var rows = [Row]()
            for goal in items {
                rows.append(Row(goal: goal, depth: depth))
                if !collapsed.contains(goal.id) { rows += flatten(goal.children, depth + 1) }
            }
            return rows
        }
        return flatten(model.items, 0)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            HStack {
                Label("目标画板", systemImage: "checklist").font(.title2.weight(.semibold))
                Spacer()
                Text("\(progress.finished) / \(progress.total) 完成").monospacedDigit().foregroundStyle(.secondary)
            }
            ProgressView(value: Double(progress.finished), total: Double(max(1, progress.total))).tint(blue)
            if !model.error.isEmpty { Text(model.error).foregroundStyle(.orange).fixedSize(horizontal: false, vertical: true) }
            HStack {
                TextField("写下一个目标，回车添加", text: $input)
                    .textFieldStyle(.roundedBorder).onSubmit(insert).focused($entryFocus)
                Button(action: insert) { Image(systemName: "plus").frame(width: 24, height: 18) }
                    .buttonStyle(.borderedProminent).help("添加目标").disabled(blank(input))
            }.disabled(model.locked)
            if model.items.isEmpty {
                VStack(spacing: 12) {
                    Image(nsImage: Sprites.shared.still).resizable().scaledToFit().frame(height: 100)
                    Text("先写下一件想完成的事").font(.headline)
                    Text("用目标旁的 + 把它拆成小步骤。").foregroundStyle(.secondary)
                }.frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 6) {
                        ForEach(visible) { row in
                            line(row.goal, level: row.depth)
                        }
                    }
                }.disabled(model.locked)
            }
            Divider()
            HStack {
                Text("进度按最末级目标计算").font(.caption).foregroundStyle(.secondary)
                Spacer()
                Button("撤销上一步") { model.undo() }.disabled(model.previous == nil || model.locked)
            }
        }.padding(22).frame(minWidth: 385, minHeight: 375)
        .onAppear { entryFocus = true }
        .sheet(item: $editing) { item in
            VStack(alignment: .leading, spacing: 15) {
                Text(addingChild ? "添加子目标" : "修改目标").font(.headline)
                TextField("目标名称", text: $draft).textFieldStyle(.roundedBorder)
                HStack {
                    Spacer()
                    Button("取消") { editing = nil }.keyboardShortcut(.cancelAction)
                    Button("保存") {
                        if addingChild { collapsed.remove(item.id); model.add(draft, parent: item.id) }
                        else { model.update(item.id) { $0.title = String(draft.trimmingCharacters(in: .whitespacesAndNewlines).prefix(120)) } }
                        if model.error.isEmpty { editing = nil }
                    }.keyboardShortcut(.defaultAction).disabled(blank(draft))
                }
                if !model.error.isEmpty { Text(model.error).foregroundStyle(.orange) }
            }.padding(22).frame(width: 335)
        }
        .alert("删除这个目标和它的全部子目标？", isPresented: Binding(
            get: { deleting != nil }, set: { if !$0 { deleting = nil } }
        ), presenting: deleting) { item in
            Button("取消", role: .cancel) {}
            Button("删除", role: .destructive) { model.remove(item.id) }
        } message: { item in Text(item.title) }
    }

    private func blank(_ s: String) -> Bool { s.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }

    private func insert() {
        if !blank(input) { model.add(input); if model.error.isEmpty { input = "" } }
    }

    private func line(_ goal: Goal, level: Int) -> some View {
        let p = goal.progress
        let complete = p.finished == p.total
        return HStack(spacing: 8) {
            if !goal.children.isEmpty {
                Button {
                    if !collapsed.insert(goal.id).inserted { collapsed.remove(goal.id) }
                } label: { Image(systemName: collapsed.contains(goal.id) ? "chevron.right" : "chevron.down").frame(width: 11) }
                .help("折叠或展开")
            }
            Button { model.update(goal.id) { $0.mark(!complete) } } label: {
                Image(systemName: complete ? "checkmark.circle.fill" : (p.finished == 0 ? "circle" : "minus.circle.fill"))
                    .font(.system(size: 17)).foregroundStyle(complete ? Color.green : blue)
            }.help(complete ? "恢复未完成" : "标记完成")
            Text(goal.title).strikethrough(complete).lineLimit(3)
                .foregroundStyle(complete ? Color.secondary : Color.primary)
                .frame(maxWidth: .infinity, alignment: .leading).help(goal.title)
            if !goal.children.isEmpty { Text("\(p.finished)/\(p.total)").font(.caption).foregroundStyle(.secondary) }
            if level < 6 {
                Button { draft = ""; addingChild = true; editing = goal } label: { Image(systemName: "plus") }.help("添加子目标")
            }
            Menu {
                Button("重命名") { draft = goal.title; addingChild = false; editing = goal }
                Button("删除…", role: .destructive) { deleting = goal }
            } label: { Image(systemName: "ellipsis") }.menuStyle(.borderlessButton).fixedSize()
        }.buttonStyle(.plain).padding(.vertical, 10).padding(.horizontal, 11)
            .background(Color.primary.opacity(0.045), in: RoundedRectangle(cornerRadius: 10))
            .padding(.leading, CGFloat(level) * 14)
    }
}
