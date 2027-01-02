using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Billy
{
    internal partial class Dashboard
    {
        // The choice belongs to one process lifetime, never to a row or a reusable number.
        int chosenPid;
        long chosenStart;
        internal bool appsOnly;
        internal string notice = "";
        internal string description = "", location = "";
        internal readonly List<ProcessRow> visible = new List<ProcessRow>();
        internal ProcessRow Chosen
        {
            get
            {
                return prefs.HideNames || chosenPid == 0 ? null : data.now.procs.Rows.FirstOrDefault(IsChosen);
            }
        }
        bool IsChosen(ProcessRow row) { return row.Pid == chosenPid && row.Started == chosenStart; }
        internal void Choose(ProcessRow row)
        {
            notice = description = location = "";
            chosenPid = row == null ? 0 : row.Pid;
            chosenStart = row == null ? 0 : row.Started;
            if (row == null || prefs.HideNames) return;
            Outcome result;
            using (var held = HeldProcess.Open(row, out result))
                if (held != null) location = held.FilePath;
            description = Describe(location);
        }
        // Local files only, so a lost network drive cannot hold up the window.
        internal static string Describe(string path)
        {
            if (path.Length < 3 || path[1] != ':') return "";
            try
            {
                var file = FileVersionInfo.GetVersionInfo(path);
                return ProcessReader.Clean(String.Join("  ·  ",
                    new[] { file.FileDescription, file.CompanyName }.Where(s => !String.IsNullOrWhiteSpace(s))));
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (System.Security.SecurityException) { }
            return "";
        }
        internal void MoveChoice(int step)
        {
            var rows = DisplayRows(true);
            if (rows.Length == 0 || prefs.HideNames) return;
            int at = Array.FindIndex(rows, IsChosen);
            if (at < 0 && step == 0) return;
            at = at < 0 ? Math.Min(offset, rows.Length - 1) : Math.Max(0, Math.Min(rows.Length - 1, at + step));
            if (!IsChosen(rows[at])) Choose(rows[at]);
            offset = Math.Max(at - shown + 1, Math.Min(offset, at));
        }
        string RowLabel(ProcessRow row)
        {
            return row.Name + ", process " + row.Pid + ", CPU " + Val(row.Cpu, "%", "0.0") + ", memory " + Memory(row.MiB) +
                (row.Hung ? ", not responding" : "") + (IsChosen(row) ? ", selected" : "");
        }
        internal string Details(ProcessRow row)
        {
            return row.Name + "\r\nProcess ID  " + row.Pid + "\r\nStarted  " +
                (row.Started > 0 ? DateTime.FromFileTime(row.Started).ToString("yyyy-MM-dd HH:mm:ss") : "unavailable") +
                "\r\nCPU  " + Val(row.Cpu, "%", "0.0") + "\r\nMemory  " + Memory(row.MiB) +
                (description == "" ? "" : "\r\n" + description) + (location == "" ? "" : "\r\n" + location);
        }
        void TaskPanel(float x, float y, float w, float h)
        {
            Card(x, y, w, h, coral);
            float l = x + 24, r = x + w - 24, mid = y + h / 2;
            var row = Chosen;
            if (row == null)
            {
                Text(prefs.HideNames ? "Names are hidden. Press V to show them and use the process controls."
                    : notice != "" ? notice : "Choose a process to see what it is, end it or change its priority.",
                    l, mid, 16, notice != "" ? amber : dim, 0, 0, w - 240);
                if (!prefs.HideNames) Pill("runnew", "Run new task", r - 150, mid - 21, 150, 42);
                return;
            }
            Pill("endtask", "End task", r - 130, mid - 21, 130, 42, false, "End task (Delete)", coral);
            Pill("closewin", "Close window", r - 284, mid - 21, 144, 42, false, null, row.Window ? white : soft);
            Pill("more", "More", r - 384, mid - 21, 90, 42, false, "More actions for " + row.Name + " (Shift+F10)");
            float room = w - 48 - 410;
            Text(row.Name, l, mid - 15, 18, row.Hung ? amber : white, 1, 0, room * .42f);
            Text((row.Hung ? "Not responding" + (description == "" ? "" : "  ·  ") : "") + description, l + room * .44f, mid - 15, 15, dim, 0, 0, room * .56f);
            Text(notice != "" ? notice : location != "" ? location : "Windows keeps the details of this process private.",
                l, mid + 15, 14.5f, notice != "" ? amber : dim, 0, 0, room);
        }
    }

    internal sealed partial class MonitorForm
    {
        static readonly uint[] priorities = { 0x80, 0x8000, 0x20, 0x4000, 0x40 };
        static readonly string[] priorityNames = { "High", "Above normal", "Normal", "Below normal", "Low" };

        void Tell(string text)
        {
            ui.notice = text;
            Redraw();
            AccessibleDescription = text;
            AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
        }
        static string Explain(Outcome result, string name)
        {
            return result == Outcome.Gone ? name + " has already ended."
                : result == Outcome.Self ? "This is Billy's Monitor. Close its window to quit."
                : result == Outcome.NoWindow ? name + " has no open window. Use End task."
                : result == Outcome.Denied ? "Windows did not allow that for " + name + "."
                                           : "Windows protects " + name + ", so Billy's Monitor leaves it alone.";
        }
        bool Ask(string title, string question)
        {
            return MessageBox.Show(this, question, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.OK;
        }
        void Act(Func<HeldProcess, Outcome> action, string done)
        {
            var row = ui.Chosen;
            if (row == null) return;
            Outcome result;
            using (var held = HeldProcess.Open(row, out result))
                if (held != null) result = action(held);
            Tell(result == Outcome.Done ? done : Explain(result, row.Name));
        }
        static ProcessRow[] RowsNow()
        {
            using (var reader = new ProcessReader()) return reader.Read().Rows;
        }
        void EndTask(bool tree)
        {
            var row = ui.Chosen;
            if (row == null) return;
            var held = new List<HeldProcess>();
            try
            {
                int kept = 0;
                // The table can be a few seconds old, and a program may have started more since.
                var wanted = tree ? HeldProcess.Tree(row, RowsNow()) : new List<ProcessRow> { row };
                foreach (var item in wanted)
                {
                    Outcome result;
                    var process = HeldProcess.Open(item, out result);
                    if (process != null) held.Add(process);
                    else if (item == row) { Tell(Explain(result, row.Name)); return; }
                    else if (result == Outcome.Windows) kept++;
                }
                var others = held.Skip(1).Select(p => p.Row.Name).ToArray();
                string names = others.Length == 0 ? "" : " and " + others.Length + " it started?\r\n\r\n" +
                    String.Join(", ", others.Take(8)) + (others.Length > 8 ? " and " + (others.Length - 8) + " more" : "");
                if (!Ask(tree ? "End process tree" : "End task", "End " + row.Name + " (process " + row.Pid + ")" +
                    (names == "" ? "?" : names) + (kept > 0 ? "\r\n\r\nWindows protects " + kept + " more, which will stay." : "") + "\r\n\r\nAnything not saved will be lost.")) return;
                // Parents first, so none can start a child again.
                var denied = held.Where(p => p.End() == Outcome.Denied).ToList();
                if (denied.Count > 0 && Ask("Administrator needed", "Windows needs an administrator to end " +
                    String.Join(", ", denied.Take(8).Select(p => p.Row.Name)) + (denied.Count > 8 ? " and more" : "") +
                    ".\r\n\r\nWindows will ask for permission for its own taskkill tool.")) HeldProcess.EndElevated(denied);
                var clock = Stopwatch.StartNew();
                int ended = held.Count(p => p.Exited((int)Math.Max(0, 1500 - clock.ElapsedMilliseconds)));
                // Whatever started while the question was open was not named in it, so it is left alone.
                int late = tree ? RowsNow().Count(r => held.Any(p => p.Row.Pid == r.Parent && p.Row.Started <= r.Started) && wanted.All(w => w.Pid != r.Pid) && r.Pid != HeldProcess.Own) : 0;
                Tell((ended < held.Count ? (held.Count == 1 ? row.Name + " is still running."
                        : ended + " of " + held.Count + " processes ended. The rest are still running.")
                    : "Ended " + row.Name + (held.Count > 1 ? " and " + (held.Count - 1) + " it started." : ".")) +
                    (late > 0 ? " " + late + " more started since then and " + (late == 1 ? "is" : "are") + " still running." : ""));
            }
            finally
            {
                foreach (var process in held) process.Dispose();
            }
        }
        static ProcessStartInfo Windows(string tool, string arguments)
        {
            return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), tool), arguments) { UseShellExecute = false };
        }
        void Launch(ProcessStartInfo what, string problem)
        {
            try
            {
                using (Process.Start(what)) { }
                return;
            }
            catch (Win32Exception e) { if (e.NativeErrorCode == 1223) return; }
            catch (InvalidOperationException) { }
            catch (FileNotFoundException) { }
            Tell(problem);
        }
        void Copy(string text)
        {
            try { Clipboard.SetText(text); Tell("Details copied."); }
            catch (System.Runtime.InteropServices.ExternalException) { Tell("Another app is using the clipboard. Try again."); }
        }
        ContextMenuStrip taskMenu;
        void ShowTaskMenu(Point at)
        {
            var row = ui.Chosen;
            if (row == null) return;
            if (taskMenu != null) taskMenu.Dispose();
            var menu = taskMenu = new ContextMenuStrip();
            Outcome result;
            uint now = 0;
            using (var held = HeldProcess.Open(row, out result))
                if (held != null) now = held.Priority;
            bool usable = result == Outcome.Done;
            Func<ToolStripItemCollection, string, bool, Action, ToolStripMenuItem> add = delegate(ToolStripItemCollection to, string text, bool on, Action act)
            {
                var item = new ToolStripMenuItem(text, null, delegate { act(); }) { Enabled = on };
                to.Add(item);
                return item;
            };
            add(menu.Items, "End task", usable, delegate { EndTask(false); }).ShortcutKeyDisplayString = "Del";
            add(menu.Items, "End process tree", usable, delegate { EndTask(true); });
            add(menu.Items, "Close window", usable && row.Window, delegate { Trigger("closewin"); });
            menu.Items.Add(new ToolStripSeparator());
            var priority = add(menu.Items, "Priority", usable, delegate { });
            for (int i = 0; i < priorities.Length; i++)
            {
                uint value = priorities[i];
                string name = priorityNames[i];
                add(priority.DropDownItems, name, true, delegate { Act(p => p.SetPriority(value), row.Name + " now runs at " + name.ToLowerInvariant() + " priority."); }).Checked = value == now;
            }
            string path = ui.location;
            add(menu.Items, "Open file location", path != "", delegate { Launch(Windows("explorer.exe", "/select,\"" + path + "\""), "Windows could not open that folder."); });
            add(menu.Items, "Copy details", true, delegate { Copy(ui.Details(row)); });
            menu.Items.Add(new ToolStripSeparator());
            add(menu.Items, "Run new task…", true, RunTask);
            menu.Show(this, at);
        }
        // The first word, or a quoted path, is the program. Everything after it is passed along unchanged.
        internal static ProcessStartInfo Command(string text, bool administrator)
        {
            text = Environment.ExpandEnvironmentVariables(text.Trim());
            bool quoted = text.StartsWith("\"") && text.IndexOf('"', 1) > 0;
            int cut = quoted ? text.IndexOf('"', 1) + 1 : File.Exists(text) || Directory.Exists(text) || text.IndexOf(' ') < 0 ? text.Length : text.IndexOf(' ');
            return new ProcessStartInfo(text.Substring(0, cut).Trim('"'), text.Substring(cut).Trim()) { UseShellExecute = true, Verb = administrator ? "runas" : "",
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        }
        internal static Form RunDialog(Font font, out TextBox box, out CheckBox admin)
        {
            var dialog = new Form { Text = "Run new task", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowIcon = false, ShowInTaskbar = false, Font = font,
                AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(440, 150) };
            var label = new Label { Text = "&Program, folder, document or website", Bounds = new Rectangle(16, 14, 408, 22) };
            box = new TextBox { Bounds = new Rectangle(16, 38, 408, 28), AccessibleName = "Program, folder, document or website" };
            admin = new CheckBox { Text = "&Ask Windows to run it as administrator", Bounds = new Rectangle(16, 72, 408, 26) };
            var open = new Button { Text = "Open", DialogResult = DialogResult.OK, Bounds = new Rectangle(238, 106, 90, 30) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(334, 106, 90, 30) };
            dialog.Controls.AddRange(new Control[] { label, box, admin, open, cancel });
            dialog.AcceptButton = open;
            dialog.CancelButton = cancel;
            return dialog;
        }
        void RunTask()
        {
            TextBox box;
            CheckBox admin;
            using (var font = new Font("Segoe UI", 10))
            using (var dialog = RunDialog(font, out box, out admin))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK && box.Text.Trim() != "")
                    Launch(Command(box.Text, admin.Checked), "Windows could not open that. Check the name and try again.");
            }
        }
        bool TaskCommand(string key)
        {
            if (key == "endtask") EndTask(false);
            else if (key == "closewin")
                Act(AppWindows.Close, "Asked the app to close. It may ask you to save first.");
            else if (key == "more") ShowTaskMenu(Point.Round(new PointF(ui.buttons[key].Left * ui.scale, ui.buttons[key].Top * ui.scale)));
            else if (key == "runnew") RunTask();
            else if (key == "winstart") Launch(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }, "Windows could not open Settings.");
            else if (key == "apps")
            {
                ui.appsOnly = !ui.appsOnly;
                ui.ResetRanks();
                ui.offset = 0;
            }
            else if (key.StartsWith("logon"))
            {
                var entry = ui.startup[Int32.Parse(key.Substring(5))];
                bool saved = entry.Set(!entry.Enabled);
                Tell(saved ? entry.Name + (entry.Enabled ? " will open at sign in." : " will no longer open at sign in.")
                           : "Windows did not save that change.");
            }
            else if (key.StartsWith("row"))
            {
                int i = Int32.Parse(key.Substring(3));
                if (i >= ui.visible.Count) return true;
                var row = ui.visible[i];
                if (ui.page != 2)
                {
                    // Show the chosen process even if the table was last left on apps only.
                    ui.appsOnly = false;
                    Go(2);
                }
                ui.Choose(row);
                ui.MoveChoice(0);
                ui.focus = "";
            }
            else return false;
            Redraw();
            return true;
        }
    }
}
