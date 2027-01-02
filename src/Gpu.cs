using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Billy
{
    public sealed class GpuSample
    {
        public string Name = "No GPU readings";
        public bool EngineOnly;
        // The busiest engine each process is using, by process ID. Null until Windows has two readings.
        public Dictionary<int, double> Shares;
        public double Load = double.NaN, Temperature = double.NaN, Power = double.NaN,
            PowerLimit = double.NaN, UsedMiB = double.NaN, TotalMiB = double.NaN,
            FreeMiB = double.NaN, ReservedMiB = double.NaN,
            Fan = double.NaN, ClockMHz = double.NaN, MemClockMHz = double.NaN,
            Encoder = double.NaN, Decoder = double.NaN;
    }

    // Use NVML device zero if available. Otherwise measure Windows GPU engines.
    // Keep one provider per sampler to avoid mixing different metrics in one trace.
    public sealed class GpuReader : IDisposable
    {
        const string Library = "nvml.dll";
        const uint GraphicsClock = 0, MemoryClock = 2, GpuSensor = 0;
        const double MiB = 1048576.0;
        readonly object gate = new object();
        bool initialized, disposed, selected;
        WindowsEngines windows;
        bool memoryV2 = true;
        IntPtr device;
        string name = "NVIDIA GPU";
        DateTime nextAttempt;

        [StructLayout(LayoutKind.Sequential)]
        struct Utilization { public uint Gpu, Memory; }

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryInfo { public uint Version; public ulong Total, Reserved, Free, Used; }
        static readonly uint MemoryVersion = (2u << 24) | (uint)Marshal.SizeOf(typeof(MemoryInfo));

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlInit_v2();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlShutdown();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true, CharSet = CharSet.Ansi)]
        static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization usage);
        [StructLayout(LayoutKind.Sequential)]
        struct LegacyMemoryInfo { public ulong Total, Free, Used; }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out LegacyMemoryInfo memory);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr device, ref MemoryInfo memory);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint degreesC);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetPowerManagementLimit(IntPtr device, out uint milliwatts);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint speed);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clock, out uint mhz);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetEncoderUtilization(IntPtr device, out uint usage, out uint periodUs);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        static extern int nvmlDeviceGetDecoderUtilization(IntPtr device, out uint usage, out uint periodUs);

        bool Connect()
        {
            if (initialized) return true;
            if (DateTime.UtcNow < nextAttempt) return false;
            nextAttempt = DateTime.UtcNow.AddSeconds(10);
            if (!File.Exists(Path.Combine(Environment.SystemDirectory, Library)) || nvmlInit_v2() != 0) return false;
            initialized = true;
            if (nvmlDeviceGetHandleByIndex_v2(0, out device) != 0 || device == IntPtr.Zero)
            {
                Disconnect();
                return false;
            }
            name = "NVIDIA GPU";
            var buffer = new StringBuilder(128);
            if (nvmlDeviceGetName(device, buffer, (uint)buffer.Capacity) == 0 && buffer.Length > 0)
                name = buffer.ToString();
            return true;
        }

        void Disconnect()
        {
            if (!initialized) return;
            initialized = false;
            device = IntPtr.Zero;
            try { nvmlShutdown(); }
            catch (EntryPointNotFoundException) { }
        }

        void ReadMemory(GpuSample sample)
        {
            var mem = new MemoryInfo { Version = MemoryVersion };
            if (memoryV2)
            {
                try
                {
                    if (nvmlDeviceGetMemoryInfo_v2(device, ref mem) != 0) return;
                }
                catch (EntryPointNotFoundException) { memoryV2 = false; }
            }
            if (!memoryV2)
            {
                LegacyMemoryInfo legacy;
                if (nvmlDeviceGetMemoryInfo(device, out legacy) != 0) return;
                mem.Total = legacy.Total;
                mem.Used = legacy.Used;
                mem.Free = legacy.Free;
            }
            if (mem.Total == 0 || mem.Total == ulong.MaxValue || mem.Used > mem.Total ||
                mem.Free > mem.Total || mem.Reserved > mem.Total) return;
            sample.TotalMiB = mem.Total / MiB;
            sample.UsedMiB = mem.Used / MiB;
            sample.FreeMiB = mem.Free / MiB;
            if (memoryV2) sample.ReservedMiB = mem.Reserved / MiB;
        }

        GpuSample ReadDevice()
        {
            var sample = new GpuSample { Name = name };
            Utilization usage;
            uint v, period;
            if (nvmlDeviceGetUtilizationRates(device, out usage) == 0 && usage.Gpu <= 100)
                sample.Load = usage.Gpu;
            ReadMemory(sample);
            if (nvmlDeviceGetTemperature(device, GpuSensor, out v) == 0 && v <= 150) sample.Temperature = v;
            if (nvmlDeviceGetPowerUsage(device, out v) == 0) sample.Power = v / 1000.0;
            if (nvmlDeviceGetPowerManagementLimit(device, out v) == 0 && v > 0) sample.PowerLimit = v / 1000.0;
            if (nvmlDeviceGetFanSpeed(device, out v) == 0) sample.Fan = v;
            if (nvmlDeviceGetClockInfo(device, GraphicsClock, out v) == 0) sample.ClockMHz = v;
            if (nvmlDeviceGetClockInfo(device, MemoryClock, out v) == 0) sample.MemClockMHz = v;
            if (nvmlDeviceGetEncoderUtilization(device, out v, out period) == 0 && v <= 100) sample.Encoder = v;
            if (nvmlDeviceGetDecoderUtilization(device, out v, out period) == 0 && v <= 100) sample.Decoder = v;
            return sample;
        }

        public GpuSample Read()
        {
            lock (gate)
            {
                if (disposed) return new GpuSample();
                if (windows != null) return windows.Read();
                try
                {
                    if (Connect())
                    {
                        var sample = ReadDevice();
                        if (!double.IsNaN(sample.Load) || !double.IsNaN(sample.TotalMiB) ||
                            !double.IsNaN(sample.Temperature))
                        {
                            selected = true;
                            return sample;
                        }
                    }
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                catch (BadImageFormatException) { }
                Disconnect();
                // A driver restart can invalidate an NVML handle. Retry on a later tick.
                if (selected) return new GpuSample { Name = name };
                windows = new WindowsEngines();
                return windows.Read();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Disconnect();
                if (windows != null) windows.Dispose();
            }
        }
    }

    // Windows reports one counter per process per engine. Group by adapter LUID,
    // physical device and engine before taking the maximum. Never add independent
    // engines together: their activity can overlap.
    internal sealed class WindowsEngines : IDisposable
    {
        readonly PdhQuery counters = new PdhQuery();
        readonly IntPtr engines;
        internal Dictionary<int, double> Shares;

        internal WindowsEngines()
        {
            engines = counters.Add(@"\GPU Engine(*)\Utilization Percentage");
        }

        internal static void Accumulate(Dictionary<string, double> totals, string instance, double busy)
        {
            if (!(busy >= 0 && busy <= 100) || string.IsNullOrEmpty(instance)) return;
            int first = instance.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
            int engine = instance.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
            if (first < 0 || engine <= first) return;
            int suffix = instance.IndexOf('#', engine);
            string key = suffix < 0 ? instance.Substring(first) : instance.Substring(first, suffix - first);
            double previous;
            totals.TryGetValue(key, out previous);
            totals[key] = Math.Min(100, previous + busy);
        }

        internal static void Share(Dictionary<int, double> shares, string instance, double busy)
        {
            int end = instance.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase), pid;
            if (!(busy >= 0 && busy <= 100) || end < 5 || !instance.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(instance.Substring(4, end - 4), out pid)) return;
            double previous;
            shares.TryGetValue(pid, out previous);
            shares[pid] = Math.Max(previous, busy);
        }

        internal static GpuSample Summarize(Dictionary<string, double> totals)
        {
            var sample = new GpuSample { EngineOnly = true };
            foreach (var pair in totals)
            {
                if (double.IsNaN(sample.Load) || pair.Value > sample.Load) sample.Load = pair.Value;
                if (pair.Key.EndsWith("_engtype_VideoEncode", StringComparison.OrdinalIgnoreCase) &&
                    (double.IsNaN(sample.Encoder) || pair.Value > sample.Encoder)) sample.Encoder = pair.Value;
                if (pair.Key.EndsWith("_engtype_VideoDecode", StringComparison.OrdinalIgnoreCase) &&
                    (double.IsNaN(sample.Decoder) || pair.Value > sample.Decoder)) sample.Decoder = pair.Value;
            }
            if (!double.IsNaN(sample.Load)) sample.Name = "Windows · busiest engine";
            return sample;
        }

        internal GpuSample Read()
        {
            var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Shares = null;
            if (counters.Collect())
            {
                Shares = new Dictionary<int, double>();
                PdhQuery.Visit(engines, delegate(string instance, double busy) { Accumulate(totals, instance, busy); Share(Shares, instance, busy); });
            }
            var sample = Summarize(totals);
            sample.Shares = Shares;
            return sample;
        }

        public void Dispose() { counters.Dispose(); }
    }
}
