using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Billy
{
    public sealed class ProcessRow
    {
        public string Name;
        public int Pid, Parent;
        public long Started;
        public bool Window, Hung;
        public double Cpu, MiB, ReadBps, WriteBps, Gpu = double.NaN;
    }

    public sealed class ProcessSample
    {
        public int Count, ThreadCount, HandleCount;
        public ProcessRow[] Rows = new ProcessRow[0];
    }

    // One system snapshot per interval. No process handles or administrator rights required.
    public sealed class ProcessReader : IDisposable
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer,
            int capacity, out int length);

        private const int ProcessInformation = 5;
        private const int SizeMismatch = unchecked((int)0xC0000004);
        private const int TooSmall = unchecked((int)0xC0000023);
        private const int MaxCapacity = 128 * 1024 * 1024;
        // Offsets in the x64 SYSTEM_PROCESS_INFORMATION fixed header, before the thread array.
        private const int Next = 0, Threads = 4, Created = 32, User = 40, Kernel = 48,
            NameBytes = 56, NamePtr = 64, ProcessId = 80, ParentId = 88, Handles = 96, WorkingSet = 144,
            ReadBytes = 232, WriteBytes = 240, HeaderSize = 256;

        private struct Counters
        {
            public long Started, CpuTicks, Reads, Writes;
            public string Name;
        }

        private readonly object gate = new object();
        private readonly int processors = SystemReader.ProcessorCount;
        private Dictionary<int, Counters> previous = new Dictionary<int, Counters>(512);
        private Dictionary<int, Counters> current = new Dictionary<int, Counters>(512);
        private readonly List<ProcessRow> rows = new List<ProcessRow>(512);
        private long lastTime;
        private IntPtr buffer;
        private int capacity;
        private bool disposed;

        private void Reserve(int bytes)
        {
            if (bytes > MaxCapacity) throw new InvalidOperationException("Process snapshot too large.");
            IntPtr next = Marshal.AllocHGlobal(bytes);
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            buffer = next;
            capacity = bytes;
        }

        // Treat process names as display text. Suppress control characters, including
        // Unicode directional overrides that could disguise an executable suffix.
        internal static string Clean(string name)
        {
            char[] chars = null;
            for (int i = 0; i < name.Length; i++)
            {
                UnicodeCategory category = Char.GetUnicodeCategory(name[i]);
                if (category == UnicodeCategory.Surrogate && Char.IsSurrogatePair(name, i)) { i++; continue; }
                if (category != UnicodeCategory.Format && category != UnicodeCategory.Control &&
                    category != UnicodeCategory.LineSeparator && category != UnicodeCategory.ParagraphSeparator &&
                    category != UnicodeCategory.Surrogate) continue;
                if (chars == null) chars = name.ToCharArray();
                chars[i] = '\uFFFD';
            }
            return chars != null ? new string(chars) : name;
        }

        internal static string DisplayName(string name, int pid)
        {
            if (String.IsNullOrWhiteSpace(name)) return "PID " + pid;
            name = Clean(name);
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Length > 4
                ? name.Substring(0, name.Length - 4) : name;
        }

        private static string ImageName(IntPtr entry, int size, int pid)
        {
            int bytes = (ushort)Marshal.ReadInt16(entry, NameBytes);
            IntPtr ptr = Marshal.ReadIntPtr(entry, NamePtr);
            long delta = ptr.ToInt64() - entry.ToInt64();
            if (bytes == 0 || bytes > 1024 || bytes % 2 != 0 || delta < HeaderSize || delta > size - bytes)
                return "PID " + pid;
            return DisplayName(Marshal.PtrToStringUni(ptr, bytes / 2), pid);
        }

        internal static double Rate(long value, long prior, double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds) || prior < 0 || value < prior) return double.NaN;
            return (value - prior) / seconds;
        }

        internal static bool SameProcess(long started, long previousStart)
        {
            return started > 0 && started == previousStart;
        }

        public ProcessSample Read()
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("ProcessReader");
                if (IntPtr.Size != 8) throw new PlatformNotSupportedException("Use a 64 bit build.");
                if (capacity == 0) Reserve(1024 * 1024);
                int length;
                long stamp;
                while (true)
                {
                    long began = Stopwatch.GetTimestamp();
                    int status = NtQuerySystemInformation(ProcessInformation, buffer, capacity, out length);
                    stamp = began + (Stopwatch.GetTimestamp() - began) / 2;
                    if (status == 0) break;
                    if (status != SizeMismatch && status != TooSmall)
                        throw new InvalidOperationException("Process snapshot returned 0x" + status.ToString("X8"));
                    Reserve(Math.Max(capacity * 2, checked(length + 256 * 1024)));
                }

                double elapsed = (stamp - lastTime) / (double)Stopwatch.Frequency;
                current.Clear();
                rows.Clear();
                ProcessSample result = new ProcessSample();
                if (length < HeaderSize || length > capacity)
                    throw new InvalidOperationException("Invalid process snapshot length.");
                for (int pos = 0; ; )
                {
                    if (length - pos < HeaderSize)
                        throw new InvalidOperationException("Truncated process snapshot.");
                    IntPtr entry = IntPtr.Add(buffer, pos);
                    int next = Marshal.ReadInt32(entry, Next);
                    int size = next == 0 ? length - pos : next;
                    if (size < HeaderSize || size > length - pos)
                        throw new InvalidOperationException("Invalid process record size.");
                    int pid = Marshal.ReadInt32(entry, ProcessId);
                    if (pid != 0) // Exclude the idle process.
                    {
                        result.ThreadCount += Marshal.ReadInt32(entry, Threads);
                        result.HandleCount += Marshal.ReadInt32(entry, Handles);
                        Counters c = new Counters();
                        c.Started = Marshal.ReadInt64(entry, Created);
                        c.CpuTicks = Marshal.ReadInt64(entry, User) + Marshal.ReadInt64(entry, Kernel);
                        c.Reads = Marshal.ReadInt64(entry, ReadBytes);
                        c.Writes = Marshal.ReadInt64(entry, WriteBytes);
                        Counters old;
                        bool same = previous.TryGetValue(pid, out old) && SameProcess(c.Started, old.Started);
                        c.Name = same ? old.Name : ImageName(entry, size, pid);
                        current[pid] = c;
                        ProcessRow row = new ProcessRow();
                        row.Pid = pid;
                        row.Name = c.Name;
                        row.Started = c.Started;
                        row.Parent = Marshal.ReadInt32(entry, ParentId);
                        row.MiB = Marshal.ReadInt64(entry, WorkingSet) / 1048576.0;
                        row.Cpu = row.ReadBps = row.WriteBps = double.NaN;
                        if (same && elapsed > 0)
                        {
                            // CPU counters are in 100 ns units on all logical processors.
                            row.Cpu = Math.Min(100.0, Rate(c.CpuTicks, old.CpuTicks, elapsed)
                                / (100000.0 * processors));
                            row.ReadBps = Rate(c.Reads, old.Reads, elapsed);
                            row.WriteBps = Rate(c.Writes, old.Writes, elapsed);
                        }
                        rows.Add(row);
                    }
                    if (next == 0) break;
                    pos += next;
                }
                result.Rows = rows.ToArray();
                result.Count = rows.Count;
                var swap = previous;
                previous = current;
                current = swap;
                lastTime = stamp;
                return result;
            }
        }

        ~ProcessReader()
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                disposed = true;
                GC.SuppressFinalize(this);
            }
        }
    }
}
