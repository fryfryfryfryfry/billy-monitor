using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Billy
{
    // A secondary display may still be waking up when Windows signs in.
    // Show a reachable window immediately. Remember the requested rectangle
    // separately so a temporary fallback never overwrites a saved position.
    internal sealed class DisplayPlacement
    {
        internal Rectangle Target { get; private set; }
        Rectangle fallback;
        internal bool Pending
        {
            get {
                return !Target.IsEmpty;
            }
        }
        internal void Begin(Rectangle requested, Rectangle actual)
        {
            Target = requested == actual ? Rectangle.Empty : requested;
            fallback = actual;
        }
        internal void Cancel()
        {
            Target = Rectangle.Empty;
        }
        internal bool Retry(Rectangle actual, long elapsed, bool normal, bool displayChanged)
        {
            if (!normal || (!displayChanged && actual != fallback))
                Cancel();
            return Pending && (displayChanged || elapsed < 90000);
        }
        internal Rectangle ToSave(Rectangle actual)
        {
            return Pending ? Target : actual;
        }
    }

    internal sealed partial class MonitorForm
    {
        readonly DisplayPlacement placement = new DisplayPlacement();
        void RestoreDisplay(bool displayChanged)
        {
            if (!placement.Pending)
                return;
            if (!prefs.Remember || !Visible)
            {
                placement.Cancel();
                return;
            }
            if (!placement.Retry(
                    Bounds, ticks.ElapsedMilliseconds, WindowState == FormWindowState.Normal, displayChanged))
                return;
            Rectangle desired = placement.Target;
            var area = Screen.FromRectangle(desired).WorkingArea;
            if (!SnapArea(desired, area, FrameWidth()).Contains(desired) && !displayChanged)
                return;
            Place(desired);
            placement.Begin(desired, Bounds);
        }
        protected override void OnResizeBegin(EventArgs e)
        {
            if (initialized)
                placement.Cancel();
            base.OnResizeBegin(e);
        }
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (initialized && !closing && prefs.Remember && WindowState == FormWindowState.Normal)
                Save();
        }
        // The shell must be able to fit this window into a narrow Snap zone.
        // A small viewport changes the layout, not the user's saved view.
        internal static readonly Size SmallestWindow = new Size(330, 300);
        internal static bool UseCompact(Size client, bool requested)
        {
            return requested || client.Width < 900 || client.Height < 620;
        }
        void UpdateLayoutMode()
        {
            if (WindowState == FormWindowState.Minimized)
                return;
            bool small = UseCompact(ClientSize, prefs.Compact);
            if (ui.compact != small)
            {
                ui.compact = small;
                ui.hover = ui.focus = "";
                ui.inspect = -1;
                ui.editing = false;
                tip.SetToolTip(this, null);
                Cursor = Cursors.Default;
            }
            ui.dirty = true;
        }
        internal static Rectangle Within(Rectangle target, Rectangle area, Size minimum)
        {
            int w = Math.Min(area.Width, Math.Max(minimum.Width, target.Width));
            int h = Math.Min(area.Height, Math.Max(minimum.Height, target.Height));
            return new Rectangle(Math.Max(area.Left, Math.Min(area.Right - w, target.Left)),
                Math.Max(area.Top, Math.Min(area.Bottom - h, target.Top)), w, h);
        }
        internal static Rectangle Fit(Rectangle target, Rectangle area, bool small)
        {
            return Within(target, area, small ? new Size(392, 300) : new Size(960, 690));
        }
        // Windows Snap places the invisible resize frame just outside the
        // work area. Only allow that narrow overhang, never the title bar.
        int FrameWidth()
        {
            var client = new Size(400, 400);
            return Math.Max(0, (SizeFromClientSize(client).Width - client.Width) / 2);
        }
        internal static Rectangle SnapArea(Rectangle target, Rectangle area, int frame)
        {
            if (target.IsEmpty || frame <= 0)
                return area;
            int left = area.Left - target.Left, right = target.Right - area.Right,
                bottom = target.Bottom - area.Bottom;
            if (left > frame || right > frame || bottom > frame || target.Top < area.Top)
                return area;
            return Rectangle.FromLTRB(Math.Min(area.Left, target.Left), area.Top,
                Math.Max(area.Right, target.Right), Math.Max(area.Bottom, target.Bottom));
        }
        void Place(Rectangle target)
        {
            Rectangle area =
                target.IsEmpty ? Screen.PrimaryScreen.WorkingArea : Screen.FromRectangle(target).WorkingArea;
            MinimumSize =
                new Size(Math.Min(area.Width, SmallestWindow.Width), Math.Min(area.Height, SmallestWindow.Height));
            if (target.IsEmpty)
            {
                int w = ui.compact ? 506 : Math.Min(1580, area.Width * 9 / 10);
                int h = ui.compact ? 363 : Math.Min(1150, area.Height * 9 / 10);
                target = new Rectangle(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
            }
            Bounds = Within(target, SnapArea(target, area, FrameWidth()), MinimumSize);
        }
        void Compact(bool small)
        {
            if (ui.compact == small)
                return;
            placement.Cancel();
            if (WindowState != FormWindowState.Normal)
                WindowState = FormWindowState.Normal;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (small)
                expanded = Bounds;
            prefs.Compact = small;
            // When a compact monitor is dragged to another display, expand it there.
            Size size = small ? SizeFromClientSize(new Size(490, 324)) : expanded.Size;
            if (size.IsEmpty)
                size = new Size(Math.Min(1580, area.Width * 9 / 10), Math.Min(1150, area.Height * 9 / 10));
            Bounds = Fit(new Rectangle(Location, size), area, small);
            UpdateLayoutMode();
            Save();
            Redraw();
        }

        const int WmSettingChange = 0x1a, WmDisplayChange = 0x7e, WmNcHitTest = 0x84, WmSystemCommand = 0x112,
                  WmInitMenu = 0x116, WmDpiChanged = 0x2e0, WmThemeChanged = 0x31a;
        const int HtClient = 1, HtCaption = 2, PinCommand = 0x1080, ScClose = 0xf060;
        const uint CheckedItem = 8;
        const int DwmDark = 20, DwmCaptionColor = 35, DwmTextColor = 36, DefaultColor = -1;
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern IntPtr GetSystemMenu(IntPtr window, bool revert);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool InsertMenu(IntPtr menu, uint before, uint flags, UIntPtr command, string label);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern uint CheckMenuItem(IntPtr menu, uint command, uint flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        // Earlier versions of Windows ignore unsupported title color attributes.
        void ApplyCaptionTheme(Form window)
        {
            int dark = !ui.highContrast && !ui.light ? 1 : 0;
            int bg = ui.highContrast ? DefaultColor : ColorTranslator.ToWin32(ui.CaptionColor);
            int fg = ui.highContrast ? DefaultColor : ColorTranslator.ToWin32(ui.Foreground);
            DwmSetWindowAttribute(window.Handle, DwmDark, ref dark, sizeof(int));
            DwmSetWindowAttribute(window.Handle, DwmCaptionColor, ref bg, sizeof(int));
            DwmSetWindowAttribute(window.Handle, DwmTextColor, ref fg, sizeof(int));
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyCaptionTheme(this);
            IntPtr menu = GetSystemMenu(Handle, false);
            if (menu != IntPtr.Zero)
                InsertMenu(menu, ScClose, ui.pinned ? CheckedItem : 0, (UIntPtr)PinCommand, "Always on &top\tP");
        }
        void SetPinned(bool value)
        {
            TopMost = value;
            prefs.Pinned = ui.pinned = TopMost;
            int i = ui.keys.IndexOf("pin");
            if (i >= 0)
                AccessibilityNotifyClients(AccessibleEvents.StateChange, i);
        }

        internal static Point ScreenPoint(IntPtr packed)
        {
            long bits = packed.ToInt64();
            return new Point(unchecked((short)bits), unchecked((short)(bits >> 16)));
        }
        protected override void WndProc(ref Message m)
        {
            if (!initialized || closing)
            {
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == WmSystemCommand && (m.WParam.ToInt64() & 0xfff0) == PinCommand)
            {
                Trigger("pin");
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WmInitMenu && m.WParam == GetSystemMenu(Handle, false))
                CheckMenuItem(m.WParam, PinCommand, ui.pinned ? CheckedItem : 0);

            // Let the OS handle the real nonclient area, including HTMAXBUTTON.
            base.WndProc(ref m);
            if (closing)
                return;
            if (m.Msg == WmNcHitTest && m.Result == (IntPtr)HtClient)
            {
                Point p = PointToClient(ScreenPoint(m.LParam));
                if (ui.HeaderDrag(p))
                    m.Result = (IntPtr)HtCaption;
            }
            else if (m.Msg == WmSettingChange || m.Msg == WmThemeChanged)
            {
                RefreshPalette();
            }
            else if (m.Msg == WmDisplayChange)
            {
                if (placement.Pending)
                    RestoreDisplay(true);
                else if (WindowState == FormWindowState.Normal)
                {
                    Rectangle prior = Bounds;
                    Place(prior);
                    if (prefs.Remember)
                        placement.Begin(prior, Bounds);
                }
                UpdateDisplay(true);
            }
            else if (m.Msg == WmDpiChanged && m.LParam != IntPtr.Zero)
            {
                int dotsPerInch = (int)m.WParam.ToInt64() & 0xffff;
                Icon = ui.WindowIcon(16 * dotsPerInch / 96, 32 * dotsPerInch / 96);
                // Use the suggested outer bounds to keep the drag anchored to the cursor.
                if (WindowState == FormWindowState.Normal)
                {
                    int left = Marshal.ReadInt32(m.LParam), top = Marshal.ReadInt32(m.LParam, 4);
                    Bounds = Rectangle.FromLTRB(
                        left, top, Marshal.ReadInt32(m.LParam, 8), Marshal.ReadInt32(m.LParam, 12));
                }
                Redraw();
            }
        }
    }
}
