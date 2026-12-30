import SwiftUI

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
    @Published var duration = 60
    @Published var paused = false
    @Published var pinned = false
    @Published var privateMode = false
    @Published var smooth = true
    @Published var theme = Appearance.system
    @Published var search = ""
    @Published var byMemory = false
    @Published var selected: Date?
    @Published private(set) var history = [Sample]()
    @Published private(set) var rows = [ProcessSample]()
    @Published private(set) var gpuName: String?
    private let sampler = Sampler()
    private var generation = 0

    var last: Sample? { history.last }
    var status: String {
        if paused { return "Paused" }
        guard history.count > 1, let last else { return "Starting" }
        if last.cpu == nil || last.memory == nil || rows.isEmpty { return "Partial" }
        return "Live"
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
        if reading.discontinuity { history.removeAll(keepingCapacity: true) }
        history.append(reading.point)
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
