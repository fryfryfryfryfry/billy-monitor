import Foundation
import IOKit
import Metal

struct ProcessSample: Identifiable {
    let id: Int32
    let name: String
    let cpu: Double?
    let resident: Double
}

struct Sample {
    let time: Date
    let cpu, gpu, memory, disk, download, upload: Double?
    let cores: [Double?]
    let leader: ProcessSample?
    var memorySize: Double = Double(ProcessInfo.processInfo.physicalMemory)
    var diskSize: Double? = nil
    var breakBefore = false
}

struct Reading {
    let point: Sample
    let processes: [ProcessSample]
    let gpuName: String?
    let discontinuity: Bool
}

enum Meter {
    static func percent(_ delta: UInt64, total: UInt64) -> Double? {
        guard total > 0, delta <= total else { return nil }
        return 100 * Double(delta) / Double(total)
    }

    static func cpu(_ current: [BMTicks], _ previous: [BMTicks]) -> (Double?, [Double?]) {
        let unavailable: (Double?, [Double?]) = (nil, Array(repeating: nil, count: current.count))
        guard !current.isEmpty, previous.count == current.count else { return unavailable }
        var busy: UInt64 = 0, total: UInt64 = 0
        var cores = [Double?]()
        for (new, old) in zip(current, previous) {
            guard new.busy >= old.busy, new.idle >= old.idle else { return unavailable }
            let active = new.busy - old.busy
            let ticks = active + (new.idle - old.idle)
            busy += active
            total += ticks
            cores.append(percent(active, total: ticks))
        }
        return (percent(busy, total: total), cores)
    }

    static func traffic(_ links: [BMLink], _ prior: [BMLink], seconds: Double) -> (Double?, Double?) {
        guard !links.isEmpty, seconds > 0, seconds <= 2.5, links.count == prior.count else { return (nil, nil) }
        var down = 0.0, up = 0.0
        for now in links {
            guard let old = prior.first(where: { $0.index == now.index }),
                  now.input >= old.input, now.output >= old.output else { return (nil, nil) }
            down += Double(now.input - old.input)
            up += Double(now.output - old.output)
        }
        return (down * 8e-6 / seconds, up * 8e-6 / seconds)
    }

    static func share(_ new: BMTask, _ old: BMTask?, seconds: Double, cores: Int) -> Double? {
        guard let old, new.pid == old.pid, new.born == old.born, new.seconds >= old.seconds,
              seconds > 0, seconds <= 2.5, cores > 0 else { return nil }
        let value = 100 * (new.seconds - old.seconds) / (seconds * Double(cores))
        return value.isFinite && value <= 100 ? value : nil
    }
}

// The actor serializes the counters off the main thread. Only the current
// process table, a per PID baseline and one leader per sample are retained.
actor Sampler {
    private var ticks = [BMTicks]()
    private var links = [BMLink]()
    private var tasks = [Int32: BMTask]()
    private var instant: TimeInterval?
    private var stamp: Date?
    private var generation = -1
    private let gpuName = MTLCreateSystemDefaultDevice()?.name

    private func gpu() -> Double? {
        guard let matching = IOServiceMatching("IOAccelerator") else { return nil }
        var iterator: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, matching, &iterator) == KERN_SUCCESS else { return nil }
        defer { IOObjectRelease(iterator) }
        while true {
            let service = IOIteratorNext(iterator)
            guard service != 0 else { return nil }
            defer { IOObjectRelease(service) }
            guard let stats = IORegistryEntryCreateCFProperty(service, "PerformanceStatistics" as CFString, nil, 0)?
                .takeRetainedValue() as? [String: Any],
                  let p = stats["Device Utilization %"] as? NSNumber else { continue }
            let load = p.doubleValue
            if (0...100).contains(load) { return load }
        }
    }

    func next(generation token: Int) -> Reading {
        let clock = ProcessInfo.processInfo.systemUptime
        let time = Date()
        let delta = clock - (instant ?? clock)
        let wall = time.timeIntervalSince(stamp ?? time)
        let gap = generation != token || delta <= 0 || delta > 2.5 || wall <= 0 || wall > 2.5
        instant = clock
        stamp = time
        generation = token
        if gap { ticks = []; links = []; tasks = [:] }

        var cpuData = [BMTicks](repeating: BMTicks(), count: 512)
        let count = bm_cpus(&cpuData, 512)
        let cpus = Array(cpuData.prefix(max(0, Int(count))))
        let (cpu, cores) = Meter.cpu(cpus, ticks)
        ticks = cpus

        var linkData = [BMLink](repeating: BMLink(), count: 256)
        let linkCount = bm_links(&linkData, 256)
        let active = Array(linkData.prefix(max(0, Int(linkCount))))
        let (download, upload) = Meter.traffic(active, links, seconds: delta)
        links = active

        var taskData = [BMTask](repeating: BMTask(), count: 8192)
        let taskCount = bm_tasks(&taskData, 8192)
        var rows = [ProcessSample]()
        var baseline = [Int32: BMTask]()
        for var task in taskData.prefix(max(0, Int(taskCount))) {
            guard baseline[task.pid] == nil else { continue }
            let name = withUnsafeBytes(of: &task.name) { bytes in
                String(decoding: bytes.prefix(while: { $0 != 0 }), as: UTF8.self)
            }
            let share = Meter.share(task, tasks[task.pid], seconds: delta, cores: cpus.count)
            rows.append(ProcessSample(id: task.pid, name: name.isEmpty ? "Process" : name,
                                      cpu: share, resident: Double(task.resident)))
            baseline[task.pid] = task
        }
        tasks = baseline
        rows.sort { a, b in
            if a.cpu == b.cpu { return a.resident > b.resident }
            return (a.cpu ?? -1) > (b.cpu ?? -1)
        }
        let leader = rows.first(where: { ($0.cpu ?? 0) > 0 })
        let memory = bm_memory()
        let disk = try? URL(fileURLWithPath: "/System/Volumes/Data")
            .resourceValues(forKeys: [.volumeTotalCapacityKey, .volumeAvailableCapacityKey])
        var used: Double?, size: Double?
        if let total = disk?.volumeTotalCapacity, let free = disk?.volumeAvailableCapacity,
           total > 0, free >= 0, free <= total {
            size = Double(total)
            used = Double(total - free)
        }
        let point = Sample(time: time, cpu: cpu, gpu: gpu(),
                           memory: memory.isFinite && memory <= Double(ProcessInfo.processInfo.physicalMemory) ? memory : nil,
                           disk: used, download: download, upload: upload, cores: cores,
                           leader: leader, diskSize: size)
        return Reading(point: point, processes: rows, gpuName: gpuName, discontinuity: gap)
    }
}
