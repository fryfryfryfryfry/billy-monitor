using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;
using System.IO;

namespace Billy
{
    internal sealed partial class MonitorForm
    {
        void Inspect(int back)
        {
            if (ui.data.cpu.Count == 0)
                return;
            if (!paused)
                Pause();
            if (ui.page != 3 || ui.compact)
                Go(3);
            ui.selected = Math.Max(0, Math.Min(back, ui.span));
            ui.inspect = -1;
            ui.hover = "";
        }
        void Trigger(string key)
        {
            if (closing || String.IsNullOrEmpty(key))
                return;
            ui.editing = key == "search";
            bool persist = false;
            if (TaskCommand(key))
            {
                tip.SetToolTip(this, null);
                return;
            }
            if (key == "compact")
                Compact(!ui.compact);
            else if (key == "pin")
            {
                SetPinned(!ui.pinned);
                persist = true;
            }
            else if (key == "pause")
                Pause();
            else if (key == "steady")
            {
                ui.steadyRows = !ui.steadyRows;
                ui.ResetRanks();
                persist = true;
            }
            else if (key == "period")
            {
                prefs.History = prefs.History == 60 ? 300 : prefs.History == 300 ? 900 : 60;
                ui.selected = Math.Min(ui.span, ui.selected);
                persist = true;
            }
            else if (key == "expand")
                Go(1);
            else if (key == "all")
                Go(2);
            else if (key == "back")
                Go(previous);
            else if (key == "settings")
                Go(ui.page == 4 && !ui.compact ? previous : 4);
            else if (key == "support" && ui.page == 4 && !ui.compact)
            {
                SupportPage.Open(this);
                return;
            }
            else if (key == "bycpu" || key == "bymem" || key == "bydisk")
            {
                Go(2);
                ui.query = "";
                ui.order = key == "bycpu" ? 2 : key == "bymem" ? 3 : 4;
                ui.descending = true;
            }
            else if (key == "bynet" || key == "gpuInfo")
                Go(3);
            else if (key == "older" || key == "newer")
            {
                int step = key == "older" ? 1 : -1;
                int index = ui.Viewed + step;
                while (index >= 0 && index <= ui.span && double.IsNaN(ui.data.stamps[index]))
                    index += step;
                Inspect(index);
            }
            else if (key == "peak")
                Inspect(ui.Peak());
            else if (key == "latest")
            {
                if (paused)
                    Pause();
                ui.selected = 0;
            }
            else if (key == "coresNext")
                ui.corePage = Math.Min((ui.data.logical.Length - 1) / 24, ui.corePage + 1);
            else if (key == "coresPrev")
                ui.corePage = Math.Max(0, ui.corePage - 1);
            else if (key == "prev")
                ui.Scroll(-ui.shown);
            else if (key == "next")
                ui.Scroll(ui.shown);
            else if (key == "summary" || key == "help")
            {
                ShowDocument(key == "summary");
                return;
            }
            else if (key.StartsWith("mini"))
            {
                Compact(false);
                Trigger(new[] { "bycpu", "bynet", "bymem", "bydisk", "bynet" }[key[4] - '0']);
            }
            else if (key.StartsWith("chart."))
                Inspect(ui.inspect >= 0 ? ui.inspect : ui.Viewed);
            else if (key.StartsWith("page"))
                Go(key[4] - '0');
            else if (key.StartsWith("sort"))
                ui.SortBy(key[4] - '0');
            else if (key == "defaults")
            {
                bool cleared = prefs.Reset();
                ui.prefs = new Preferences();
                SetPinned(false);
                ui.query = "";
                ui.offset = 0;
                ui.saveFailed = !cleared;
                ResetSource();
                RefreshPalette();
            }
            else if (key != "search")
            {
                int value = key[key.Length - 1] - '0';
                if (key.StartsWith("theme"))
                {
                    prefs.Theme = value;
                    RefreshPalette();
                }
                else if (key.StartsWith("start"))
                    prefs.StartPage = value;
                else if (key.StartsWith("layout"))
                {
                    if (value == 1)
                        Go(previous);
                    Compact(value == 1);
                }
                else if (key.StartsWith("remember"))
                    prefs.Remember = value == 1;
                else if (key.StartsWith("hide"))
                {
                    prefs.HideNames = value == 1;
                    Tell("");
                    ui.query = "";
                    ui.offset = 0;
                    ui.ReleaseCache();
                }
                else if (key.StartsWith("speed"))
                {
                    int next = new[] { 1, 2, 5 }[value];
                    if (next != prefs.Interval)
                    {
                        prefs.Interval = next;
                        ResetSource();
                    }
                }
                else if (key.StartsWith("limit"))
                    prefs.Threshold = Dashboard.Limits[value];
                else if (key.StartsWith("gpu"))
                {
                    if (prefs.ShowGpu != (value == 1))
                    {
                        prefs.ShowGpu = value == 1;
                        ResetSource();
                    }
                }
                else if (key.StartsWith("temp"))
                    prefs.Fahrenheit = value == 1;
                else if (key.StartsWith("units"))
                    prefs.NetworkBytes = value == 1;
                else if (key == "motion")
                    prefs.Smooth = !prefs.Smooth;
                else
                    return;
                persist = true;
            }
            if (persist)
                Save();
            tip.SetToolTip(this, null);
            Redraw();
            if (key.StartsWith("theme"))
            {
                ui.focus = ui.page == 4 ? "theme" + prefs.Theme : "";
                Update();
                AccessibleDescription = "Theme " + Dashboard.Themes[prefs.Theme];
                AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
                AccessibilityNotifyClients(AccessibleEvents.Selection, ui.keys.IndexOf(ui.focus));
            }
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (ui.hover != "")
            {
                ui.hover = "";
                ui.inspect = -1;
                tip.SetToolTip(this, null);
                Redraw();
            }
            base.OnMouseLeave(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            string k = ui.Hit(e.X, e.Y);
            int i = ui.InspectIndex(k, e.X);
            if (i != ui.inspect)
            {
                ui.inspect = i;
                Redraw();
            }
            if (k != ui.hover)
            {
                ui.hover = k;
                Cursor = k == ""             ? Cursors.Default
                    : k == "search"          ? Cursors.IBeam
                    : k.StartsWith("chart.") ? Cursors.Cross
                                             : Cursors.Hand;
                tip.SetToolTip(this, k == "" || k.StartsWith("chart.") || k.StartsWith("row") ? null : ui.labels[k]);
                Redraw();
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            string k = ui.Hit(e.X, e.Y);
            if (e.Button == MouseButtons.Right && k.StartsWith("row"))
            {
                Trigger(k);
                ShowTaskMenu(e.Location);
            }
            if (e.Button != MouseButtons.Left)
                return;
            ui.focus = "";
            ui.editing = k == "search";
            if (k == "search" && e.X / ui.scale > ui.buttons[k].Right - 35)
            {
                ui.query = "";
                ui.offset = 0;
            }
            if (k.StartsWith("chart."))
                ui.inspect = ui.InspectIndex(k, e.X);
            Trigger(k);
            if (!closing)
                Redraw();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ui.page == 2 || ui.page == Dashboard.StartupPage) && !ui.compact)
            {
                ui.Scroll(-3 * Math.Sign(e.Delta));
                Redraw();
            }
            base.OnMouseWheel(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Tab || key == (Keys.Shift | Keys.Tab))
            {
                // The arrow keys move through process rows, so Tab goes past them.
                var stops = ui.keys.Where(k => !k.StartsWith("row")).ToList();
                if (stops.Count > 0)
                {
                    int n = stops.Count, i = stops.IndexOf(ui.focus);
                    int index = (i < 0 ? (key == Keys.Tab ? 0 : n - 1) : (n + i + (key == Keys.Tab ? 1 : -1)) % n);
                    ui.editing = false;
                    ui.focus = stops[index];
                    Redraw();
                    AccessibilityNotifyClients(AccessibleEvents.Focus, ui.keys.IndexOf(ui.focus));
                }
                return true;
            }
            if (key == (Keys.Control | Keys.F))
            {
                Go(2);
                if (!prefs.HideNames)
                {
                    ui.editing = true;
                    ui.focus = "search";
                }
                return true;
            }
            if (key == Keys.F1 || key == Keys.F2)
            {
                Trigger(key == Keys.F1 ? "help" : "summary");
                return true;
            }
            if (key == (Keys.Control | Keys.Oemcomma))
            {
                Trigger("settings");
                return true;
            }
            if (key == Keys.Escape)
            {
                if (ui.editing || ui.query.Length > 0)
                {
                    ui.editing = false;
                    ui.focus = "";
                    ui.query = "";
                    ui.offset = 0;
                    Redraw();
                }
                else if (ui.compact)
                    Compact(false);
                else
                    Go(ui.page == 4 ? previous : 0);
                return true;
            }
            if (ui.editing)
            {
                if (key == Keys.Back)
                {
                    if (ui.query.Length > 0)
                        ui.query = ui.query.Substring(0, ui.query.Length - 1);
                    ui.offset = 0;
                    Redraw();
                    AccessibilityNotifyClients(AccessibleEvents.ValueChange, ui.keys.IndexOf("search"));
                    return true;
                }
                if (key == Keys.Enter)
                {
                    ui.editing = false;
                    ui.focus = "";
                    Redraw();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, key);
            }
            if (key == Keys.Enter && ui.buttons.ContainsKey(ui.focus))
            {
                Trigger(ui.focus);
                return true;
            }
            if (key == Keys.Space)
            {
                Trigger(ui.focus != "" && ui.buttons.ContainsKey(ui.focus) && !ui.focus.StartsWith("chart.") ? ui.focus : "pause");
                return true;
            }
            if (key == Keys.H)
            {
                Trigger("period");
                return true;
            }
            if (key == Keys.P)
            {
                Trigger("pin");
                return true;
            }
            if (key == Keys.M)
            {
                Trigger("compact");
                return true;
            }
            if (key == Keys.T)
            {
                Trigger("theme" + ((prefs.Theme + 1) % 3));
                return true;
            }
            if (key == Keys.V)
            {
                Trigger("hide" + (prefs.HideNames ? 0 : 1));
                return true;
            }
            if (key >= Keys.D1 && key <= Keys.D5)
            {
                Go(key == Keys.D5 ? Dashboard.StartupPage : key - Keys.D1);
                return true;
            }
            if (ui.page == 3 && (key == Keys.Left || key == Keys.Right))
            {
                Trigger(key == Keys.Left ? "older" : "newer");
                return true;
            }
            if (ui.page == 3 && key == Keys.End)
            {
                Trigger("latest");
                return true;
            }
            if (ui.page == 1 && (key == Keys.PageDown || key == Keys.PageUp))
            {
                Trigger(key == Keys.PageDown ? "coresNext" : "coresPrev");
                return true;
            }
            if (ui.page == 2 && !ui.compact && (key == Keys.Delete || key == Keys.Apps || key == (Keys.Shift | Keys.F10)))
            {
                if (key == Keys.Delete)
                    EndTask(false);
                else if (ui.buttons.ContainsKey("more"))
                    Trigger("more");
                return true;
            }
            if (ui.page == 2 || ui.page == Dashboard.StartupPage)
            {
                if (key == Keys.PageDown || key == Keys.PageUp)
                    ui.Scroll(key == Keys.PageDown ? ui.shown : -ui.shown);
                else if (ui.page == 2 && (key == Keys.Up || key == Keys.Down))
                {
                    ui.MoveChoice(key == Keys.Down ? 1 : -1);
                    Redraw();
                    Update();
                    AccessibilityNotifyClients(AccessibleEvents.Selection, ui.keys.FindIndex(k => k.StartsWith("row") && ui.labels[k].EndsWith(", selected")));
                }
                else if (key == Keys.Up || key == Keys.Down)
                    ui.Scroll(key == Keys.Down ? 1 : -1);
                else if (key == Keys.Home || key == Keys.End)
                    ui.Scroll(key == Keys.Home ? -ui.matches : ui.matches);
                else
                    return base.ProcessCmdKey(ref msg, key);
                Redraw();
                return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (ui.editing && !Char.IsControl(e.KeyChar) && ui.query.Length < 48)
            {
                ui.query += e.KeyChar;
                ui.offset = 0;
                Redraw();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, ui.keys.IndexOf("search"));
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }
        void ShowDocument(bool summary)
        {
            string name = ProductTitle + (summary ? " · Reading snapshot" : " · Keyboard and license");
            string contents;
            if (summary)
                contents = ui.Summary();
            else
                using (var reader =
                           new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE")))
                {
                    contents = "1 to 5     Overview, CPU cores, Processes, Timeline, Startup\r\n" +
                        "Space     Pause or resume sampling\r\nM     Compact window       P     Always on top\r\n" +
                        "Drag the title, app icon or empty header to move the window. Double click to maximize " +
                        "or restore. Alt+Space opens the window menu. Narrow windows switch to a compact " +
                        "layout.\r\n" +
                        "H     History length       T     Theme       V     Mask names\r\n" +
                        "Ctrl+,     Settings       Ctrl+F     Find process       Esc     Back\r\n" +
                        "F2     Text snapshot       Tab and Enter     Select and activate\r\n" +
                        "Left and Right     Step in Timeline       End     Go live\r\n" +
                        "Page Up and Page Down     More processes or CPU cores\r\n" +
                        "Up and Down     Choose a process       Delete     End task       Shift+F10     More actions\r\n\r\n" +
                        "End task stops a process at once, and anything not saved in it is lost. Close window asks the " +
                        "app first. Windows protects the processes it needs, and you are asked before anything ends.\r\n\r\n" +
                        "New values fade in as the chart sweeps over one interval. Pause to see exact points. A " +
                        "dash means a reading is unavailable. Your setting determines which samples show High. " +
                        "The top process is one clue. Other processes can contribute.\r\n\r\n" +
                        "Only display preferences are saved. Startup switches are kept by Windows. CPU temperature needs an existing compatible HWiNFO " +
                        "feed. GPU telemetry depends on the driver. Windows I/O includes devices and " +
                        "files.\r\n\r\n" +
                        reader.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
                }
            using (var dialog = new Form { Text = name, StartPosition = FormStartPosition.CenterParent,
                Size = new Size(715, 530), MinimizeBox = false, MaximizeBox = false, ShowIcon = false,
                KeyPreview = true }) using (var font = new Font("Segoe UI", 12)) using (var box = new TextBox {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical, Font = font, Text = contents, AccessibleName = name
            })
            {
                dialog.Padding = new Padding(20);
                box.TabIndex = 0;
                dialog.Controls.Add(box);
                if (!summary)
                {
                    dialog.Controls.Add(SupportPage.Footer(delegate { SupportPage.Open(dialog); }));
                    dialog.MinimumSize = new Size(360, 310);
                }
                Action update = delegate
                {
                    dialog.BackColor = box.BackColor = ui.Background;
                    dialog.ForeColor = box.ForeColor = ui.Foreground;
                    if (dialog.IsHandleCreated)
                        ApplyCaptionTheme(dialog);
                };
                update();
                EventHandler sync = delegate
                {
                    if (dialog.BackColor != ui.Background)
                        update();
                };
                timer.Tick += sync;
                dialog.KeyDown += delegate(object o, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape)
                        dialog.Close();
                };
                dialog.Shown += delegate
                {
                    update();
                    box.Select(0, 0);
                    box.Focus();
                };
                try
                {
                    dialog.ShowDialog(this);
                }
                finally
                {
                    timer.Tick -= sync;
                }
            }
        }
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new Surface(this);
        }
        sealed class Surface : ControlAccessibleObject
        {
            readonly MonitorForm host;
            public Surface(MonitorForm host) : base(host)
            {
                this.host = host;
            }
            public override int GetChildCount()
            {
                return host.ui == null ? 0 : host.ui.keys.Count;
            }
            public override AccessibleObject GetChild(int i)
            {
                return i < 0 || i >= GetChildCount() ? null : new Item(host, host.ui.keys[i]);
            }
            public override AccessibleObject GetFocused()
            {
                return GetChild(host.ui.keys.IndexOf(host.ui.focus)) ?? this;
            }
            public override AccessibleObject HitTest(int x, int y)
            {
                Point p = host.PointToClient(new Point(x, y));
                return GetChild(host.ui.keys.IndexOf(host.ui.Hit(p.X, p.Y))) ?? base.HitTest(x, y);
            }
        }
        sealed class Item : AccessibleObject
        {
            readonly MonitorForm host;
            readonly string key;
            Dashboard view
            {
                get {
                    return host.ui;
                }
            }
            public Item(MonitorForm owner, string id)
            {
                host = owner;
                key = id;
            }
            public override AccessibleObject Parent
            {
                get {
                    return host.AccessibilityObject;
                }
            }
            public override string Name
            {
                get {
                    string text;
                    return view.labels.TryGetValue(key, out text) ? text : key;
                }
            }
            public override AccessibleRole Role
            {
                get {
                    return key == "search" ? AccessibleRole.Text
                        : key == "pin"     ? AccessibleRole.CheckButton
                        : key.StartsWith("row") ? AccessibleRole.ListItem
                                           : AccessibleRole.PushButton;
                }
            }
            public override string KeyboardShortcut
            {
                get {
                    return key == "pin" ? "P" : base.KeyboardShortcut;
                }
            }
            public override AccessibleStates State
            {
                get {
                    return AccessibleStates.Focusable | (view.focus == key ? AccessibleStates.Focused : 0) |
                        (Name.EndsWith(", selected") ? AccessibleStates.Selected : 0) |
                        (key == "pin" && view.pinned ? AccessibleStates.Checked : 0);
                }
            }
            public override string Value
            {
                get {
                    return key == "search" && !view.prefs.HideNames ? view.query : null;
                }
            }
            public override string DefaultAction
            {
                get {
                    return key == "pin" ? (view.pinned ? "Unpin" : "Pin")
                        : key == "support" ? "Open in browser" : "Activate";
                }
            }
            public override void DoDefaultAction()
            {
                if (view.buttons.ContainsKey(key))
                    host.Trigger(key);
            }
            public override Rectangle Bounds
            {
                get {
                    RectangleF b;
                    if (!view.buttons.TryGetValue(key, out b))
                        return Rectangle.Empty;
                    float s = view.scale;
                    return host.RectangleToScreen(
                        Rectangle.Round(new RectangleF(b.X * s, b.Y *s, b.Width *s, b.Height *s)));
                }
            }
        }
    }
}
