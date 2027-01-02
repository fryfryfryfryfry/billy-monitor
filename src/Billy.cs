using System;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;
using Microsoft.Win32;
using System.IO;

[assembly:AssemblyTitle("Billy's Monitor")]
[assembly:AssemblyProduct("Billy's Monitor")]
[assembly:AssemblyDescription("Local resource monitor for Windows")]
[assembly:AssemblyCompany("200 IQ, LLC")]
[assembly:AssemblyVersion("2.3.1.0")]
[assembly:AssemblyFileVersion("2.3.1.0")]
[assembly:AssemblyInformationalVersion("2.3.1")]

namespace Billy
{
    internal sealed partial class MonitorForm : Form
    {
        internal const string ProductTitle = "Billy's Monitor";
        readonly Dashboard ui = new Dashboard();
        Preferences prefs
        {
            get {
                return ui.prefs;
            }
        }
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly ToolTip tip = new ToolTip { InitialDelay = 550, ReshowDelay = 200, AutoPopDelay = 4200 };
        FrameClock frames;
        string display = "";
        bool terminal, frameInvalidated;
        Thread worker;
        volatile bool closing, paused, includeGpu, table;
        volatile int revision, interval;
        readonly PendingSamples pending = new PendingSamples();
        EventWaitHandle restore;
        long nextCheck;
        readonly Stopwatch ticks = Stopwatch.StartNew();
        Rectangle expanded;
        int previous;
        bool initialized;
        string lastState = "";
        internal static bool SystemLight()
        {
            try
            {
                return (int)Registry.GetValue(
                           @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                           "AppsUseLightTheme", 0) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", ExactSpelling = true)]
        static extern bool MotionSetting(uint key, uint zero, out int enabled, uint flags);
        static bool AnimationsEnabled()
        {
            int enabled;
            return MotionSetting(0x1042, 0, out enabled, 0) && enabled != 0;
        }
        void RefreshPalette()
        {
            ui.Palette(SystemLight(), SystemInformation.HighContrast);
            ui.allowMotion = AnimationsEnabled();
            BackColor = ui.Background;
            if (IsHandleCreated)
                ApplyCaptionTheme(this);
            Redraw();
        }
        void Redraw()
        {
            ui.dirty = true;
            Invalidate();
            SyncFrames(false);
        }
        bool AnimationActive()
        {
            return !closing && IsHandleCreated && Visible && Enabled && WindowState != FormWindowState.Minimized &&
                (long)ClientSize.Width * ClientSize.Height <= Dashboard.LargestAnimatedArea && ui.NeedsFrame;
        }
        void SyncFrames(bool reset)
        {
            table = WindowState != FormWindowState.Minimized && !ui.compact && (ui.page == 0 || ui.page == 2);
            if (frames == null || closing)
                return;
            bool active = AnimationActive();
            frames.Select(active ? display : null, terminal, reset);
            if (!active && frameInvalidated)
            {
                frameInvalidated = false;
                frames.Painted();
            }
        }
        void UpdateDisplay(bool reset)
        {
            if (frames == null || closing || !IsHandleCreated || WindowState == FormWindowState.Minimized)
                return;
            display = Screen.FromHandle(Handle).DeviceName;
            terminal = SystemInformation.TerminalServerSession;
            SyncFrames(reset);
        }
        void RequestFrame()
        {
            if (closing)
                return;
            if (!AnimationActive())
            {
                SyncFrames(false);
                frames.Painted();
                return;
            }
            var moved = ui.Advance(ClientSize.Width, ClientSize.Height);
            if (moved != null && moved.Count == 0)
            {
                frames.Painted();
                return;
            }
            frameInvalidated = true;
            if (moved == null)
                Invalidate();
            else
                foreach (var part in moved)
                    Invalidate(part);
        }
        internal MonitorForm()
        {
            ui.prefs = Preferences.Load();
            ui.compact = prefs.Compact;
            ui.pinned = prefs.Pinned;
            ui.GoTo(prefs.StartPage);
            interval = ui.data.Interval = prefs.Interval;
            includeGpu = prefs.ShowGpu;
            Text = Preferences.Preview ? ProductTitle + " · Motion preview" : ProductTitle;
            AccessibleName = Text;
            // The title bar shows the small icon, the taskbar and Alt-Tab the big one, each drawn at its own size.
            Icon = ui.WindowIcon(SystemInformation.SmallIconSize.Width, SystemInformation.IconSize.Width);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            // Leave the frame, caption buttons, system menu and Snap to Windows.
            FormBorderStyle = FormBorderStyle.Sizable;
            ControlBox = MinimizeBox = MaximizeBox = ShowInTaskbar = true;
            // The dashboard hands over a finished picture, so the window keeps no buffer of its own.
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            StartPosition = FormStartPosition.Manual;
            RefreshPalette();
            Place(prefs.Remember ? prefs.Bounds : Rectangle.Empty);
            if (prefs.Remember)
                placement.Begin(prefs.Bounds, Bounds);
            TopMost = ui.pinned;
            timer.Tick += Tick;
            initialized = true;
            UpdateLayoutMode();
        }
        void Tick(object sender, EventArgs e)
        {
            if (restore != null && Enabled && restore.WaitOne(0))
            {
                if (!Visible)
                    Show();
                if (WindowState == FormWindowState.Minimized)
                    WindowState = FormWindowState.Normal;
                BringToFront();
                Activate();
            }
            if (ticks.ElapsedMilliseconds >= nextCheck)
            {
                nextCheck = ticks.ElapsedMilliseconds + 800;
                RestoreDisplay(false);
                bool light = prefs.Theme == 1 || (prefs.Theme == 0 && SystemLight());
                if (ui.light != light || SystemInformation.HighContrast != ui.highContrast ||
                    ui.allowMotion != AnimationsEnabled())
                    RefreshPalette();
                if (lastState != ui.State)
                {
                    lastState = ui.State;
                    Redraw();
                }
            }
            if (terminal != SystemInformation.TerminalServerSession)
                UpdateDisplay(true);
            SyncFrames(false);
            frames.CheckWait();
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            MethodInvoker request = RequestFrame;
            frames = new FrameClock(delegate { BeginInvoke(request); });
            UpdateDisplay(true);
            timer.Start();
            worker = new Thread(ReadLoop) { IsBackground = true, Name = "Local system counters" };
            worker.Start();
        }
        void ReadLoop()
        {
            while (!closing)
            {
                if (paused)
                {
                    wake.WaitOne();
                    continue;
                }
                try
                {
                    int epoch = revision;
                    using (var source = new Sampler())
                    {
                        var cadence = Stopwatch.StartNew();
                        long due = 0;
                        while (!closing && !paused && epoch == revision)
                        {
                            var sample = source.Next(includeGpu, table);
                            if (closing)
                                return;
                            if (pending.Push(epoch, sample))
                                BeginInvoke((Action)DrainSamples);
                            due += interval * 1000;
                            if (due < cadence.ElapsedMilliseconds)
                                due = cadence.ElapsedMilliseconds + interval * 1000;
                            wake.WaitOne((int)Math.Max(0, due - cadence.ElapsedMilliseconds));
                        }
                    }
                }
                catch (Exception)
                {
                    if (!closing)
                        wake.WaitOne(3000);
                }
            }
        }
        void DrainSamples()
        {
            var batch = pending.Take(revision);
            if (closing || paused || batch.Length == 0)
                return;
            foreach (var point in batch)
                ui.Accept(point);
            if (WindowState != FormWindowState.Minimized)
            {
                Invalidate();
                SyncFrames(false);
            }
        }
        void ResetSource()
        {
            interval = prefs.Interval;
            includeGpu = prefs.ShowGpu;
            ui.data = new Data { Interval = interval };
            ui.inspect = -1;
            ui.selected = 0;
            ui.paused = paused = false;
            revision++;
            wake.Set();
            Redraw();
        }
        void Pause()
        {
            if (paused)
            {
                ui.selected = 0;
                ui.inspect = -1;
            }
            ui.paused = paused = !paused;
            revision++;
            wake.Set();
            Redraw();
        }
        void Save()
        {
            if (prefs.Remember && WindowState == FormWindowState.Normal)
                prefs.Bounds = placement.ToSave(Bounds);
            else if (!prefs.Remember)
                prefs.Bounds = Rectangle.Empty;
            ui.saveFailed = !prefs.Save();
        }
        void Go(int page)
        {
            if (ui.compact)
                Compact(false);
            if (page == 4 && ui.page != 4)
                previous = ui.page;
            ui.GoTo(page);
            Redraw();
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            wake.Set();
            timer.Stop();
            timer.Dispose();
            if (frames != null)
                frames.Dispose();
            Save();
            if (worker == null || worker.Join(600))
                wake.Dispose();
            tip.Dispose();
            if (taskMenu != null)
                taskMenu.Dispose();
            ui.Dispose();
            base.OnFormClosed(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (closing)
                return;
            try
            {
                ui.Show(e.Graphics, ClientSize.Width, ClientSize.Height);
            }
            finally
            {
                SyncFrames(false);
                if (frameInvalidated)
                {
                    frameInvalidated = false;
                    frames.Painted();
                }
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }
        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            UpdateDisplay(false);
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            SyncFrames(false);
        }
        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            SyncFrames(false);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (initialized && !closing)
                UpdateLayoutMode();
            if (WindowState == FormWindowState.Minimized)
                SyncFrames(false);
            else
                UpdateDisplay(false);
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool SetDefaultDllDirectories(uint flags);
        [STAThread]
        public static void Main()
        {
            if (!SetDefaultDllDirectories(0x800))
                return;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // One window per installed copy in this desktop session. A new
            // launch only asks that window to become visible. No commands,
            // settings, process names or window handles cross the boundary.
            bool primary;
            using (var signal = InstanceSignal.Open(out primary))
            {
                if (!primary)
                {
                    if (signal != null)
                        signal.Set();
                    else
                        MessageBox.Show(ProductTitle + " is already open as administrator. Close that window first.", ProductTitle);
                    return;
                }
                using (var window = new MonitorForm())
                {
                    window.restore = signal;
                    Application.Run(window);
                }
            }
        }
    }
}
