using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

namespace Billy
{
    internal class Snapshot
    {
        public GpuSample gpu = new GpuSample();
        public SystemSample sys = new SystemSample();
        public ProcessSample procs = new ProcessSample { Rows = new ProcessRow[0] };
        public double Free = double.NaN, Capacity = double.NaN;
        public double CpuTemp = double.NaN;
        public DateTime time;
        public static readonly string drive = Path.GetPathRoot(Environment.SystemDirectory);
        public static readonly string cpu = CpuName();
        static string CpuName()
        {
            try
            {
                string name =
                    (string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                        "ProcessorNameString", null);
                return System.Text.RegularExpressions.Regex.Replace(name.Trim(), @"\s+\d+-Core Processor$", "")
                    .Replace("(R)", "")
                    .Replace("(TM)", "");
            }
            catch
            {
                return "Processor";
            }
        }
    }
    internal sealed class Sampler : IDisposable
    {
        readonly GpuReader gpu = new GpuReader();
        readonly ProcessReader proc = new ProcessReader();
        readonly SystemReader sys = new SystemReader();
        readonly DriveInfo drive = new DriveInfo(Snapshot.drive);
        WindowsEngines engines;
        // Window states and graphics use per process are read only while a process table is showing.
        public Snapshot Next(bool includeGpu = true, bool table = false)
        {
            Snapshot v = new Snapshot();
            try
            {
                v.sys = sys.Read();
            }
            catch (Exception)
            {
            }
            try
            {
                v.CpuTemp = Thermal.Read();
            }
            catch (Exception)
            {
            }
            try
            {
                if (includeGpu)
                    v.gpu = gpu.Read();
            }
            catch (Exception)
            {
            }
            try
            {
                v.procs = proc.Read();
                if (table)
                    AppWindows.Mark(v.procs.Rows);
                if (table && includeGpu)
                    Attribute(v);
                else if (engines != null)
                {
                    // Start over later instead of averaging across the time nobody was looking.
                    engines.Dispose();
                    engines = null;
                }
            }
            catch (Exception)
            {
            }
            try
            {
                v.Capacity = drive.TotalSize / 1073741824.0;
                v.Free = drive.TotalFreeSpace / 1073741824.0;
            }
            catch (Exception)
            {
            }
            v.time = DateTime.Now;
            return v;
        }
        void Attribute(Snapshot v)
        {
            if (v.gpu.Shares == null && !v.gpu.EngineOnly)
            {
                engines = engines ?? new WindowsEngines();
                engines.Read();
                v.gpu.Shares = engines.Shares;
            }
            double share;
            if (v.gpu.Shares != null)
                foreach (var row in v.procs.Rows)
                    row.Gpu = v.gpu.Shares.TryGetValue(row.Pid, out share) ? share : 0;
        }
        public void Dispose()
        {
            if (engines != null)
                engines.Dispose();
            sys.Dispose();
            gpu.Dispose();
            proc.Dispose();
        }
    }
    internal class Series
    {
        readonly double[] data;
        int next;
        public int Count;
        public Series(int n)
        {
            data = new double[n];
        }
        public void Add(double value)
        {
            data[next] = value;
            next = (next + 1) % data.Length;
            Count = Math.Min(Count + 1, data.Length);
        }
        public double this[int back]
        {
            get
            {
                return back < 0 || back >= Count ? double.NaN : data[(next - 1 - back + data.Length) % data.Length];
            }
        }
        public double Max(int span)
        {
            double peak = double.NaN;
            for (int i = 0; i < Math.Min(Count, span); i++)
                if (!double.IsNaN(this[i]) && (double.IsNaN(peak) || this[i] > peak))
                    peak = this[i];
            return peak;
        }
        public double Avg(int span)
        {
            double total = 0;
            int n = 0;
            for (int i = 0; i < Math.Min(Count, span); i++)
                if (!double.IsNaN(this[i]))
                {
                    total += this[i];
                    n++;
                }
            return n == 0 ? double.NaN : total / n;
        }
    }
    internal class Data
    {
        public Snapshot now = new Snapshot();
        public Series cpu = new Series(902), gpu = new Series(902), up = new Series(902), down = new Series(902),
                      cpuHeat = new Series(902), gpuHeat = new Series(902);
        public Series[] logical;
        public Series stamps = new Series(902);
        public Dictionary<int, Series> processes = new Dictionary<int, Series>();
        public Series memory = new Series(902), disk = new Series(902), reads = new Series(902),
                      writes = new Series(902);
        public readonly Queue<ProcessRow> leaders = new Queue<ProcessRow>(902);
        public ProcessRow Leader(int back)
        {
            if (back < 0 || back >= leaders.Count)
                return null;
            return leaders.ToArray()[leaders.Count - 1 - back];
        }
        public int Back(int seconds)
        {
            int n = 0;
            for (int i = 1; i < stamps.Count; i++)
            {
                if (double.IsNaN(stamps[i]))
                    continue;
                if ((stamps[0] - stamps[i]) * 86400 > seconds + 0.2)
                    break;
                n = i;
            }
            return n;
        }
        internal int SampleCount(int back)
        {
            int count = 0;
            for (int i = 0; i <= back && i < stamps.Count; i++)
                if (!double.IsNaN(stamps[i]))
                    count++;
            return count;
        }
        void MarkGap(int slots)
        {
            // Break every line. These slots carry neither a timestamp nor a
            // value, and never count towards the number of observed samples.
            var channels = new[] { stamps, memory, disk, reads, writes, cpu, gpu, up, down, cpuHeat, gpuHeat };
            for (int i = 0; i < slots; i++)
            {
                foreach (var line in channels)
                    line.Add(double.NaN);
                foreach (var line in logical)
                    line.Add(double.NaN);
                if (leaders.Count == 902)
                    leaders.Dequeue();
                leaders.Enqueue(null);
            }
        }
        public int Interval = 1;
        public Data()
        {
            logical = new Series[SystemReader.ProcessorCount];
            for (int i = 0; i < logical.Length; i++)
                logical[i] = new Series(902);
        }
        public void Add(Snapshot v)
        {
            double elapsed = (v.time - now.time).TotalSeconds;
            if (now.time != DateTime.MinValue && (elapsed <= 0 || elapsed > Interval * 1.5))
            {
                // No rate spans sleep, a discontinuous clock, or an unobserved gap.
                v.sys.Cpu = v.sys.DiskBusy = v.sys.DiskRead = v.sys.DiskWrite = v.sys.NetUp = v.sys.NetDown =
                    double.NaN;
                if (v.gpu.EngineOnly)
                    v.gpu.Load = double.NaN;
                for (int j = 0; j < v.sys.Threads.Length; j++)
                    v.sys.Threads[j] = double.NaN;
                foreach (var row in v.procs.Rows)
                    row.Cpu = row.ReadBps = row.WriteBps = row.Gpu = double.NaN;
                processes.Clear();
                if (elapsed > 0 && elapsed <= 900)
                {
                    MarkGap(Math.Max(1, (int)Math.Round(elapsed / Interval) - 1));
                }
                else
                {
                    leaders.Clear();
                    stamps = new Series(902);
                    memory = new Series(902);
                    disk = new Series(902);
                    reads = new Series(902);
                    writes = new Series(902);
                    cpu = new Series(902);
                    gpu = new Series(902);
                    up = new Series(902);
                    down = new Series(902);
                    cpuHeat = new Series(902);
                    gpuHeat = new Series(902);
                    for (int i = 0; i < logical.Length; i++)
                        logical[i] = new Series(902);
                }
            }
            now = v;
            stamps.Add(v.time.ToOADate());
            var s = v.sys;
            memory.Add(s.TotalMiB > 0 ? 100 * s.UsedMiB / s.TotalMiB : double.NaN);
            disk.Add(s.DiskBusy);
            reads.Add(s.DiskRead);
            writes.Add(s.DiskWrite);
            ProcessRow leader = null;
            cpu.Add(s.Cpu);
            gpu.Add(v.gpu.Load);
            up.Add(s.NetUp);
            down.Add(s.NetDown);
            cpuHeat.Add(v.CpuTemp);
            gpuHeat.Add(v.gpu.Temperature);
            for (int i = 0; i < logical.Length; i++)
                logical[i].Add(i < s.Threads.Length ? s.Threads[i] : double.NaN);
            var active = new Dictionary<int, Series>(v.procs.Count);
            foreach (var row in v.procs.Rows)
            {
                if (!double.IsNaN(row.Cpu) && row.Cpu > 0 && (leader == null || row.Cpu > leader.Cpu))
                    leader = row;
                Series line;
                if (!processes.TryGetValue(row.Pid, out line) || double.IsNaN(row.Cpu))
                    line = new Series(62);
                line.Add(row.Cpu);
                active[row.Pid] = line;
            }
            processes = active;
            if (leaders.Count == 902)
                leaders.Dequeue();
            leaders.Enqueue(leader);
        }
    }
}
