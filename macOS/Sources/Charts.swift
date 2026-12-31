import SwiftUI

struct Graph: View {
    let samples: [Sample]
    let seconds: Int
    let domain: Double
    let color: Color
    let animate: Bool
    let selected: Date?
    let inspect: ((Date) -> Void)?
    let runs: [[Trace.Point]]
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.liveClock) private var clock
    @Environment(\.colorSchemeContrast) private var contrast

    init(_ history: [Sample], seconds: Int, domain: Double, color: Color, animate: Bool,
         selected: Date? = nil, inspect: ((Date) -> Void)? = nil, value: @escaping (Sample) -> Double?) {
        self.samples = history
        self.seconds = seconds
        self.domain = max(0.000001, domain)
        self.color = color
        self.animate = animate
        self.selected = selected
        self.inspect = inspect
        self.runs = Trace.runs(history, value)
    }

    var body: some View {
        let moving = animate && !reduceMotion && samples.count > 1 && clock != nil
        let frame = moving ? clock?.tick.date ?? Date() : Date()
        let window = PlotWindow(samples: samples, seconds: seconds, frame: frame, moving: moving)
        canvas(window)
                .overlay {
                    if let inspect {
                        GeometryReader { geo in
                            Color.clear.contentShape(Rectangle()).onTapGesture { location in
                                let fraction = (location.x - 5) / max(1, geo.size.width - 10)
                                if let date = window.nearest(samples, fraction: fraction, duration: seconds) {
                                    inspect(date)
                                }
                            }
                        }
                    }
                }
                .accessibilityHidden(true)
    }

    private func canvas(_ window: PlotWindow) -> some View {
            Canvas { context, size in
                let w = size.width - 10, h = size.height - 10
                guard w > 0, h > 0 else { return }
                for y in [5.0, h * 0.5 + 5, h + 5] {
                    var grid = Path()
                    grid.move(to: CGPoint(x: 5, y: y))
                    grid.addLine(to: CGPoint(x: w + 5, y: y))
                    context.stroke(grid, with: .color(.primary.opacity(0.11)), lineWidth: 0.7)
                }
                guard let end = samples.last?.time.timeIntervalSinceReferenceDate else { return }
                let t = window.progress, right = window.right, span = window.span
                func x(_ value: Double) -> Double { 5 + w * (1 + (value - right) / span) }
                func y(_ value: Double) -> Double { 5 + h * (1 - min(1, max(0, value / domain))) }
                func loc(_ p: Trace.Point) -> CGPoint { CGPoint(x: x(p.x), y: y(p.y)) }
                let gradient = Gradient(colors: [color.opacity(0.28), color.opacity(0.015)])
                context.drawLayer { layer in
                    layer.clip(to: Path(CGRect(x: 5, y: 0, width: w + 0.5, height: size.height)))
                    for line in runs {
                        guard let a = line.first, let b = line.last, b.x >= right - span else { continue }
                        var path = Path()
                        path.move(to: loc(a))
                        for i in 1..<line.count {
                            let s = Trace.segment(line, endingAt: i, progress: b.x == end ? t : 1)
                            let handle = (s.b.x - s.a.x) * Trace.reach
                            path.addCurve(to: loc(s.b),
                                          control1: CGPoint(x: x(s.a.x + handle), y: y(s.left)),
                                          control2: CGPoint(x: x(s.b.x - handle), y: y(s.right)))
                        }
                        var area = path
                        area.addLine(to: CGPoint(x: x(b.x), y: h + 5))
                        area.addLine(to: CGPoint(x: x(a.x), y: h + 5))
                        area.closeSubpath()
                        layer.fill(area, with: .linearGradient(gradient, startPoint: .zero,
                                                              endPoint: CGPoint(x: 0, y: h)))
                        layer.stroke(path, with: .color(color),
                                     style: StrokeStyle(lineWidth: contrast == .increased ? 2.8 : 2.1,
                                                        lineCap: .round, lineJoin: .round))
                    }
                }
                if let selected {
                    let xx = x(selected.timeIntervalSinceReferenceDate)
                    var marker = Path()
                    marker.move(to: CGPoint(x: xx, y: 2))
                    marker.addLine(to: CGPoint(x: xx, y: size.height - 2))
                    context.stroke(marker, with: .color(.primary.opacity(0.65)),
                                   style: StrokeStyle(lineWidth: 1, dash: [3, 3]))
                }
                for line in runs {
                    guard let last = line.last else { continue }
                    var point: CGPoint?
                    if let selected, let p = line.first(where: { $0.x == selected.timeIntervalSinceReferenceDate }) {
                        point = loc(p)
                    } else if selected == nil && last.x == end && line.count > 1 {
                        let segment = Trace.segment(line, endingAt: line.count - 1, progress: t)
                        point = CGPoint(x: w + 5, y: y(segment.value(Trace.parameter(t))))
                    } else if line.count == 1 && last.x <= right { point = loc(last) }
                    if let p = point, p.x >= 5, p.x <= w + 5.5 {
                        let dot = CGRect(x: p.x - 3.1, y: p.y - 3.1, width: 6.2, height: 6.2)
                        context.fill(Path(ellipseIn: dot.insetBy(dx: -2.3, dy: -2.3)), with: .color(color.opacity(0.18)))
                        context.fill(Path(ellipseIn: dot), with: .color(color))
                    }
                }
            }
    }
}
