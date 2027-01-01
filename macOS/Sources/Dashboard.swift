import SwiftUI
import AppKit

enum Page: String, CaseIterable {
    case overview = "Overview"
    case cores = "CPU cores"
    case processes = "Processes"
    case timeline = "Timeline"
}

enum Appearance: String, CaseIterable {
    case system = "System", light = "Light", dark = "Dark"
    var scheme: ColorScheme? {
        switch self {
        case .system: return nil
        case .light: return .light
        case .dark: return .dark
        }
    }
}

@MainActor
final class Dashboard: ObservableObject {
    @Published var page = Page.overview
    @Published private(set) var duration = 60 { didSet { preferences?.set(duration, forKey: "historySeconds") } }
    @Published var paused = false
    @Published var pinned = false { didSet { preferences?.set(pinned, forKey: "pinned") } }
    @Published var privateMode = false { didSet { preferences?.set(privateMode, forKey: "hideProcesses") } }
    @Published var smooth = true { didSet { preferences?.set(smooth, forKey: "smooth") } }
    @Published var theme = Appearance.system { didSet { preferences?.set(theme.rawValue, forKey: "appearance") } }
    @Published var search = ""
    @Published var byMemory = false { didSet { preferences?.set(byMemory, forKey: "sortByMemory") } }
    @Published var selected: Date?
    @Published private(set) var history = [Sample]()
    @Published private(set) var rows = [ProcessSample]()
    @Published private(set) var gpuName: String?
    private let sampler = Sampler()
    private var generation = 0
    private let preferences: UserDefaults?
    weak var viewport: NSScrollView?

    // Keep paging local to the dashboard when a picker has focus. Scroll the
    // document directly so the command also works before a display link ticks.
    func pageDown() { movePage(1) }
    func pageUp() { movePage(-1) }
    private func movePage(_ direction: CGFloat) {
        guard let scroll = viewport, let document = scroll.documentView else { return }
        var target = scroll.documentVisibleRect
        guard target.height > 0, document.bounds.height > target.height else { return }
        let distance = max(1, target.height - scroll.verticalPageScroll)
        let offset = direction * (document.isFlipped ? distance : -distance)
        target.origin.y = min(document.bounds.maxY - target.height,
                              max(document.bounds.minY, target.minY + offset))
        document.scrollToVisible(target)
    }

    // Tests and previews default to an isolated, in-memory model.
    init(preferences: UserDefaults? = nil) {
        self.preferences = preferences
        guard let preferences else { return }
        let seconds = preferences.integer(forKey: "historySeconds")
        duration = [60, 300, 900].contains(seconds) ? seconds : 60
        pinned = preferences.bool(forKey: "pinned")
        privateMode = preferences.bool(forKey: "hideProcesses")
        smooth = preferences.object(forKey: "smooth") as? Bool ?? true
        theme = Appearance(rawValue: preferences.string(forKey: "appearance") ?? "") ?? .system
        byMemory = preferences.bool(forKey: "sortByMemory")
    }

    var last: Sample? { history.last }
    var status: String {
        if paused { return "Paused" }
        guard history.count > 1, let last else { return "Starting" }
        if last.cpu == nil || last.memory == nil || last.disk == nil || rows.isEmpty { return "Partial" }
        return "Live"
    }
    var processCount: String {
        if last == nil { return "Waiting for process data" }
        if rows.isEmpty { return "Process data unavailable" }
        return rows.count == 1 ? "1 readable process" : "\(rows.count) readable processes"
    }
    var coreSummary: String {
        guard let count = last?.cores.count else { return "Waiting for readings" }
        guard count > 0 else { return "Core readings unavailable" }
        return count == 1 ? "1 core" : "\(count) cores"
    }
    var animation: Bool { smooth && !paused && selected == nil }
    var visible: [Sample] {
        guard let end = last?.time else { return [] }
        return Array(history.drop(while: { end.timeIntervalSince($0.time) > Double(duration) }))
    }
    var plot: [Sample] {
        guard let end = last?.time else { return [] }
        // Extra context off the left margin keeps the first on screen curve stable.
        return Array(history.drop(while: { end.timeIntervalSince($0.time) > Double(duration + 5) }))
    }
    var current: Sample? {
        if let selected { return history.first(where: { $0.time == selected }) }
        return last
    }
    var processes: [ProcessSample] {
        let filtered = privateMode || search.isEmpty ? rows : rows.filter {
            $0.name.localizedCaseInsensitiveContains(search) || String($0.id).contains(search)
        }
        return byMemory ? filtered.sorted { $0.resident > $1.resident } : filtered
    }

    func sampleLoop() async {
        let clock = ContinuousClock()
        while !Task.isCancelled {
            let due = clock.now.advanced(by: .seconds(1))
            if !paused {
                let token = generation
                let reading = await sampler.next(generation: token)
                if Task.isCancelled { return }
                if generation == token && !paused { accept(reading) }
            }
            do { try await clock.sleep(until: due, tolerance: .milliseconds(20)) }
            catch { return }
        }
    }

    func accept(_ reading: Reading) {
        var point = reading.point
        if let last, point.time <= last.time { history.removeAll(keepingCapacity: true) }
        point.breakBefore = reading.discontinuity
        history.append(point)
        if let first = history.first, point.time.timeIntervalSince(first.time) > 905 {
            history.removeAll { point.time.timeIntervalSince($0.time) > 905 }
        }
        if history.count > 930 { history.removeFirst(history.count - 930) }
        rows = reading.processes
        gpuName = reading.gpuName
    }

    func togglePause() {
        generation += 1
        paused.toggle()
        selected = nil
    }

    func inspect(_ date: Date) {
        if !paused { togglePause() }
        selected = date
    }

    func peak() {
        if let p = visible.filter({ $0.cpu != nil }).max(by: { ($0.cpu ?? 0) < ($1.cpu ?? 0) }) {
            page = .timeline
            inspect(p.time)
        }
    }

    func step(_ direction: Int) {
        let list = visible
        guard !list.isEmpty else { return }
        let i = list.firstIndex { $0.time == selected } ?? list.count - 1
        inspect(list[max(0, min(i + direction, list.count - 1))].time)
    }

    func setDuration(_ seconds: Int) {
        guard [60, 300, 900].contains(seconds) else { return }
        duration = seconds
        if let selected, !visible.contains(where: { $0.time == selected }) { self.selected = nil }
    }
}

enum Format {
    static let gib = 1_073_741_824.0
    static func number(_ n: Double?, decimals: Int = 1) -> String {
        guard let n, n.isFinite else { return "—" }
        return n.formatted(.number.precision(.fractionLength(decimals)))
    }
    static func percent(_ n: Double?) -> String {
        n == nil ? "—" : number(n) + "%"
    }
    static func space(_ bytes: Double?, decimals: Int = 1) -> String {
        guard let bytes else { return "—" }
        return number(bytes / gib, decimals: decimals) + " GiB"
    }
    static func speed(_ mbps: Double?) -> String {
        guard let mbps else { return "—" }
        return number(mbps, decimals: mbps < 10 ? 2 : 1) + " Mbps"
    }
    static func time(_ date: Date?) -> String {
        date?.formatted(date: .omitted, time: .standard) ?? "—"
    }
}
