import SwiftUI
import AppKit
import QuartzCore

extension MonitorTests {
    static func displayLogic() {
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
        func scrollView(in view: NSView) -> NSScrollView? {
            if let scroll = view as? NSScrollView { return scroll }
            for child in view.subviews {
                if let scroll = scrollView(in: child) { return scroll }
            }
            return nil
        }
        for theme in Appearance.allCases {
            model.theme = theme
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
                    if body.frame.height > viewport.height + 1 {
                        body.scrollToVisible(NSRect(x: 0, y: body.bounds.maxY - 1, width: 1, height: 1))
                        check(scroll.documentVisibleRect.maxY >= body.bounds.maxY - 1, "Unreachable last row")
                        body.scrollToVisible(NSRect(x: 0, y: 0, width: 1, height: 1))
                    }
                }
            }
        }
        window.contentView = nil
        model.theme = .system
        model.page = .overview
        print("Hosted views: 4 pages, 3 appearances, 2 sizes")
    }
}
