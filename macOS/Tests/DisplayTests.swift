import SwiftUI
import AppKit
import QuartzCore

extension MonitorTests {
    static func displayLogic() {
        var requests: [URL] = []
        let support = SupportCommands { url in
            requests.append(url)
            return true
        }
        _ = support.body
        check(requests.isEmpty, "Never open a browser when making the Help menu")
        check(SupportCommands.title == "Support Billy's Monitor…", "Unexpected support label")
        support.showSupport()
        check(requests.count == 1, "Expected one browser request for one user action")
        check(requests.first?.absoluteString == "https://200iqworks.com/billy-monitor/#support",
              "The support link must contain only the approved address")
        let clock = FrameClock()
        check(clock.active(moving: true, reduceMotion: false, samples: 2) === clock, "Display clock")
        check(clock.active(moving: true, reduceMotion: true, samples: 2) == nil, "Reduced motion")
        check(clock.active(moving: false, reduceMotion: false, samples: 2) == nil, "Pause")
        check(clock.active(moving: true, reduceMotion: false, samples: 1) == nil, "First sample")
        check(TextFade.canBlend("78.7%", "78.8%"), "Value change")
        check(TextFade.canBlend("18.0 GiB", "18.0 MiB"), "Unit change")
        check(!TextFade.canBlend("78.7%", "78.7%"), "Stable digits")
        check(!TextFade.canBlend("—", "72%") && !TextFade.canBlend("78%", "—"), "Unavailable readings")
        let fade = TextFade(old: "12.4", new: "12.8", start: 10)
        check(fade.weight(at: 9.99) == 0 && fade.weight(at: 10.4) == 1, "Fade endpoints")
        check(abs(fade.weight(at: 10.19) - 0.5) < 1e-8, "Fade midpoint")
        for hz in [30, 60, 75, 90, 120, 144, 165, 240] {
            var prior = -1.0
            for step in 0...Int(ceil(Double(hz) * TextFade.duration)) {
                let value = fade.weight(at: 10 + Double(step) / Double(hz))
                check(value > prior && value <= 1, "Repeated or invalid frame weight")
                prior = value
            }
        }
    }

    static func drawing(_ content: some View) -> [UInt8] {
        let renderer = ImageRenderer(content: content)
        renderer.scale = 1
        guard let image = renderer.cgImage else { fatalError("Missing SwiftUI image") }
        let w = image.width, h = image.height
        var bytes = [UInt8](repeating: 0, count: 4 * w * h)
        bytes.withUnsafeMutableBytes { memory in
            let ctx = CGContext(data: memory.baseAddress, width: w, height: h, bitsPerComponent: 8,
                                bytesPerRow: w * 4, space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
            ctx.draw(image, in: CGRect(x: 0, y: 0, width: w, height: h))
        }
        return bytes
    }

    static func renderChecks(_ model: Dashboard) {
        for style in [ColorScheme.light, .dark] {
            func render(_ fraction: Double) -> [UInt8] {
                drawing(BlendText(old: "46.2 Mbps", new: "46.9 Mbps", mix: fraction)
                    .font(.system(size: 23, weight: .semibold, design: .rounded)).monospacedDigit()
                    .frame(width: 160, height: 44).environment(\.colorScheme, style))
            }
            let a = render(0), m = render(0.5), b = render(1)
            check(a != b && m != a && m != b, "Distinct rendered text frames")
            var error = 0, common = 0
            for i in stride(from: 3, to: a.count, by: 4) where a[i] > 32 && a[i] == b[i] {
                common += 1
                error = max(error, abs(Int(a[i]) - Int(m[i])))
            }
            print("Unchanged text pixels", style, common, "maximum alpha error", error)
            check(common > 150 && error <= 2, "Unchanged digits or units dimmed")
        }

        let clock = FrameClock()
        let history = model.plot
        let end = history.last!.time
        func graph(_ stamp: Double, reduceMotion: Bool) -> [UInt8] {
            clock.tick = FrameClock.Tick(date: end.addingTimeInterval(stamp), seconds: stamp)
            let source = clock.active(moving: true, reduceMotion: reduceMotion, samples: history.count)
            return drawing(Graph(history, seconds: 60, domain: 100, color: .blue, animate: true, value: \.cpu)
                .environment(\.liveClock, source).frame(width: 430, height: 100))
        }
        let still = graph(0, reduceMotion: true)
        let again = graph(1, reduceMotion: true)
        // SwiftUI may quantize an antialiased channel one level differently
        // across render passes. Compare geometry exactly and pixels to one LSB.
        func differs(_ a: [UInt8], _ b: [UInt8]) -> Bool {
            return a.count != b.count || zip(a, b).contains { abs(Int($0) - Int($1)) > 1 }
        }
        check(!differs(still, again), "Reduced motion graph changed")
        let begin = CACurrentMediaTime()
        var prior = graph(0, reduceMotion: false)
        for i in 1...60 {
            let current = graph(Double(i) / 60, reduceMotion: false)
            check(differs(current, prior), "Stalled SwiftUI graph")
            prior = current
        }
        let errors = zip(prior, still).map { abs(Int($0) - Int($1)) }
        print("Endpoint differences", errors.filter { $0 > 0 }.count, "maximum channel delta", errors.max() ?? 0)
        let start = PlotWindow(samples: history, seconds: 60, frame: end, moving: false)
        let finish = PlotWindow(samples: history, seconds: 60, frame: end.addingTimeInterval(1), moving: true)
        check(start.right == finish.right && start.span == finish.span && start.progress == finish.progress,
              "Animated endpoint geometry differs from still chart")
        check(!differs(prior, still), "Animated endpoint differs from still chart")
        print("60 distinct offscreen chart steps, elapsed ms", Int((CACurrentMediaTime() - begin) * 1000))
    }

    static func windowChecks(_ window: NSWindow, _ anchor: WindowLevel.Anchor) {
        let clock = FrameClock()
        anchor.clock = clock
        check(anchor.link != nil, "No display link attached")
        let hz = window.screen?.maximumFramesPerSecond ?? 0
        let target = anchor.link?.preferredFrameRateRange.preferred ?? 0
        print("Attached screen Hz", hz, "requested frame rate", target)
        check(hz == 0 || Int(target) == hz, "Screen cadence")
        check(window.isMovable && window.styleMask.contains([.closable, .resizable, .miniaturizable, .titled]),
              "Missing standard window behavior")
        let origin = window.frame.origin
        window.setFrameOrigin(NSPoint(x: origin.x + 31, y: origin.y + 21))
        check(window.frame.origin != origin && !window.isVisible, "Hidden window move")
        window.setContentSize(NSSize(width: 1020, height: 710))
        check(anchor.frame.size == NSSize(width: 1020, height: 710), "Hidden window resize")
        anchor.pinned = true
        window.setContentSize(NSSize(width: 850, height: 610))
        check(window.level == .floating && anchor.frame.width == 850 && !window.isVisible, "Pinned resize")
        anchor.pinned = false
        anchor.clock = nil
        check(window.level == .normal && anchor.link == nil && !window.isVisible, "Unpin and pause")
    }

    static func hostedChecks(_ window: NSWindow, _ model: Dashboard) {
        // Host the actual dashboard without ordering a window onto the desktop.
        // A paused model prevents the sampler from replacing synthetic readings.
        let host = NSHostingView(rootView: Monitor(model: model))
        window.contentView = host
        check(Monitor.productName == "Billy's Monitor", "Displayed product name changed")
        window.title = Monitor.productName
        check(window.title == "Billy's Monitor", "Window title changed")
        check(Monitor.pulse.representations.contains { $0.pixelsWide == 192 && $0.pixelsHigh == 192 },
              "Pulse resource missing")
        func capture(_ name: String) {
            guard let dir = ProcessInfo.processInfo.environment["BILLY_SNAPSHOTS"] else { return }
            host.layoutSubtreeIfNeeded()
            host.displayIfNeeded()
            CATransaction.flush()
            let frame = host.bounds
            guard let bitmap = host.bitmapImageRepForCachingDisplay(in: frame) else { fatalError("Frame not rendered") }
            host.cacheDisplay(in: frame, to: bitmap)
            let png = bitmap.representation(using: .png, properties: [:])!
            try! png.write(to: URL(fileURLWithPath: dir).appendingPathComponent(name + ".png"))
        }
        func scrollView(in view: NSView) -> NSScrollView? {
            if let scroll = view as? NSScrollView { return scroll }
            for child in view.subviews {
                if let scroll = scrollView(in: child) { return scroll }
            }
            return nil
        }
        for theme in Appearance.allCases {
            model.theme = theme
            switch theme {
            case .system: window.appearance = nil
            case .light: window.appearance = NSAppearance(named: .aqua)
            case .dark: window.appearance = NSAppearance(named: .darkAqua)
            }
            for page in Page.allCases {
                model.page = page
                for size in [NSSize(width: 850, height: 545), NSSize(width: 1050, height: 780)] {
                    window.setContentSize(size)
                    host.layoutSubtreeIfNeeded()
                    check(!window.isVisible && host.frame.size == size, "Hosted window size")
                    // Vertical scrolling is intentional on small screens. Check
                    // the laid out document instead of the host's ideal height.
                    guard let scroll = scrollView(in: host), let body = scroll.documentView else {
                        print("Missing scroll area")
                        exit(1)
                    }
                    let viewport = scroll.contentView.bounds
                    check(body.frame.width <= viewport.width + 1 && viewport.height > 0, "Horizontal overflow")
                    capture("\(theme)-\(page)-\(Int(size.width))")
                    if body.frame.height > viewport.height + 1 {
                        check(model.viewport === scroll, "Page commands have no viewport")
                        let initial = scroll.documentVisibleRect.minY
                        model.pageDown()
                        RunLoop.current.run(until: Date().addingTimeInterval(0.45))
                        let moved = scroll.documentVisibleRect.minY - initial
                        check(moved > 0, "Page Down did not move")
                        check(scroll.documentVisibleRect.maxY >= body.bounds.maxY - 1, "Page Down missed the last row")
                        model.pageDown()
                        check(scroll.documentVisibleRect.maxY <= body.bounds.maxY + 1, "Page Down past document")
                        capture("bottom-\(theme)-\(page)-\(Int(size.width))")
                        model.pageUp()
                        RunLoop.current.run(until: Date().addingTimeInterval(0.45))
                        check(abs(scroll.documentVisibleRect.minY - initial) < 1, "Page Up missed the first row")
                        model.pageUp()
                        check(scroll.documentVisibleRect.minY >= body.bounds.minY - 1, "Page Up past document")
                        print("Viewport", theme, page, "down", moved, "back", scroll.documentVisibleRect.minY)
                    }
                }
            }
        }
        model.page = .processes
        model.search = "No match"
        capture("empty-filter")
        model.search = ""
        model.privateMode = true
        capture("private")
        model.privateMode = false
        let unavailable = Dashboard()
        check(unavailable.processCount == "Waiting for process data" &&
              unavailable.coreSummary == "Waiting for readings", "Invented startup count")
        host.rootView = Monitor(model: unavailable)
        window.setContentSize(NSSize(width: 850, height: 545))
        capture("starting")
        let gap = Sample(time: Date(timeIntervalSinceReferenceDate: 780_000_000), cpu: nil, gpu: nil,
                         memory: nil, disk: nil, download: nil, upload: nil, cores: [], leader: nil)
        unavailable.accept(Reading(point: gap, processes: [], gpuName: nil, discontinuity: true))
        unavailable.page = .cores
        capture("unavailable-cores")
        unavailable.page = .processes
        capture("unavailable-processes")
        let process = ProcessSample(id: 12345, name: String(repeating: "Long application name ", count: 8),
                                    cpu: 24.2, resident: Format.gib * 29)
        let point = Sample(time: gap.time.addingTimeInterval(1), cpu: 39.2, gpu: nil, memory: Format.gib * 63,
                           disk: nil, download: nil, upload: nil, cores: [39.2], leader: process,
                           memorySize: 96 * Format.gib)
        unavailable.accept(Reading(point: point, processes: [process], gpuName: "Integrated graphics", discontinuity: false))
        unavailable.page = .overview
        check(unavailable.status == "Partial" && unavailable.processCount == "1 readable process" &&
              unavailable.coreSummary == "1 core", "Partial data or singular labels")
        capture("partial-long-name")
        unavailable.page = .timeline
        capture("timeline-long-name")
        unavailable.togglePause()
        window.appearance = nil
        window.contentView = nil
        model.theme = .system
        model.page = .overview
        print("Hosted views: 4 pages, 3 appearances, 2 sizes")
    }
}
