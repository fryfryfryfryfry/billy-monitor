import SwiftUI
import AppKit

@main
@MainActor
enum MonitorTests {
    static var checks = 0
    static func check(_ ok: Bool, _ detail: String) {
        guard ok else {
            print("Billy's Monitor test failed: " + detail)
            exit(1)
        }
        checks += 1
    }

    static func mock(_ i: Int, cpu: Double?) -> Reading {
        let x = Double(i)
        let time = Date(timeIntervalSinceReferenceDate: 780_000_000 + x)
        let names = ["Video Editor", "Browser", "Desktop", "Music", "Calendar", "Canvas"]
        let rows = names.enumerated().map { index, name in
            ProcessSample(id: Int32(310 + index), name: name, cpu: (cpu ?? 0) / Double(2 + index * 3),
                          resident: (2.8 / Double(index + 1)) * Format.gib)
        }
        let point = Sample(time: time, cpu: cpu, gpu: 61 + 14 * sin(x * 0.29) + 6 * cos(x * 0.71),
                           memory: (15 + 1.4 * sin(x / 10)) * Format.gib, disk: 289 * Format.gib,
                           download: 23 + 8 * cos(x / 2) + 3 * sin(x / 0.9), upload: 1.5,
                           cores: (0..<8).map { 43 + 23 * cos(x / 3 + Double($0)) }, leader: rows.first,
                           memorySize: 32 * Format.gib, diskSize: 492 * Format.gib)
        return Reading(point: point, processes: rows, gpuName: "Apple GPU", discontinuity: false)
    }

    static func curves() {
        let values: [Double] = [0, 20, 20, 1, 100, 0, 0.01, 0.02, 1, 66, 75, 90, 15, 0]
        let points = values.enumerated().map { i, y in Trace.Point(x: Double(i) * (1 + Double(i) / 50), y: y) }
        for frame in 0...60 {
            let fraction = Double(frame) / 60
            let t = Trace.parameter(fraction), u = 1 - t
            let x = 3 * t * u * (u * Trace.reach + t * (1 - Trace.reach)) + t * t * t
            check(abs(fraction - x) < 1e-9, "Cursor left the measured curve")
            for i in 1..<points.count {
                let s = Trace.segment(points, endingAt: i, progress: Double(frame) / 60)
                check(s.value(0) == s.a.y && s.value(1) == s.b.y, "Moved data point")
                let sign = s.b.y >= s.a.y ? 1.0 : -1.0
                var last = s.a.y
                var monotone = true
                for j in 1...100 {
                    let value = s.value(Double(j) / 100)
                    if (value - last) * sign < -1e-9 { monotone = false }
                    last = value
                }
                check(monotone, "Curve reversed or overshot within an interval")
                if i > 1 {
                    let prior = Trace.segment(points, endingAt: i - 1, progress: Double(frame) / 60)
                    let left = (prior.b.y - prior.right) / (prior.b.x - prior.a.x)
                    let right = (s.left - s.a.y) / (s.b.x - s.a.x)
                    check(abs(left - right) < 1e-9, "Sharp corner")
                }
            }
        }
        let runs = Trace.runs([mock(0, cpu: 3).point, mock(1, cpu: nil).point,
                               mock(2, cpu: 1).point, mock(5, cpu: 2).point], \.cpu)
        check(runs.map(\.count) == [1, 1, 1], "Gap was connected")
        let list = (0...60).map { mock($0, cpu: Double($0)).point }
        let end = list[60].time
        let early = PlotWindow(samples: list, seconds: 60, frame: end, moving: true)
        let still = PlotWindow(samples: list, seconds: 60, frame: end, moving: false)
        check(early.nearest(list, fraction: 1, duration: 60) == list[59].time, "Live hit lags or leads the chart")
        check(still.nearest(list, fraction: 1, duration: 60) == end, "Still hit failed")
        let next = list + [mock(61, cpu: 84).point]
        let rollover = PlotWindow(samples: next, seconds: 60, frame: next.last!.time, moving: true)
        check(rollover.right == still.right && rollover.span == still.span, "Window jumped")
        let old = Array(points.dropLast())
        for i in 1..<old.count {
            let a = Trace.segment(old, endingAt: i, progress: 1)
            let b = Trace.segment(points, endingAt: i, progress: 0)
            check(a.left == b.left && a.right == b.right, "History jumped on new sample")
        }
    }

    static func meters() {
        let old = BMTicks(busy: 6, idle: 2), new = BMTicks(busy: 7, idle: 11)
        check(Meter.cpu([new], [old]).0 == 10, "CPU share")
        check(Meter.cpu([old], [new]).0 == nil, "CPU reset")
        check(Meter.cpu([old], []).0 == nil, "CPU topology")
        let a = BMLink(index: 4, input: 100, output: 10)
        let b = BMLink(index: 4, input: 1_000_100, output: 500_010)
        let pair = Meter.traffic([b], [a], seconds: 1)
        check(pair.0 == 8 && pair.1 == 4, "Network units")
        check(Meter.traffic([b], [a], seconds: 4).0 == nil, "Unobserved interval")
        check(Meter.traffic([a], [b], seconds: 1).0 == nil, "Link reset")
        check(Meter.traffic([a], [], seconds: 1).0 == nil, "New adapter")
        var process = BMTask()
        process.pid = 42
        var later = process
        later.seconds = 0.5
        check(Meter.share(later, process, seconds: 1, cores: 4) == 12.5, "Process CPU share")
        later.born = 8
        check(Meter.share(later, process, seconds: 1, cores: 4) == nil, "PID reuse")
    }

    static func relaunchAndGaps() {
        let domain = "com.200iqworks.billymonitor.tests." + UUID().uuidString
        let defaults = UserDefaults(suiteName: domain)!
        defer { defaults.removePersistentDomain(forName: domain) }
        let model = Dashboard(preferences: defaults)
        check(model.smooth && !model.pinned && !model.privateMode && model.theme == .system, "First launch")
        model.pinned = true
        model.smooth = false
        model.theme = .dark
        model.privateMode = true
        model.byMemory = true
        model.search = "Sensitive filter"
        model.setDuration(300)
        model.setDuration(0)
        model.accept(mock(1, cpu: 99))
        model.togglePause()
        model.togglePause()
        let next = mock(2, cpu: nil)
        model.accept(Reading(point: next.point, processes: next.processes, gpuName: nil, discontinuity: true))
        model.accept(mock(3, cpu: 14))
        check(model.history.count == 3 && model.history.first?.cpu == 99, "Lost peak on resume")
        let segments = Trace.runs(model.history, \.memory)
        check(segments.map(\.count) == [1, 2], "Line drawn across a brief pause")
        let pair = Array(model.history.prefix(2))
        let window = PlotWindow(samples: pair, seconds: 60, frame: next.point.time, moving: true)
        check(window.progress == 1 && window.right == next.point.time.timeIntervalSinceReferenceDate,
              "Clock animated through an unobserved interval")
        model.peak()
        check(model.current?.cpu == 99, "Peak missing from Timeline")
        let reopened = Dashboard(preferences: defaults)
        check(reopened.privateMode && reopened.pinned && !reopened.smooth, "Privacy, pin or motion lost")
        check(reopened.theme == .dark && reopened.byMemory && reopened.duration == 300, "Display options lost")
        check(reopened.search.isEmpty && reopened.history.isEmpty && reopened.rows.isEmpty &&
              !reopened.paused && reopened.selected == nil, "Session state leaked to next launch")
        check(Set(defaults.persistentDomain(forName: domain)!.keys) ==
              ["historySeconds", "pinned", "smooth", "sortByMemory", "hideProcesses", "appearance"],
              "Unexpected saved data")
        defaults.set(9999, forKey: "historySeconds")
        defaults.set("Other", forKey: "appearance")
        let restored = Dashboard(preferences: defaults)
        check(restored.duration == 60 && restored.theme == .system, "Invalid preferences accepted")
        model.accept(mock(0, cpu: 10))
        check(model.history.count == 1, "Invalid time order after clock reversal")
        model.accept(mock(1200, cpu: 11))
        check(model.history.count == 1, "Expired sample after wake")
    }

    static func panels() throws {
        let model = Dashboard()
        check(model.status == "Starting", "Starting status")
        for i in 0...60 {
            let x = Double(i)
            let load = i == 47 ? 96 : 38 + 14 * sin(x / 4) + 6 * cos(x * 0.7)
            model.accept(mock(i, cpu: load))
        }
        check(model.status == "Live", "Live status")
        model.peak()
        check(model.current?.cpu == 96 && model.paused && model.selected == model.visible[47].time, "CPU peak")
        model.step(-1)
        check(model.selected == model.visible[46].time, "Previous sample")
        model.step(1)
        check(model.current?.cpu == 96, "Next sample")
        model.search = "video"
        check(model.processes.count == 1, "Process filter")
        model.privateMode = true
        check(model.processes.count == 6, "Filter in private mode")
        model.privateMode = false
        model.search = ""
        model.selected = nil
        model.page = .overview
        if let path = ProcessInfo.processInfo.environment["BILLY_SNAPSHOTS"] {
            // Exercise the app's own anchor without putting a window on screen.
            _ = NSApplication.shared
            let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 850, height: 620),
                                  styleMask: [.titled, .resizable, .miniaturizable, .closable],
                                  backing: .buffered, defer: true)
            let anchor = WindowLevel.Anchor()
            window.contentView = anchor
            anchor.pinned = true
            check(!window.isVisible && window.level == .floating, "Floating window level")
            anchor.pinned = false
            check(!window.isVisible && window.level == .normal, "Restored window level")
            windowChecks(window, anchor)
            renderChecks(model)
            hostedChecks(window, model)
            for (name, theme, width) in [("light", ColorScheme.light, 850.0), ("dark", .dark, 1050.0)] {
                let panels = Panels(model: model).padding(16).frame(width: width)
                    .background(Color(nsColor: .windowBackgroundColor)).environment(\.colorScheme, theme)
                let renderer = ImageRenderer(content: panels)
                guard let bitmap = renderer.cgImage else { fatalError("Cannot render dashboard") }
                check(bitmap.width == Int(width) && bitmap.height >= 400, "Unexpected rendering dimensions")
                let png = NSBitmapImageRep(cgImage: bitmap).representation(using: .png, properties: [:])!
                try png.write(to: URL(fileURLWithPath: path).appendingPathComponent(name + ".png"))
            }
        }
        model.togglePause()
        check(!model.paused && model.selected == nil, "Resume sampling")
    }

    static func main() async throws {
        curves()
        displayLogic()
        meters()
        relaunchAndGaps()
        try panels()
        let sampler = Sampler()
        let a = await sampler.next(generation: 0)
        try await Task.sleep(for: .seconds(1))
        let b = await sampler.next(generation: 0)
        let c = await sampler.next(generation: 1)
        check(a.point.cpu == nil && a.point.download == nil, "First rate baseline")
        check(c.point.cpu == nil && c.point.upload == nil && c.discontinuity, "No rate across pause")
        check(b.point.cpu.map { (0...100).contains($0) } == true, "CPU counter")
        check(b.point.memory != nil && b.point.disk != nil, "Memory and disk")
        check(!b.processes.isEmpty, "Readable process table")
        print("Live counters available. GPU \(b.point.gpu != nil). Network \(b.point.download != nil).")
        print("Billy's Monitor tests passed: \(checks)")
    }
}
