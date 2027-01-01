import SwiftUI
import AppKit
import QuartzCore
import Observation

// Select the property wrapper explicitly. The similarly named SwiftUI macro
// requires plug-ins that aren't included with every Command Line Tools SDK.
typealias ViewState<Value> = SwiftUI.State<Value>

// One display link per window. AppKit follows the screen as the window moves.
// The clock updates only the charts and the readouts currently in transition.
@MainActor @Observable
final class FrameClock: NSObject {
    struct Tick {
        var date: Date
        var seconds: CFTimeInterval
    }
    var tick = Tick(date: Date(), seconds: CACurrentMediaTime())
    @objc func step(_ link: CADisplayLink) {
        tick = Tick(date: Date(), seconds: CACurrentMediaTime())
    }

    func active(moving: Bool, reduceMotion: Bool, samples: Int) -> FrameClock? {
        moving && !reduceMotion && samples > 1 ? self : nil
    }
}

private enum LiveClockKey: EnvironmentKey {
    static let defaultValue: FrameClock? = nil
}
extension EnvironmentValues {
    var liveClock: FrameClock? {
        get { self[LiveClockKey.self] }
        set { self[LiveClockKey.self] = newValue }
    }
}

struct TextFade {
    let old: String
    let new: String
    let start: CFTimeInterval
    static let duration = 0.380

    static func canBlend(_ old: String, _ new: String) -> Bool {
        old != new && !old.isEmpty && !new.isEmpty && !old.contains("—") && !new.contains("—")
    }

    func weight(at now: CFTimeInterval) -> Double {
        let t = min(1, max(0, (now - start) / Self.duration))
        return t * t * (3 - 2 * t)
    }
}

// Matching antialiased strokes contribute (1 - mix) + mix. Using source over
// for the second layer would dim unchanged digits at the midpoint.
struct BlendText: View {
    let old, new: String
    let mix: Double
    var alignment: Alignment = .trailing

    var body: some View {
        ZStack(alignment: alignment) {
            Text(verbatim: old).opacity(1 - mix)
            Text(verbatim: new).opacity(mix).blendMode(.plusLighter)
        }
        .compositingGroup()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(Text(verbatim: new))
    }
}

struct Readout: View {
    let value: String
    let alignment: Alignment
    @ViewState private var fade: TextFade?
    @Environment(\.liveClock) private var clock
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.colorSchemeContrast) private var contrast

    init(_ value: String, alignment: Alignment = .trailing) {
        self.value = value
        self.alignment = alignment
    }

    var body: some View {
        let enabled = clock != nil && !reduceMotion && contrast != .increased
        let now = enabled && fade != nil ? clock?.tick.seconds ?? 0 : 0
        let weight = fade?.weight(at: now) ?? 1
        Group {
            if enabled, let fade, fade.new == value, weight < 1 {
                BlendText(old: fade.old, new: value, mix: weight, alignment: alignment)
            } else {
                Text(verbatim: value)
            }
        }
        .monospacedDigit()
        .onChange(of: value) { old, new in
            fade = enabled && TextFade.canBlend(old, new)
                ? TextFade(old: old, new: new, start: CACurrentMediaTime()) : nil
        }
        .onChange(of: enabled) { _, _ in fade = nil }
        .onChange(of: weight >= 1) { _, finished in if finished { fade = nil } }
    }
}
