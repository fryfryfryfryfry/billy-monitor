using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Billy
{
    // The display thread owns the adapter. The UI thread only selects a display
    // and acknowledges the outstanding request after its paint has finished.
    internal sealed class FrameClock : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Display
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            public uint Adapter, LuidLow;
            public int LuidHigh;
            public uint Source;
        }
        // D3DKMT_WAITFORVERTICALBLANKEVENT. Device is optional.
        [StructLayout(LayoutKind.Sequential)]
        struct Blank
        {
            public uint Adapter, Device, Source;
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref Display display);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern int D3DKMTWaitForVerticalBlankEvent(ref Blank wait);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern int D3DKMTCloseAdapter(ref uint adapter);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll", ExactSpelling = true)]
        static extern int DwmFlush();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern IntPtr CreateDCW(string driver, string device, string output, IntPtr mode);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern int GetDeviceCaps(IntPtr dc, int index);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern bool DeleteDC(IntPtr dc);

        static int RefreshRate(string name)
        {
            IntPtr dc = CreateDCW("DISPLAY", name, null, IntPtr.Zero);
            if (dc == IntPtr.Zero)
                return 60;
            try
            {
                int hz = GetDeviceCaps(dc, 116); // VREFRESH
                return hz > 1 && hz <= 1000 ? hz : 60;
            }
            finally
            {
                DeleteDC(dc);
            }
        }
        static void Close(ref Blank wait)
        {
            if (wait.Adapter == 0)
                return;
            uint adapter = wait.Adapter;
            wait.Adapter = 0;
            D3DKMTCloseAdapter(ref adapter);
        }
        // A successful vertical blank already sets the cadence. Only the
        // software fallback needs a delay. Round to the nearest millisecond.
        internal static int FallbackDelay(int hz, double elapsed)
        {
            if (hz < 2 || hz > 1000) hz = 60;
            return Math.Max(1, (int)Math.Round(1000.0 / hz - Math.Max(0, elapsed)));
        }
        readonly object gate = new object();
        readonly Thread thread;
        readonly Action post;
        string device;
        bool remote, pending, disposed;
        int generation;
        long waitingSince;

        internal FrameClock(Action post)
        {
            this.post = post;
            thread = new Thread(Run) { IsBackground = true, Name = "Display refresh" };
            thread.Start();
        }
        internal void Select(string name, bool terminal, bool reset)
        {
            lock (gate)
            {
                if (disposed || (!reset && name == device && terminal == remote))
                    return;
                device = name;
                remote = terminal;
                generation++;
                Monitor.Pulse(gate);
            }
        }
        internal void Painted()
        {
            lock (gate)
            {
                pending = false;
                Monitor.Pulse(gate);
            }
        }
        // A sleeping display can stall a native call. The existing UI heartbeat
        // can still request a frame without launching another waiting thread.
        internal void CheckWait()
        {
            int current;
            lock (gate)
            {
                if (disposed || pending || device == null || waitingSince == 0 ||
                    Stopwatch.GetTimestamp() - waitingSince <= Stopwatch.Frequency / 2)
                    return;
                pending = true;
                current = generation;
            }
            Request(current);
        }
        void Request(int current)
        {
            try
            {
                post();
            }
            catch (InvalidOperationException)
            {
                // The form can lose its window handle during shutdown.
                lock (gate)
                {
                    pending = false;
                    if (current == generation)
                    {
                        device = null;
                        generation++;
                    }
                    Monitor.Pulse(gate);
                }
            }
        }
        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                Monitor.Pulse(gate);
            }
            // The UI never waits indefinitely for a driver or the compositor.
            thread.Join(80);
        }
        void Run()
        {
            var wait = new Blank();
            int seen = -1, hz = 60, immediate = 0;
            long retry = 0, last = 0;
            bool composite = true;
            try
            {
                while (true)
                {
                    string name;
                    bool terminal;
                    int current;
                    lock (gate)
                    {
                        while (!disposed && seen == generation && (device == null || pending))
                            Monitor.Wait(gate);
                        if (disposed)
                            return;
                        current = generation;
                        name = device;
                        terminal = remote;
                    }
                    if (seen != current)
                    {
                        Close(ref wait);
                        seen = current;
                        retry = last = 0;
                        immediate = 0;
                        composite = true;
                        continue;
                    }
                    long start = Stopwatch.GetTimestamp();
                    if (wait.Adapter == 0 && start >= retry)
                    {
                        retry = start + 5 * Stopwatch.Frequency;
                        composite = true;
                        if (!terminal && name.Length > 0 && name.Length < 32)
                        {
                            var d = new Display { Name = name };
                            try
                            {
                                if (D3DKMTOpenAdapterFromGdiDisplayName(ref d) == 0)
                                {
                                    wait.Adapter = d.Adapter;
                                    wait.Source = d.Source;
                                }
                            }
                            catch (EntryPointNotFoundException)
                            {
                            }
                        }
                        if (wait.Adapter == 0)
                            hz = RefreshRate(name);
                    }
                    lock (gate)
                    {
                        if (disposed || current != generation || pending)
                            continue;
                        waitingSince = Stopwatch.GetTimestamp();
                    }
                    bool synced = false;
                    if (wait.Adapter != 0)
                    {
                        try
                        {
                            synced = D3DKMTWaitForVerticalBlankEvent(ref wait) == 0;
                        }
                        catch (EntryPointNotFoundException)
                        {
                        }
                        if (!synced)
                        {
                            Close(ref wait);
                            hz = RefreshRate(name);
                            retry = Stopwatch.GetTimestamp() + 5 * Stopwatch.Frequency;
                        }
                    }
                    if (!synced && composite)
                    {
                        try
                        {
                            synced = composite = DwmFlush() == 0;
                        }
                        catch (EntryPointNotFoundException)
                        {
                            composite = false;
                        }
                        catch (DllNotFoundException)
                        {
                            composite = false;
                        }
                    }
                    long now = Stopwatch.GetTimestamp();
                    lock (gate)
                    {
                        waitingSince = 0;
                        if (disposed || current != generation || pending)
                            continue;
                    }
                    // Some virtual drivers and compositors report success without
                    // waiting. Do not run at the speed of the message pump.
                    if (synced && now - start < Stopwatch.Frequency / 2000)
                        immediate++;
                    else
                        immediate = 0;
                    if (immediate >= 3)
                    {
                        if (wait.Adapter != 0)
                        {
                            Close(ref wait);
                            hz = RefreshRate(name);
                        }
                        else
                            composite = false;
                        synced = false;
                        immediate = 0;
                        retry = now + 5 * Stopwatch.Frequency;
                    }
                    lock (gate)
                    {
                        if (disposed || current != generation || pending)
                            continue;
                        if (!synced)
                        {
                            double elapsed = (now - (last == 0 ? start : last)) * 1000.0 / Stopwatch.Frequency;
                            int ms = FallbackDelay(hz, elapsed);
                            if (Monitor.Wait(gate, ms) || disposed || current != generation)
                                continue;
                        }
                        pending = true;
                        last = Stopwatch.GetTimestamp();
                    }
                    Request(current);
                }
            }
            finally
            {
                Close(ref wait);
                lock (gate)
                {
                    disposed = true;
                }
            }
        }
    }
}
