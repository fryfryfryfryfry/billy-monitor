using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Billy
{
    public sealed class SystemSample
    {
        public double Cpu = double.NaN, ClockMHz = double.NaN;
        public double UsedMiB = double.NaN, TotalMiB = double.NaN;
        public double DiskRead = double.NaN, DiskWrite = double.NaN, DiskBusy = double.NaN;
        public double NetDown = double.NaN, NetUp = double.NaN, Uptime = double.NaN;
        public double[] Threads = new double[0];
        public string Adapter = "";
    }

    // Read from a single sampler thread. Rates require two observations.
    public sealed class SystemReader : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint Length, Load;
            public ulong Total, Available, PageFile, PageAvailable, Virtual, VirtualAvailable, Extended;
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus ms);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessorTimes
        {
            public long Idle, Kernel, User, Dpc, Interrupt;
            public uint InterruptCount;
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int kind, [Out] ProcessorTimes[] data, int bytes, out int returned);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern uint GetActiveProcessorCount(ushort group);

        static int CountProcessors()
        {
            uint count = GetActiveProcessorCount(ushort.MaxValue);
            return count > 0 && count <= 4096 ? (int)count : Environment.ProcessorCount;
        }

        public static readonly int ProcessorCount = CountProcessors();
        ProcessorTimes[] current = new ProcessorTimes[ProcessorCount];
        ProcessorTimes[] previous;
        ProcessorTimes lastTotal;
        bool haveTotal;
        readonly int cpuSize = Marshal.SizeOf(typeof(ProcessorTimes));

        static double Percent(double value)
        {
            return Math.Min(100, Math.Max(0, value));
        }

        static double Utilization(ProcessorTimes now, ProcessorTimes old)
        {
            // Kernel time contains idle time. Both are in units of 100 ns.
            long idle = now.Idle - old.Idle;
            long total = (now.Kernel - old.Kernel) + (now.User - old.User);
            if (idle < 0 || total <= 0) return double.NaN;
            return Percent(100.0 * (total - idle) / total);
        }

        void ReadCpu(SystemSample s)
        {
            ProcessorTimes total = new ProcessorTimes();
            if (GetSystemTimes(out total.Idle, out total.Kernel, out total.User))
            {
                if (haveTotal) s.Cpu = Utilization(total, lastTotal);
                lastTotal = total;
                haveTotal = true;
            }
            else haveTotal = false;

            int bytes = current.Length * cpuSize, returned;
            s.Threads = new double[current.Length];
            int status = NtQuerySystemInformation(8, current, bytes, out returned);
            bool valid = status == 0 && returned == bytes;
            for (int i = 0; i < current.Length; i++)
                s.Threads[i] = valid && previous != null ? Utilization(current[i], previous[i]) : double.NaN;
            if (!valid) { previous = null; return; }
            ProcessorTimes[] swap = previous;
            previous = current;
            current = swap ?? new ProcessorTimes[s.Threads.Length];
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InterfaceRow
        {
            public ulong Luid;
            public uint Index;
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Alias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Description;
            public uint AddressLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Address;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] PermanentAddress;
            public uint Mtu, Type, Tunnel, Media, PhysicalMedia, Access, Direction;
            public byte Flags;
            public uint OperStatus, AdminStatus, MediaStatus;
            public Guid NetworkGuid;
            public uint ConnectionType;
            public ulong TxSpeed, RxSpeed;
            public ulong InOctets, InUcast, InOther, InDiscards, InErrors, InUnknown, InUni, InMulti, InBroad;
            public ulong OutOctets, OutUcast, OutOther, OutDiscards, OutErrors, OutUni, OutMulti, OutBroad, Queue;
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("iphlpapi.dll")]
        static extern uint GetIfTable2(out IntPtr table);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("iphlpapi.dll")]
        static extern void FreeMibTable(IntPtr table);
        readonly int rowSize = Marshal.SizeOf(typeof(InterfaceRow));
        struct NetworkCounters
        {
            public ulong Received, Sent;
            public Guid Network;
        }
        Dictionary<ulong, NetworkCounters> interfaces = new Dictionary<ulong, NetworkCounters>();
        long lastNetworkTick;

        void ReadNetwork(SystemSample s)
        {
            IntPtr table;
            if (GetIfTable2(out table) != 0 || table == IntPtr.Zero) { interfaces.Clear(); return; }
            try
            {
                long tick = Stopwatch.GetTimestamp();
                double seconds = (tick - lastNetworkTick) / (double)Stopwatch.Frequency;
                var active = new Dictionary<ulong, NetworkCounters>();
                var names = new List<string>();
                double down = 0, up = 0;
                bool valid = seconds > 0;
                int count = Marshal.ReadInt32(table);
                if (count < 0 || count > 65536) { interfaces.Clear(); return; }
                // The first MIB_IF_ROW2 is aligned on an eight byte boundary on x64.
                for (int i = 0; i < count; i++)
                {
                    IntPtr ptr = IntPtr.Add(table, 8 + i * rowSize);
                    InterfaceRow row = (InterfaceRow)Marshal.PtrToStructure(ptr, typeof(InterfaceRow));
                    // Include up hardware interfaces only. Filter drivers, loopback
                    // and tunnel adapters can duplicate traffic from a physical link.
                    if (!Physical(row.Flags, row.OperStatus, row.Type)) continue;
                    active[row.Luid] = new NetworkCounters {
                        Received = row.InOctets, Sent = row.OutOctets, Network = row.NetworkGuid };
                    if (names.Count < 4) names.Add(row.Alias);
                    NetworkCounters old;
                    if (!interfaces.TryGetValue(row.Luid, out old) || row.NetworkGuid != old.Network ||
                        row.InOctets < old.Received || row.OutOctets < old.Sent) { valid = false; continue; }
                    down += row.InOctets - old.Received;
                    up += row.OutOctets - old.Sent;
                }
                s.Adapter = names.Count == 0 ? "No physical link" : active.Count > names.Count ?
                    active.Count + " physical links" : string.Join(" + ", names);
                if (valid && active.Count > 0 && active.Count == interfaces.Count)
                {
                    s.NetDown = down / seconds;
                    s.NetUp = up / seconds;
                }
                interfaces = active;
                lastNetworkTick = tick;
            }
            finally { FreeMibTable(table); }
        }

        internal static bool Physical(byte flags, uint status, uint type)
        {
            return (flags & 3) == 1 && status == 1 && type != 24 && type != 131;
        }

        readonly string systemDrive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
        readonly double baseMHz = double.NaN;
        readonly PdhQuery counters = new PdhQuery();
        readonly IntPtr diskRead, diskWrite, diskIdle, performance, groupCpu, groupTotal;
        bool disposed;

        double SystemDiskBusy()
        {
            // The _Total idle counter can include empty card readers. Match the
            // physical disk holding Windows, or leave it unavailable if ambiguous.
            double busy = double.NaN;
            int matches = 0;
            PdhQuery.Visit(diskIdle, delegate(string name, double value)
            {
                foreach (string part in name.Split(' '))
                    if (string.Equals(part, systemDrive, StringComparison.OrdinalIgnoreCase))
                    {
                        matches++;
                        busy = Percent(100.0 - value);
                    }
            });
            return matches == 1 ? busy : double.NaN;
        }

        internal static void GroupReading(SortedDictionary<long, double> readings, string name, double value)
        {
            string[] parts = name.Split(',');
            ushort node, cpu;
            if (parts.Length == 2 && ushort.TryParse(parts[0], out node) && ushort.TryParse(parts[1], out cpu))
                readings[((long)node << 16) + cpu] = Percent(value);
        }

        void ReadGroups(SystemSample s)
        {
            // GetSystemTimes only reports the calling thread's processor group
            // above 64 logical processors. Use all nodes' Windows counters here.
            s.Cpu = Percent(PdhQuery.Value(groupTotal));
            var readings = new SortedDictionary<long, double>();
            PdhQuery.Visit(groupCpu, delegate(string name, double value) { GroupReading(readings, name, value); });
            if (readings.Count == ProcessorCount) readings.Values.CopyTo(s.Threads, 0);
        }

        public SystemReader()
        {
            try
            {
                object mhz = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", null);
                if (mhz is int && (int)mhz > 0) baseMHz = (int)mhz;
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            diskRead = counters.Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
            diskWrite = counters.Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
            diskIdle = counters.Add(@"\PhysicalDisk(*)\% Idle Time");
            performance = counters.Add(@"\Processor Information(_Total)\% Processor Performance");
            if (ProcessorCount > 64)
            {
                groupTotal = counters.Add(@"\Processor Information(_Total)\% Processor Time");
                groupCpu = counters.Add(@"\Processor Information(*)\% Processor Time");
            }
        }

        public SystemSample Read()
        {
            if (disposed) throw new ObjectDisposedException("SystemReader");
            var s = new SystemSample();
            s.Uptime = GetTickCount64() / 1000.0;
            var ms = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (GlobalMemoryStatusEx(ref ms) && ms.Total > 0 && ms.Available <= ms.Total)
            {
                s.TotalMiB = ms.Total / 1048576.0;
                s.UsedMiB = (ms.Total - ms.Available) / 1048576.0;
            }
            if (ProcessorCount <= 64) ReadCpu(s);
            else
            {
                s.Threads = new double[ProcessorCount];
                for (int i = 0; i < s.Threads.Length; i++) s.Threads[i] = double.NaN;
            }
            ReadNetwork(s);
            if (counters.Collect())
            {
                if (ProcessorCount > 64) ReadGroups(s);
                s.DiskRead = PdhQuery.Value(diskRead);
                s.DiskWrite = PdhQuery.Value(diskWrite);
                s.DiskBusy = SystemDiskBusy();
                // Performance as a percentage of nominal clock can exceed 100 during boost.
                s.ClockMHz = PdhQuery.Value(performance) * baseMHz / 100.0;
            }
            return s;
        }

        public void Dispose()
        {
            disposed = true;
            counters.Dispose();
        }
    }

    // Owns a local Windows Performance Data Helper query and all its counters.
    internal sealed class PdhQuery : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue
        {
            public uint Status;
            public double Value;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct CounterItem
        {
            public IntPtr Name;
            public CounterValue Data;
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue data);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        const uint AsDouble = 0x200, NoCap100 = 0x8000, MoreData = 0x800007D2;
        static readonly int ItemSize = Marshal.SizeOf(typeof(CounterItem));
        IntPtr query;
        bool primed;

        internal PdhQuery()
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) query = IntPtr.Zero;
        }

        internal IntPtr Add(string path)
        {
            IntPtr counter;
            return query != IntPtr.Zero && PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) == 0
                ? counter : IntPtr.Zero;
        }

        internal bool Collect()
        {
            bool ready = primed;
            primed = query != IntPtr.Zero && PdhCollectQueryData(query) == 0;
            return ready && primed;
        }

        static bool Valid(CounterValue data)
        {
            return data.Status <= 1 && data.Value >= 0 && !double.IsInfinity(data.Value);
        }

        internal static double Value(IntPtr counter)
        {
            CounterValue data;
            if (counter == IntPtr.Zero ||
                PdhGetFormattedCounterValue(counter, AsDouble | NoCap100, IntPtr.Zero, out data) != 0 ||
                !Valid(data)) return double.NaN;
            return data.Value;
        }

        internal static void Visit(IntPtr counter, Action<string, double> accept)
        {
            // A changing instance list can invalidate the requested size. Drop that
            // sample and try on the next tick, rather than growing without a bound.
            uint bytes = 0, count;
            if (counter == IntPtr.Zero ||
                PdhGetFormattedCounterArray(counter, AsDouble, ref bytes, out count, IntPtr.Zero) != MoreData ||
                bytes == 0 || bytes > 8 * 1024 * 1024) return;
            uint capacity = bytes;
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (PdhGetFormattedCounterArray(counter, AsDouble, ref bytes, out count, buffer) != 0 ||
                    bytes > capacity || count > bytes / ItemSize) return;
                for (int i = 0; i < count; i++)
                {
                    IntPtr ptr = IntPtr.Add(buffer, i * ItemSize);
                    CounterItem item = (CounterItem)Marshal.PtrToStructure(ptr, typeof(CounterItem));
                    if (!Valid(item.Data) || item.Name == IntPtr.Zero) continue;
                    long offset = item.Name.ToInt64() - buffer.ToInt64();
                    if (offset < count * ItemSize || offset >= bytes || offset % 2 != 0) continue;
                    int max = Math.Min(512, ((int)bytes - (int)offset) / 2);
                    int n = 0;
                    while (n < max && Marshal.ReadInt16(item.Name, n * 2) != 0) n++;
                    if (n > 0 && n < max) accept(Marshal.PtrToStringUni(item.Name, n), item.Data.Value);
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; }
            GC.SuppressFinalize(this);
        }

        ~PdhQuery() { if (query != IntPtr.Zero) PdhCloseQuery(query); }
    }
}
