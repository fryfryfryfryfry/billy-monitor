import Foundation

// Use the exact same time window for plotting and selecting a reading.
struct PlotWindow {
    let right, span, progress: Double

    init(samples: [Sample], seconds: Int, frame: Date, moving: Bool) {
        let start = samples.first?.time.timeIntervalSinceReferenceDate ?? 0
        let end = samples.last?.time.timeIntervalSinceReferenceDate ?? start
        let previous = samples.dropLast().last?.time.timeIntervalSinceReferenceDate ?? end
        let continuous = samples.last?.breakBefore != true && end > previous && end - previous <= 2.5
        progress = moving && continuous ? min(1, max(0, frame.timeIntervalSinceReferenceDate - end)) : 1
        right = previous + (end - previous) * progress
        span = max(10, min(Double(seconds), right - start))
    }

    func nearest(_ samples: [Sample], fraction: Double, duration: Int) -> Date? {
        guard let end = samples.last?.time else { return nil }
        let target = right - (1 - min(1, max(0, fraction))) * span
        let candidates = samples.filter { end.timeIntervalSince($0.time) <= Double(duration) }
        return candidates.min {
            abs($0.time.timeIntervalSinceReferenceDate - target) < abs($1.time.timeIntervalSinceReferenceDate - target)
        }?.time
    }
}

// X is real elapsed time, Y is a reading. The curve only exists while drawing.
struct Trace {
    // Match the horizontal shoulder of the Windows renderer. A longer
    // horizontal handle rounds narrow peaks while the measured x stays fixed.
    static let reach = 0.46

    static func parameter(_ fraction: Double) -> Double {
        if fraction <= 0 { return 0 }
        if fraction >= 1 { return 1 }
        var t = fraction
        for _ in 0..<5 {
            let u = 1 - t
            let x = 3 * t * u * (u * reach + t * (1 - reach)) + t * t * t
            let dx = 3 * ((u * u + t * t) * reach + 2 * u * t * (1 - 2 * reach))
            t -= (x - fraction) / dx
        }
        return t
    }

    struct Point: Equatable {
        let x, y: Double
    }
    struct Segment {
        let a, b: Point
        let left, right: Double

        func value(_ t: Double) -> Double {
            let u = 1 - t
            return a.y * u * u * u + 3 * left * t * u * u + 3 * right * t * t * u + b.y * t * t * t
        }
    }

    // Tangents are zero at reversals. The smaller adjacent slope preserves
    // the order of both handles and both endpoints, even with irregular time.
    static func slope(_ a: Point, _ b: Point, _ c: Point) -> Double {
        guard a.x < b.x, b.x < c.x else { return 0 }
        let first = (b.y - a.y) / (b.x - a.x)
        let next = (c.y - b.y) / (c.x - b.x)
        guard first * next > 0 else { return 0 }
        return abs(first) < abs(next) ? first : next
    }

    static func segment(_ points: [Point], endingAt i: Int, progress: Double) -> Segment {
        let a = points[i - 1], b = points[i]
        let handle = (b.x - a.x) * reach
        func tangent(_ j: Int) -> Double {
            guard j > 0, j < points.count - 1 else { return 0 }
            let blend = j == points.count - 2 ? progress : 1
            return blend * slope(points[j - 1], points[j], points[j + 1])
        }
        return Segment(a: a, b: b, left: a.y + tangent(i - 1) * handle,
                       right: b.y - tangent(i) * handle)
    }

    // Missing samples remain holes, including runs of unavailable GPU readings.
    static func runs(_ samples: [Sample], _ value: (Sample) -> Double?) -> [[Point]] {
        var result = [[Point]]()
        var line = [Point]()
        for sample in samples {
            let x = sample.time.timeIntervalSinceReferenceDate
            let y = value(sample)
            let breakTime = line.last.map { x <= $0.x || x - $0.x > 2.5 } ?? false
            if y?.isFinite != true || breakTime || sample.breakBefore {
                if !line.isEmpty { result.append(line); line = [] }
            }
            if let y, y.isFinite { line.append(Point(x: x, y: y)) }
        }
        if !line.isEmpty { result.append(line) }
        return result
    }
}
