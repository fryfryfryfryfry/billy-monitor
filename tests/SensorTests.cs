using Billy;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

// Run in an ordinary interactive Windows session. Never print process names,
// adapter names, machine identifiers, or the contents of the registry feed.
internal static class SensorTests
{
    static int checks, failed;

    static void Check(string label, bool pass)
    {
        checks++;
        if (pass) return;
        failed++;
        Console.Error.WriteLine("FAIL  " + label);
    }

    static bool Percent(double v) { return v >= 0 && v <= 100; }
    static bool Rate(double v) { return v >= 0 && !double.IsInfinity(v); }
    static bool Missing(double v) { return double.IsNaN(v); }

    static void Sensors()
    {
        const string cpu = "CPU [#0]: Example";
        const string amd = "CPU (Tctl/Tdie)";
        const string intel = "CPU Package";
        Check("package sensor", Thermal.Parse(cpu, intel, "47.5", "47.5 °C", 1) == 47.5);
        Check("die temperature", Thermal.Parse(cpu, "CPU Die (average)", "41", "41 °C", 1) == 41);
        Check("comma decimal", Thermal.Parse(cpu, amd, "71,2", "71,2 °C", 1) == 71.2);
        Check("Fahrenheit", Thermal.Parse(cpu, amd, "158", "158 °F", 0) == 70);
        Check("unavailable", Missing(Thermal.Parse(null, null, null, null, 0)));
        Check("wrong device", Missing(Thermal.Parse("GPU [#0]", intel, "41", "41 °C", 1)));
        Check("wrong label", Missing(Thermal.Parse(cpu, "CPU Core", "41", "41 °C", 1)));
        Check("unsupported units", Missing(Thermal.Parse(cpu, intel, "41", "41 W", 1)));
        Check("stale", Missing(Thermal.Parse(cpu, intel, "41", "41 °C", 8.1)));
        Check("clock reversal", Missing(Thermal.Parse(cpu, intel, "41", "41 °C", -1)));
        Check("out of range", Missing(Thermal.Parse(cpu, amd, "200", "200 °C", 1)));
        Check("malformed", Missing(Thermal.Parse(cpu, amd, "1,2.3", "1.2 °C", 1)));

        Check("physical", SystemReader.Physical(5, 1, 6));
        Check("down", !SystemReader.Physical(1, 2, 6));
        Check("virtual", !SystemReader.Physical(0, 1, 6));
        Check("filter", !SystemReader.Physical(3, 1, 6));
        Check("loopback", !SystemReader.Physical(1, 1, 24));
        Check("tunnel", !SystemReader.Physical(1, 1, 131));

        var cpus = new SortedDictionary<long, double>();
        SystemReader.GroupReading(cpus, "0,_Total", 36);
        SystemReader.GroupReading(cpus, "_Total", 40);
        SystemReader.GroupReading(cpus, "1,2", 65);
        SystemReader.GroupReading(cpus, "0,10", 32);
        SystemReader.GroupReading(cpus, "0,2", 10);
        Check("processor group ordering", cpus.Values.SequenceEqual(new double[] { 10, 32, 65 }));

        const string render = "_luid_0x0_0x1_phys_0_eng_0_engtype_3D";
        const string encode = "_luid_0x0_0x1_phys_0_eng_1_engtype_VideoEncode";
        const string decode = "_luid_0x0_0x2_phys_0_eng_0_engtype_VideoDecode";
        var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        WindowsEngines.Accumulate(totals, "bad", 90);
        WindowsEngines.Accumulate(totals, "pid_6" + render, double.NaN);
        Check("missing GPU engine", Missing(WindowsEngines.Summarize(totals).Load));
        WindowsEngines.Accumulate(totals, "pid_6" + render, 22);
        WindowsEngines.Accumulate(totals, "pid_7" + render, 18);
        WindowsEngines.Accumulate(totals, "pid_8" + encode, 20);
        WindowsEngines.Accumulate(totals, "pid_9" + decode, 25);
        var engine = WindowsEngines.Summarize(totals);
        Check("busiest GPU engine", engine.EngineOnly && engine.Load == 40);
        Check("video engine separation", engine.Encoder == 20 && engine.Decoder == 25);
        Check("unavailable GPU details", Missing(engine.TotalMiB) && Missing(engine.Temperature));
        WindowsEngines.Accumulate(totals, "pid_10" + render, 70);
        Check("GPU engine upper bound", WindowsEngines.Summarize(totals).Load == 100);

        Check("same process", ProcessReader.SameProcess(42, 42));
        Check("reused PID", !ProcessReader.SameProcess(42, 43));
        Check("missing start time", !ProcessReader.SameProcess(0, 0));
        Check("monotonic", ProcessReader.Rate(100, 40, 2) == 30);
        Check("counter reversal", Missing(ProcessReader.Rate(40, 100, 2)));
        Check("clock stalled", Missing(ProcessReader.Rate(100, 40, 0)));
        Check("image name", ProcessReader.DisplayName("editor.EXE", 1) == "editor");
        Check("blank name", ProcessReader.DisplayName(" ", 2) == "PID 2");
        Check("direction override", ProcessReader.DisplayName("abc\u202ex.exe", 1) == "abc\ufffdx");
        Check("non-BMP name", ProcessReader.DisplayName("app\U0001F4BB.exe", 1) == "app\U0001F4BB");

        Type[] providers = { typeof(SystemReader), typeof(ProcessReader), typeof(GpuReader),
            typeof(PdhQuery), typeof(Thermal) };
        foreach (var provider in providers)
        {
            var calls = provider.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(m => m.IsDefined(typeof(DllImportAttribute), false)).ToArray();
            Check("System32 imports for " + provider.Name, calls.Length > 0 && calls.All(m =>
            {
                var attr = m.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>();
                return attr != null && attr.Paths == DllImportSearchPath.System32;
            }));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Performance
    {
        public uint Length;
        public ulong Commit, Limit, Peak, Total, Available, Cache, Kernel, Paged, NonPaged, PageSize;
        public uint Handles, Processes, Threads;
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("psapi.dll")]
    static extern bool GetPerformanceInfo(out Performance data, int size);

    static void Live()
    {
        using (var gpu = new GpuReader())
        using (var windows = new WindowsEngines())
        using (var system = new SystemReader())
        using (var processes = new ProcessReader())
        using (var self = Process.GetCurrentProcess())
        {
            var first = system.Read();
            var start = processes.Read();
            gpu.Read();
            Check("CPU warmup", Missing(first.Cpu) && first.Threads.All(Missing));
            Check("network warmup", Missing(first.NetUp) && Missing(first.NetDown));
            Check("storage warmup", Missing(first.DiskBusy) && Missing(first.DiskRead) && Missing(first.DiskWrite));
            Check("process warmup", start.Rows.All(row => Missing(row.Cpu) && Missing(row.ReadBps) && Missing(row.WriteBps)));
            Check("GPU warmup", Missing(windows.Read().Load));
            Thread.Sleep(1000);

            var s = system.Read();
            Performance reference;
            Check("Windows memory reference", GetPerformanceInfo(out reference, Marshal.SizeOf(typeof(Performance))));
            Check("physical RAM", s.TotalMiB == reference.Total * reference.PageSize / 1048576.0);
            Check("used RAM", s.UsedMiB >= 0 && s.UsedMiB <= s.TotalMiB);
            Check("uptime progressed", s.Uptime > first.Uptime);
            Check("logical count", s.Threads.Length == SystemReader.ProcessorCount);
            Check("CPU total", Percent(s.Cpu) || (SystemReader.ProcessorCount > 64 && Missing(s.Cpu)));
            Check("logical range", s.Threads.All(v => Percent(v) || Missing(v)));
            Check("network sample", (Missing(s.NetDown) && Missing(s.NetUp)) || (Rate(s.NetDown) && Rate(s.NetUp)));
            Check("storage read", Missing(s.DiskRead) || Rate(s.DiskRead));
            Check("storage write", Missing(s.DiskWrite) || Rate(s.DiskWrite));
            Check("storage activity", Missing(s.DiskBusy) || Percent(s.DiskBusy));
            var p = processes.Read();
            Check("process snapshot", p.Count > 0 && p.Count == p.Rows.Length &&
                p.Rows.Select(row => row.Pid).Distinct().Count() == p.Count);
            Check("process rows", p.Rows.All(row => row.Pid > 0 && row.MiB >= 0 && !String.IsNullOrWhiteSpace(row.Name)));
            var own = p.Rows.Single(row => row.Pid == self.Id);
            Check("self rate", Percent(own.Cpu) && Rate(own.ReadBps) && Rate(own.WriteBps));
            Check("self working set", own.MiB > 0);
            var device = gpu.Read();
            var fallback = windows.Read();
            Check("Windows engines", fallback.EngineOnly && (Missing(fallback.Load) || Percent(fallback.Load)));
            Check("GPU range", Missing(device.Load) || Percent(device.Load));
            Check("VRAM bounds", Missing(device.TotalMiB) || (Rate(device.UsedMiB) && device.UsedMiB <= device.TotalMiB));
            double temp = Thermal.Read();
            Check("optional CPU temperature", Missing(temp) || (temp >= -20 && temp <= 130));
            Console.WriteLine("Readings present  GPU {0}, Windows engines {1}, CPU temperature {2}, network {3}, disk {4}",
                !Missing(device.Load), !Missing(fallback.Load), !Missing(temp), !Missing(s.NetDown), !Missing(s.DiskRead));
            processes.Dispose();
            system.Dispose();
            gpu.Dispose();
            bool closed = false;
            try { processes.Read(); } catch (ObjectDisposedException) { closed = true; }
            Check("closed process reader", closed);
            closed = false;
            try { system.Read(); } catch (ObjectDisposedException) { closed = true; }
            Check("closed system reader", closed);
            Check("closed GPU reader", Missing(gpu.Read().Load));
        }
    }

    public static int Main()
    {
        Sensors();
        Live();
        Console.WriteLine("Sensor checks passed {0} of {1}", checks - failed, checks);
        return failed == 0 ? 0 : 1;
    }
}
