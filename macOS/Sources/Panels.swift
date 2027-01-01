import SwiftUI

extension Color {
    // Keep quiet labels readable on both control and window backgrounds.
    static let monitorDetail = Color(nsColor: NSColor(name: nil) { appearance in
        let dark = appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
        return NSColor(srgbRed: dark ? 0.74 : 0.29, green: dark ? 0.78 : 0.33,
                       blue: dark ? 0.83 : 0.38, alpha: 1)
    })
}

enum Ink {
    case cpu, gpu, memory, storage, network
    func color(_ scheme: ColorScheme) -> Color {
        let pair: (Int, Int)
        switch self {
        case .cpu: pair = (0x005785, 0x61d2ff)
        case .gpu: pair = (0x6431aa, 0xb69aff)
        case .memory: pair = (0x00644b, 0x59e5bd)
        case .storage: pair = (0x884500, 0xffc47b)
        case .network: pair = (0x1d50b4, 0x80b2ff)
        }
        let rgb = scheme == .dark ? pair.1 : pair.0
        return Color(red: Double(rgb >> 16) / 255, green: Double((rgb >> 8) & 255) / 255,
                     blue: Double(rgb & 255) / 255)
    }
}

struct Panel<Body: View>: View {
    let content: Body
    init(@ViewBuilder _ content: () -> Body) { self.content = content() }
    var body: some View {
        content
            .padding(15)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 15))
            .overlay(RoundedRectangle(cornerRadius: 15).stroke(.primary.opacity(0.10)))
    }
}

struct ChartPanel: View {
    let title: String
    let symbol: String
    let color: Color
    let value: String
    let note: String
    let graph: Graph
    var height: CGFloat = 92
    var body: some View {
        Panel {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Label(title, systemImage: symbol).font(.headline).foregroundStyle(color)
                    Spacer(minLength: 8)
                    Readout(value).font(.system(size: 23, weight: .semibold, design: .rounded))
                        .lineLimit(1).minimumScaleFactor(0.65)
                }
                graph.frame(height: height)
                Readout(note, alignment: .leading).font(.callout).foregroundStyle(Color.monitorDetail).lineLimit(1).truncationMode(.middle)
                    .help(note)
            }
        }
    }
}

struct Panels: View {
    @ObservedObject var model: Dashboard
    @Environment(\.colorScheme) private var scheme
    private var cpu: Color { Ink.cpu.color(scheme) }
    private var gpu: Color { Ink.gpu.color(scheme) }
    private var memory: Color { Ink.memory.color(scheme) }
    private var disk: Color { Ink.storage.color(scheme) }
    private var network: Color { Ink.network.color(scheme) }

    func graph(_ color: Color, _ domain: Double = 100, _ field: @escaping (Sample) -> Double?) -> Graph {
        var inspect: ((Date) -> Void)?
        if model.page == .timeline { inspect = { date in model.inspect(date) } }
        return Graph(model.plot, seconds: model.duration, domain: domain, color: color, animate: model.animation,
                     selected: model.selected, inspect: inspect, value: field)
    }

    private func range(_ field: (Sample) -> Double?) -> String {
        let data = model.visible.compactMap(field)
        guard !data.isEmpty else { return "Waiting for readings" }
        let mean = data.reduce(0, +) / Double(data.count)
        return "Average " + Format.percent(mean) + "     Peak " + Format.percent(data.max())
    }

    private var overview: some View {
        let latest = model.last
        let ram = latest?.memorySize ?? 0
        let capacity = latest?.diskSize ?? 0
        let maxRate = max(0.01, model.plot.compactMap(\.download).max() ?? 0)
        let gpuInfo = model.gpuName ?? "Graphics"
        return VStack(spacing: 12) {
            HStack(spacing: 12) {
                ChartPanel(title: "CPU", symbol: "cpu", color: cpu, value: Format.percent(latest?.cpu),
                           note: latest?.cpu == nil ? model.coreSummary : model.coreSummary + "     " + range(\.cpu),
                           graph: graph(cpu, 100, \.cpu))
                ChartPanel(title: "GPU", symbol: "display", color: gpu, value: Format.percent(latest?.gpu),
                           note: latest == nil ? "Waiting for readings" :
                              gpuInfo + "     " + (latest?.gpu == nil ? "Utilization unavailable" : range(\.gpu)),
                           graph: graph(gpu, 100, \.gpu))
            }
            HStack(spacing: 12) {
                ChartPanel(title: "Memory", symbol: "memorychip", color: memory, value: Format.space(latest?.memory),
                           note: latest == nil ? "Waiting for readings" :
                              "Estimated use of " + Format.space(latest?.memorySize, decimals: 0),
                           graph: graph(memory, ram, \.memory), height: 46)
                ChartPanel(title: "Storage", symbol: "internaldrive", color: disk, value: Format.space(latest?.disk, decimals: 0),
                           note: latest == nil ? "Waiting for readings" : (latest?.diskSize == nil ?
                              "Disk space unavailable" : "Used of " + Format.space(latest?.diskSize, decimals: 0)),
                           graph: graph(disk, capacity, \.disk), height: 46)
                ChartPanel(title: "Download", symbol: "arrow.down.circle", color: network,
                           value: Format.speed(latest?.download), note: latest == nil ?
                              "Waiting for readings" : "Upload   " + Format.speed(latest?.upload),
                           graph: graph(network, maxRate, \.download), height: 46)
            }
            Panel {
                VStack(spacing: 10) {
                    HStack {
                        Label("Top processes", systemImage: "list.bullet").font(.headline)
                        Spacer()
                        Button("View all") { model.page = .processes }
                            .buttonStyle(.plain).foregroundStyle(cpu)
                    }
                    ProcessList(rows: Array(model.rows.prefix(5)), hidden: model.privateMode,
                                missing: model.last == nil ? "Waiting for readings" : "Process data unavailable")
                }
            }
        }
    }

    private var cores: some View {
        let n = model.last?.cores.count ?? 0
        return LazyVGrid(columns: [GridItem(.adaptive(minimum: 236), spacing: 12)], spacing: 12) {
            ForEach(0..<n, id: \.self) { i in
                let field: (Sample) -> Double? = { $0.cores.indices.contains(i) ? $0.cores[i] : nil }
                ChartPanel(title: "Core \(i + 1)", symbol: "cpu", color: cpu,
                           value: Format.percent(model.last.flatMap(field)), note: range(field),
                           graph: graph(cpu, 100, field), height: 82)
            }
        }
    }

    private var timeline: some View {
        let current = model.current
        let rows: [(String, Color, (Sample) -> Double?, (Double?) -> String, Double)] = [
            ("CPU", cpu, { $0.cpu }, Format.percent, 100),
            ("GPU", gpu, { $0.gpu }, Format.percent, 100),
            ("Memory", memory, { $0.memory }, { Format.space($0) }, current?.memorySize ?? 1),
            ("Storage", disk, { $0.disk }, { Format.space($0) }, current?.diskSize ?? 1),
            ("Download", network, { $0.download }, Format.speed, max(0.01, model.plot.compactMap(\.download).max() ?? 0)),
            ("Upload", memory, { $0.upload }, Format.speed, max(0.01, model.plot.compactMap(\.upload).max() ?? 0))
        ]
        return Panel {
            VStack(spacing: 10) {
                HStack {
                    Button("CPU peak") { model.peak() }.disabled(!model.visible.contains { $0.cpu != nil })
                    Button { model.step(-1) } label: { Image(systemName: "chevron.left") }
                        .accessibilityLabel("Previous sample").keyboardShortcut(.leftArrow, modifiers: [.command])
                    Readout(Format.time(current?.time))
                    Button { model.step(1) } label: { Image(systemName: "chevron.right") }
                        .accessibilityLabel("Next sample").keyboardShortcut(.rightArrow, modifiers: [.command])
                    Button("Now") { if model.paused { model.togglePause() } }.disabled(!model.paused)
                    Spacer()
                    if let leader = current?.leader {
                        Text(model.privateMode ? "Private process" : leader.name).lineLimit(1).foregroundStyle(Color.monitorDetail)
                            .help(model.privateMode ? "Private process" : leader.name)
                        Readout(Format.percent(leader.cpu) + " CPU").id(leader.id)
                            .lineLimit(1).foregroundStyle(Color.monitorDetail)
                    }
                }
                Divider()
                ForEach(rows.indices, id: \.self) { index in
                    let item = rows[index]
                    HStack {
                        VStack(alignment: .leading, spacing: 5) {
                            Text(item.0).font(.headline).foregroundStyle(item.1)
                            Readout(item.3(current.flatMap(item.2)), alignment: .leading)
                        }.frame(width: 130, alignment: .leading)
                        graph(item.1, item.4, item.2)
                            .frame(height: 65)
                    }
                }
            }
        }
    }

    @ViewBuilder var body: some View {
        switch model.page {
        case .overview: overview
        case .cores:
            if model.last?.cores.isEmpty != false {
                ContentUnavailableView(model.last == nil ? "Waiting for readings" : "Core readings unavailable",
                                       systemImage: "cpu")
            } else {
                cores
            }
        case .timeline: timeline
        case .processes:
            Panel {
                VStack(spacing: 12) {
                    HStack {
                        if !model.privateMode {
                            TextField("Filter by name or PID", text: $model.search)
                                .textFieldStyle(.roundedBorder).frame(maxWidth: 300)
                        }
                        Spacer()
                        Picker("Sort by", selection: $model.byMemory) {
                            Text("CPU").tag(false)
                            Text("Memory").tag(true)
                        }.pickerStyle(.segmented).fixedSize()
                    }
                    ProcessList(rows: model.processes, hidden: model.privateMode,
                                missing: model.last == nil ? "Waiting for readings" :
                                    (model.rows.isEmpty ? "Process data unavailable" : "No matching processes"))
                }
            }
        }
    }
}

struct ProcessList: View {
    let rows: [ProcessSample]
    let hidden: Bool
    let missing: String
    var body: some View {
        VStack(spacing: 3) {
            HStack {
                Text("Process").frame(maxWidth: .infinity, alignment: .leading)
                if !hidden { Text("PID").frame(width: 76, alignment: .trailing) }
                Text("CPU share").frame(width: 122, alignment: .trailing)
                Text("Resident memory").frame(width: 142, alignment: .trailing)
            }.font(.callout).foregroundStyle(Color.monitorDetail)
            Divider()
            if rows.isEmpty { Text(missing).foregroundStyle(Color.monitorDetail).padding() }
            LazyVStack(spacing: 0) {
                ForEach(rows) { row in
                    HStack {
                        Text(hidden ? "Private process" : row.name).lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .help(hidden ? "Private process" : row.name)
                        if !hidden { Text(String(row.id)).foregroundStyle(Color.monitorDetail).frame(width: 76, alignment: .trailing) }
                        Readout(Format.percent(row.cpu)).frame(width: 122, alignment: .trailing)
                        Readout(Format.number(row.resident / 1_048_576) + " MiB").frame(width: 142, alignment: .trailing)
                    }.monospacedDigit().frame(height: 27)
                    .accessibilityElement(children: .combine)
                }
            }
        }
    }
}
