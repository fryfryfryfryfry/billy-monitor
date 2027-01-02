using Billy;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

// Every process ended here was started here. Registry checks use a throwaway key.
internal static class TaskTests
{
    static int checks;
    static readonly string me = Assembly.GetExecutingAssembly().Location;
    static readonly List<Process> started = new List<Process>();
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }
    static Process Start(string mode, string home = null)
    {
        var info = new ProcessStartInfo(me, mode) { UseShellExecute = false, RedirectStandardOutput = true };
        if (home != null) info.EnvironmentVariables["BILLY_MONITOR_HOME"] = home;
        var child = Process.Start(info);
        started.Add(child);
        return child;
    }
    static ProcessRow[] Rows()
    {
        using (var reader = new ProcessReader()) return reader.Read().Rows;
    }
    static ProcessRow Row(int pid) { return Rows().Single(r => r.Pid == pid); }
    static Outcome Try(ProcessRow row)
    {
        Outcome result;
        using (HeldProcess.Open(row, out result)) { }
        return result;
    }
    static ProcessRow Copy(ProcessRow r, long started) { return new ProcessRow { Name = r.Name, Pid = r.Pid, Parent = r.Parent, Started = started }; }

    static void Lifetime()
    {
        var child = Start("wait");
        var row = Row(child.Id);
        Check(row.Parent == HeldProcess.Own && row.Started == child.StartTime.ToFileTime(), "Parent and start time");
        Check(Try(Copy(row, row.Started + 1)) == Outcome.Gone && Try(Copy(row, row.Started - 1)) == Outcome.Gone && !child.HasExited, "A reused number is never touched");
        Check(Try(Copy(row, 0)) == Outcome.Windows, "Unknown start time");
        Check(Try(Row(HeldProcess.Own)) == Outcome.Self, "Never this app");
        Check(Try(Row(4)) == Outcome.Windows, "System process");
        var core = Rows().Where(r => new[] { "csrss", "wininit", "smss", "services", "lsass" }.Contains(r.Name)).ToArray();
        // Hosted tests run as an administrator, where Windows no longer blocks these by itself.
        string open = String.Join(" ", core.Where(r => Try(r) != Outcome.Windows).Select(r => r.Name));
        Check(core.Length > 2 && open == "", "Windows core processes " + open);
        Check(HeldProcess.IsCore("LSASS", Environment.SystemDirectory + "\\lsass.exe") && !HeldProcess.IsCore("lsass", "C:\\Temp\\lsass.exe") &&
            !HeldProcess.IsCore("notepad", Environment.SystemDirectory + "\\notepad.exe"), "Core name and folder");
        Check(Try(new ProcessRow { Name = "none", Pid = 0x7ffffff0, Started = 1 }) == Outcome.Gone, "Unknown number");
        Outcome result;
        using (var held = HeldProcess.Open(row, out result))
        {
            Check(result == Outcome.Done && String.Equals(held.FilePath, me, StringComparison.OrdinalIgnoreCase), "File path");
            Check(held.SetPriority(0x4000) == Outcome.Done && held.Priority == 0x4000, "Lower priority");
            Check(held.SetPriority(0x20) == Outcome.Done && held.Priority == 0x20, "Normal priority");
            Check(!held.Exited(0) && held.End() == Outcome.Done && held.Exited(3000), "End task");
            Check(held.End() == Outcome.Gone && held.SetPriority(0x20) == Outcome.Gone, "Already ended");
            Check(child.WaitForExit(3000) && child.ExitCode == 1, "Exit reported to the parent");
            Check(Try(row) == Outcome.Gone, "Ended process cannot be opened again");
        }
    }
    static void Trees()
    {
        var parent = Start("tree");
        int grandchild = Int32.Parse(parent.StandardOutput.ReadLine());
        var rows = Rows();
        var tree = HeldProcess.Tree(rows.Single(r => r.Pid == parent.Id), rows);
        Check(tree.Any(r => r.Pid == grandchild) && tree[0].Pid == parent.Id, "Live process tree");
        Check(HeldProcess.Tree(rows.Single(r => r.Pid == HeldProcess.Own), rows).All(r => r.Pid != HeldProcess.Own || r == rows.Single(o => o.Pid == HeldProcess.Own)), "Own process only as root");
        using (var last = Process.GetProcessById(grandchild))
        {
            foreach (var row in tree)
            {
                Outcome result;
                using (var held = HeldProcess.Open(row, out result))
                    if (held != null) Check(held.End() != Outcome.Denied && held.Exited(3000), "End every member");
            }
            Check(parent.WaitForExit(3000) && last.WaitForExit(3000), "Tree ended");
        }
        Func<int, int, long, ProcessRow> make = (pid, from, at) => new ProcessRow { Name = "p" + pid, Pid = pid, Parent = from, Started = at };
        var set = new[] { make(100, 300, 50), make(200, 100, 60), make(300, 200, 70), make(400, 100, 40), make(500, 999, 80), make(HeldProcess.Own, 100, 90) };
        Check(HeldProcess.Tree(set[0], set).Select(r => r.Pid).SequenceEqual(new[] { 100, 200, 300 }), "Older, unrelated, looping and own processes stay out");
    }
    static void Windows()
    {
        var app = Start("window");
        app.StandardOutput.ReadLine();
        Thread.Sleep(300);
        var rows = Rows();
        AppWindows.Mark(rows);
        var row = rows.Single(r => r.Pid == app.Id);
        Check(row.Window && !row.Hung && !rows.Single(r => r.Pid == HeldProcess.Own).Window, "Open window found");
        Outcome result;
        using (var held = HeldProcess.Open(row, out result)) Check(AppWindows.Close(held) == Outcome.Done, "Close request");
        Check(app.WaitForExit(5000) && app.ExitCode == 0, "App closed by itself");
        var quiet = Start("wait");
        using (var held = HeldProcess.Open(Row(quiet.Id), out result)) Check(AppWindows.Close(held) == Outcome.NoWindow && held.End() == Outcome.Done, "No window to close");
        var stuck = Start("hang");
        stuck.StandardOutput.ReadLine();
        for (int i = 0; i < 40 && !row.Hung; i++)
        {
            Thread.Sleep(500);
            rows = Rows();
            AppWindows.Mark(rows);
            row = rows.Single(r => r.Pid == stuck.Id);
        }
        Check(row.Hung, "Not responding");
        using (var held = HeldProcess.Open(row, out result)) Check(held.End() == Outcome.Done && held.Exited(3000), "End a stuck app");
    }
    static void Commands()
    {
        Check(typeof(HeldProcess).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Concat(typeof(AppWindows).GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            .Where(m => m.IsDefined(typeof(DllImportAttribute), false))
            .All(m => m.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>().Paths == DllImportSearchPath.System32), "System32 imports");
        var child = Start("wait");
        Outcome result;
        using (var held = HeldProcess.Open(Row(child.Id), out result))
        {
            var ask = HeldProcess.Elevated(new[] { held, held });
            Check(ask.FileName == Path.Combine(Environment.SystemDirectory, "taskkill.exe") && File.Exists(ask.FileName) && ask.Verb == "runas" && ask.UseShellExecute, "Windows asks, and runs its own tool");
            Check(ask.Arguments == "/F /PID " + child.Id + " /PID " + child.Id, "Only these processes, never a tree");
            held.End();
        }
        string windows = Environment.GetEnvironmentVariable("windir"), notes = windows + "\\win.ini";
        var run = MonitorForm.Command(" notepad  a b.txt ", false);
        Check(run.FileName == "notepad" && run.Arguments == "a b.txt" && run.Verb == "" && run.UseShellExecute, "Program and arguments");
        run = MonitorForm.Command("\"%windir%\\notepad.exe\" \"x y\"", true);
        Check(run.FileName == windows + "\\notepad.exe" && run.Arguments == "\"x y\"" && run.Verb == "runas", "Quoted program as administrator");
        Check(MonitorForm.Command("%windir%\\win.ini", false).FileName == notes && MonitorForm.Command("https://200iqworks.com", false).Arguments == "", "Document and website");
        string program = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Check(MonitorForm.Command(program, false).FileName == program, "Folder with a space");
        Check(Dashboard.Describe(Path.Combine(Environment.SystemDirectory, "notepad.exe")).Contains("Microsoft"), "Product and company");
        Check(new[] { "", "C:", "C:\\none\\none.exe", "C:\\a.txt:hidden.exe", "C:\\a|b.exe", "C:\\" + new string('a', 400), "\\\\server\\share\\a.exe" }.All(p => Dashboard.Describe(p) == ""), "Odd program paths");
        TextBox box;
        CheckBox admin;
        using (var font = new Font("Segoe UI", 10))
        using (var dialog = MonitorForm.RunDialog(font, out box, out admin))
        {
            dialog.PerformLayout();
            var parts = dialog.Controls.Cast<Control>().ToArray();
            Check(parts.All(c => dialog.ClientRectangle.Contains(c.Bounds)) && parts.All(c => parts.All(o => o == c || !o.Bounds.IntersectsWith(c.Bounds))), "Dialog controls fit and stay apart");
            Check(parts.Where(c => c != box).All(c => TextRenderer.MeasureText(c.Text, c.Font).Width + (c == admin ? 22 : 0) <= c.Width), "Dialog words fit");
            Check(!admin.Checked && dialog.AcceptButton != null && dialog.CancelButton != null, "Administrator is never the default");
        }
        var shares = new Dictionary<int, double>();
        foreach (var pair in new Dictionary<string, double> { { "pid_12_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20 }, { "pid_12_luid_0x0_0x1_phys_0_eng_3_engtype_Copy", 35 }, { "pid_9_luid_0x0_0x1_phys_0_eng_0_engtype_3D", double.NaN }, { "pid_x_luid_0", 5 }, { "luid_0", 5 }, { "", 1 } })
            WindowsEngines.Share(shares, pair.Key, pair.Value);
        Check(shares.Count == 1 && shares[12] == 35, "Busiest engine for each process");
    }
    static void SignIn()
    {
        string path = @"Software\BillyMonitorTest-" + Guid.NewGuid().ToString("N"), folder = Path.Combine(Path.GetTempPath(), path.Substring(9));
        Directory.CreateDirectory(folder);
        try
        {
            using (var root = Registry.CurrentUser.CreateSubKey(path))
            using (var all = root.CreateSubKey("machine"))
            {
                using (var run = root.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    run.SetValue("Notes", "\"C:\\Program Files\\Notes\\notes.exe\" --token secret");
                    run.SetValue("Chat\u202e", "C:\\Apps\\chat.exe --quiet");
                }
                using (var run = all.CreateSubKey(@"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")) run.SetValue("Audio", "audio.exe /start");
                File.WriteAllText(Path.Combine(folder, "Tool.lnk"), "");
                var list = StartupEntry.Read(root, all, folder, folder + "-none");
                Check(list.Select(e => e.Name).SequenceEqual(new[] { "Audio", "Chat\ufffd", "Notes", "Tool" }) && list.All(e => e.Enabled), "Every place Windows looks");
                Check(list[2].Program == @"C:\Program Files\Notes\notes.exe" && list[1].Program == @"C:\Apps\chat.exe", "Program without its arguments");
                Check(list[0].Everyone && !list[0].Set(false) && list[0].Enabled, "Entries for everyone stay as they are");
                foreach (int i in new[] { 1, 2, 3 })
                {
                    Check(list[i].Set(false) && !StartupEntry.Read(root, all, folder, "")[i].Enabled, "Turn off");
                    Check(list[i].Set(true) && StartupEntry.Read(root, all, folder, "")[i].Enabled, "Turn on again");
                }
                list[2].Set(false);
                using (var marks = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"))
                {
                    var mark = (byte[])marks.GetValue("Notes");
                    Check(mark.Length == 12 && mark[0] == 3 && Math.Abs((DateTime.UtcNow - DateTime.FromFileTimeUtc(BitConverter.ToInt64(mark, 4))).TotalMinutes) < 5, "Same mark as Task Manager");
                }
                using (var run = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) Check(run.ValueCount == 2 && File.Exists(Path.Combine(folder, "Tool.lnk")), "Nothing removed");
            }
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
            Directory.Delete(folder, true);
        }
        Check(StartupEntry.Target("") == "" && StartupEntry.Target(null) == "" && StartupEntry.Target("\"C:\\a b") == "C:\\a b" && StartupEntry.Target("rundll32 x") == "rundll32", "Odd command lines");
        Check(StartupEntry.Read() != null, "Read this account");
    }
    static void Choices()
    {
        using (var d = new Dashboard())
        using (var image = new Bitmap(1400, 1030))
        using (var g = Graphics.FromImage(image))
        {
            Func<int, long, Snapshot> sample = (second, birth) => new Snapshot { time = new DateTime(2027, 1, 2, 9, 0, 0).AddSeconds(second),
                procs = new ProcessSample { Count = 60, Rows = Enumerable.Range(1, 60).Select(i => new ProcessRow { Name = "Task" + i, Pid = 9000000 + i, Started = birth, Cpu = (i * 7 + second * 13) % 60, Gpu = i % 9, Window = i % 10 == 0, Hung = i == 20 }).ToArray() } };
            d.Accept(sample(0, 5));
            d.Accept(sample(1, 5));
            d.GoTo(2);
            d.Render(g, 1400, 1030);
            Check(d.visible.Count == d.shown && d.keys.Contains("row0") && d.keys.Contains("runnew") && !d.keys.Contains("endtask"), "Rows can be chosen");
            d.Choose(d.visible[3]);
            int pid = d.Chosen.Pid;
            d.Render(g, 1400, 1030);
            Check(d.keys.Contains("endtask") && d.labels["row3"].EndsWith(", selected") && d.keys.Count(k => d.labels[k].EndsWith(", selected")) == 1, "One chosen row");
            d.steadyRows = false;
            for (int i = 2; i < 12; i++)
            {
                d.Accept(sample(i, 5));
                d.Render(g, 1400, 1030);
                Check(d.Chosen.Pid == pid, "The choice follows the process, not the row");
            }
            d.SortBy(1);
            d.Choose(null);
            for (int i = 0; i < 45; i++) d.MoveChoice(1);
            d.Render(g, 1400, 1030);
            Check(d.Chosen.Pid == 9000000 + 45 && d.keys.Any(k => d.labels[k].EndsWith(", selected")), "Arrow keys keep the choice in view");
            d.MoveChoice(-100);
            Check(d.Chosen.Pid == 9000001 && d.offset == 0, "First row");
            d.appsOnly = true;
            Check(d.DisplayRows(true).Length == 6, "Only apps with a window");
            d.MoveChoice(0);
            Check(d.Chosen.Pid == 9000001, "A hidden choice is never swapped for another process");
            d.appsOnly = false;
            d.SortBy(6);
            Check(d.Sorted(true)[0].Gpu == 8, "Sort by graphics use");
            Check(d.Details(d.Chosen).Contains("Process ID  9000001"), "Details");
            d.prefs.HideNames = true;
            d.Render(g, 1400, 1030);
            Check(d.Chosen == null && d.visible.Count == 0 && !d.keys.Any(k => k.StartsWith("row") || k == "endtask" || k == "runnew"), "Masked names turn the controls off");
            d.startup = new List<StartupEntry> { new StartupEntry { Name = "Secret app", Program = "x", Enabled = true } };
            d.page = Dashboard.StartupPage;
            d.Render(g, 1400, 1030);
            Check(!d.keys.Any(k => k.StartsWith("logon") || d.labels[k].Contains("Secret")), "Masked startup list");
            d.prefs.HideNames = false;
            d.Accept(sample(12, 6));
            Check(d.Chosen == null, "A later process with the same number is not the choice");
        }
    }
    static void Signal()
    {
        bool first;
        string name = InstanceSignal.Name();
        var rules = new EventWaitHandleSecurity();
        rules.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User, EventWaitHandleRights.FullControl, AccessControlType.Deny));
        using (new EventWaitHandle(false, EventResetMode.AutoReset, name, out first, rules))
        using (var second = InstanceSignal.Open(out first)) Check(second == null && !first, "A copy run by an administrator does not crash this one");
    }

    // The real window, off screen, with its own settings folder. Another thread answers its dialogs.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string title);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    static void Answer(int button, string title = "End task", Action first = null)
    {
        new Thread(delegate()
        {
            for (int i = 0; i < 400; i++, Thread.Sleep(25))
            {
                IntPtr dialog = IntPtr.Zero;
                while ((dialog = FindWindowEx(IntPtr.Zero, dialog, "#32770", title)) != IntPtr.Zero)
                {
                    int pid;
                    GetWindowThreadProcessId(dialog, out pid);
                    if (pid != HeldProcess.Own) continue;
                    Thread.Sleep(100);
                    if (first != null) first();
                    SendMessage(dialog, 0x111, (IntPtr)button, IntPtr.Zero);
                    return;
                }
            }
        }) { IsBackground = true }.Start();
    }
    static void Wait(Func<bool> done, string name)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.ElapsedMilliseconds > 15000) throw new Exception(name);
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }
    static void Interface()
    {
        var child = Start("wait");
        using (var window = new MonitorForm())
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var ui = (Dashboard)typeof(MonitorForm).GetField("ui", hidden).GetValue(window);
            var key = typeof(MonitorForm).GetMethod("ProcessCmdKey", hidden);
            Action<Keys> press = k => key.Invoke(window, new object[] { new Message(), k });
            Action<string> trigger = k => typeof(MonitorForm).GetMethod("Trigger", hidden).Invoke(window, new object[] { k });
            window.Location = new Point(-32000, -32000);
            window.ShowInTaskbar = false;
            window.Show();
            window.Location = new Point(-32000, -32000);
            window.ClientSize = new Size(1400, 1030);
            press(Keys.D3);
            Check(ui.page == 2, "Processes page");
            ui.query = child.Id.ToString();
            Wait(delegate { return ui.visible.Any(r => r.Pid == child.Id) && ui.data.cpu.Count > 2; }, "Child listed");
            trigger("row" + ui.visible.FindIndex(r => r.Pid == child.Id));
            Check(ui.Chosen.Pid == child.Id && String.Equals(ui.location, me, StringComparison.OrdinalIgnoreCase), "Chosen with its file");
            Answer(2);
            press(Keys.Delete);
            Check(!child.HasExited && ui.Chosen != null, "Cancel leaves it running");
            Answer(1);
            press(Keys.Delete);
            Check(child.WaitForExit(3000) && ui.notice.StartsWith("Ended "), "Delete ends it after a yes");
            Wait(delegate { return ui.Chosen == null; }, "Row goes away");
            Check(window.AccessibleDescription.StartsWith("Ended "), "Result told to screen readers");
            press(Keys.V);
            Check(ui.prefs.HideNames && ui.notice == "" && window.AccessibleDescription == "", "Masking clears the last message");
            press(Keys.Delete);
            press(Keys.V);
            press(Keys.Delete);
            press(Keys.Apps);
            press(Keys.D5);
            Check(ui.page == Dashboard.StartupPage && ui.notice == "", "Startup page");
            press(Keys.Escape);
            Check(ui.page == 0, "Escape returns");
            window.Close();
        }
        Console.WriteLine("ok");
    }

    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool all, IntPtr state, int size, IntPtr before, IntPtr needed);
    // Every item of the right click menu, with real mouse messages in a window on the screen. Clicks, the clipboard
    // and a folder window would get in a person's way, so this part runs on GitHub's test machine only.
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetKernelObjectSecurity(IntPtr handle, int part, byte[] descriptor);
    static void Click(IntPtr window, bool right, int x, int y)
    {
        IntPtr at = (IntPtr)((y << 16) | (x & 0xffff));
        SendMessage(window, right ? 0x204 : 0x201, (IntPtr)(right ? 2 : 1), at);
        SendMessage(window, right ? 0x205 : 0x202, IntPtr.Zero, at);
    }
    static void Refuse(Process child)
    {
        // Ending it or changing its priority now takes the debug right. This test gives that up, and taskkill turns it on.
        IntPtr token;
        Check(OpenProcessToken((IntPtr)(-1), 0x28, out token) && AdjustTokenPrivileges(token, true, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero), "Give up the debug right");
        var rules = new RawSecurityDescriptor("D:(D;;0x201;;;WD)(A;;GA;;;WD)");
        var bytes = new byte[rules.BinaryLength];
        rules.GetBinaryForm(bytes, 0);
        Check(SetKernelObjectSecurity(child.Handle, 4, bytes), "Protect the helper");
    }
    // GitHub's machine opens the folder but never marks the file, whichever way Windows is asked, so only the folder is checked.
    static bool FolderShown(string folder)
    {
        Func<object, string, BindingFlags, object[], object> ask = (o, name, kind, with) => o.GetType().InvokeMember(name, kind, null, o, with);
        var windows = ask(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")), "Windows", BindingFlags.InvokeMethod, null);
        for (int i = 0; i < (int)ask(windows, "Count", BindingFlags.GetProperty, null); i++)
        {
            var one = ask(windows, "Item", BindingFlags.InvokeMethod, new object[] { i });
            if (one == null) continue;
            string url = (string)ask(one, "LocationURL", BindingFlags.GetProperty, null);
            if (String.IsNullOrEmpty(url) || !String.Equals(new Uri(url).LocalPath, folder, StringComparison.OrdinalIgnoreCase)) continue;
            ask(one, "Quit", BindingFlags.InvokeMethod, null);
            return true;
        }
        return false;
    }
    static void Menu()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        using (var window = new MonitorForm())
        {
            var ui = (Dashboard)typeof(MonitorForm).GetField("ui", hidden).GetValue(window);
            var field = typeof(MonitorForm).GetField("taskMenu", hidden);
            window.Show();
            window.TopMost = true;
            window.Location = new Point(0, 0);
            window.ClientSize = new Size(1000, 720);
            typeof(MonitorForm).GetMethod("ProcessCmdKey", hidden).Invoke(window, new object[] { new Message(), Keys.D3 });
            Func<int, ContextMenuStrip> open = delegate(int pid)
            {
                ui.query = pid.ToString();
                Wait(delegate { return ui.visible.Any(r => r.Pid == pid) && ui.data.cpu.Count > 2; }, "Helper listed");
                var place = ui.buttons["row" + ui.visible.FindIndex(r => r.Pid == pid)];
                Click(window.Handle, true, (int)((place.Left + 60) * ui.scale), (int)((place.Top + place.Height / 2) * ui.scale));
                var menu = (ContextMenuStrip)field.GetValue(window);
                Check(ui.Chosen != null && ui.Chosen.Pid == pid && menu != null && menu.Visible, "A right click chooses the row and opens its menu");
                Check(Screen.FromControl(window).Bounds.Contains(menu.Bounds), "The menu stays on the screen");
                return menu;
            };
            Action<ToolStripDropDown, string> pick = delegate(ToolStripDropDown menu, string text)
            {
                var item = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == text);
                Check(item.Enabled, text + " is on");
                Click(menu.Handle, false, item.Bounds.Left + item.Bounds.Width / 2, item.Bounds.Top + item.Bounds.Height / 2);
                Application.DoEvents();
            };
            var child = Start("wait");
            var all = open(child.Id);
            Check(all.Items.OfType<ToolStripMenuItem>().Select(i => i.Text).SequenceEqual(new[] { "End task", "End process tree", "Close window", "Priority", "Open file location", "Copy details", "Run new task\u2026" }), "Menu items");
            Check(all.Items.OfType<ToolStripMenuItem>().Where(i => !i.Enabled).Select(i => i.Text).SequenceEqual(new[] { "Close window" }), "No window to close");
            foreach (var step in new[] { Tuple.Create("Below normal", ProcessPriorityClass.BelowNormal), Tuple.Create("High", ProcessPriorityClass.High), Tuple.Create("Normal", ProcessPriorityClass.Normal) })
            {
                var levels = (ToolStripMenuItem)open(child.Id).Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Priority");
                child.Refresh();
                Check(levels.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Checked).Text.Replace(" ", "").Equals(child.PriorityClass.ToString(), StringComparison.OrdinalIgnoreCase), "The current priority has the check mark");
                levels.ShowDropDown();
                pick(levels.DropDown, step.Item1);
                child.Refresh();
                Check(child.PriorityClass == step.Item2 && ui.notice.EndsWith(step.Item1.ToLowerInvariant() + " priority."), "Priority " + step.Item1);
            }
            pick(open(child.Id), "Copy details");
            Check(Clipboard.GetText().Contains("Process ID  " + child.Id) && Clipboard.GetText().Contains(me) && ui.notice == "Details copied.", "Copy details");
            pick(open(child.Id), "Open file location");
            Wait(delegate { return FolderShown(Path.GetDirectoryName(me)); }, "The folder opens");
            Answer(2);
            pick(open(child.Id), "End task");
            Check(!child.HasExited, "Cancel leaves it running");
            Answer(1);
            pick(open(child.Id), "End task");
            Check(child.WaitForExit(3000) && ui.notice.StartsWith("Ended "), "End task");

            // One child starts after the menu is open, and another while the question is.
            var parent = Start("later");
            using (var go = new EventWaitHandle(false, EventResetMode.AutoReset, "BillyMonitorTest-" + parent.Id))
            {
                parent.StandardOutput.ReadLine();
                var menu = open(parent.Id);
                go.Set();
                using (var early = Process.GetProcessById(Int32.Parse(parent.StandardOutput.ReadLine())))
                {
                    Process late = null;
                    Answer(1, "End process tree", delegate { go.Set(); late = Process.GetProcessById(Int32.Parse(parent.StandardOutput.ReadLine())); started.Add(late); });
                    pick(menu, "End process tree");
                    Check(parent.WaitForExit(3000) && early.WaitForExit(3000), "End process tree, with a child the table had not shown yet");
                    Check(!late.HasExited && ui.notice.EndsWith(" and 1 it started. 1 more started since then and is still running."), "A child nobody was asked about: " + ui.notice);
                }
            }
            var app = Start("window");
            app.StandardOutput.ReadLine();
            ui.query = app.Id.ToString();
            Wait(delegate { return ui.visible.Any(r => r.Pid == app.Id && r.Window); }, "Window noticed");
            pick(open(app.Id), "Close window");
            Check(app.WaitForExit(5000) && app.ExitCode == 0 && ui.notice.StartsWith("Asked the app to close."), "Close window");

            var before = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(me)).Select(p => p.Id).ToArray();
            var typist = new System.Windows.Forms.Timer { Interval = 100, Enabled = true };
            typist.Tick += delegate
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Run new task");
                if (dialog == null) return;
                typist.Stop();
                dialog.Controls.OfType<TextBox>().Single().Text = "\"" + me + "\" wait";
                dialog.AcceptButton.PerformClick();
            };
            var host = Start("wait");
            pick(open(host.Id), "Run new task\u2026");
            Process fresh = null;
            Wait(delegate { return (fresh = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(me)).FirstOrDefault(p => !before.Contains(p.Id) && p.Id != host.Id)) != null; }, "Run new task");
            started.Add(fresh);

            // A helper that refuses, as a program run by an administrator would. Windows' own tool has to end it.
            Refuse(host);
            var refused = (ToolStripMenuItem)open(host.Id).Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Priority");
            refused.ShowDropDown();
            pick(refused.DropDown, "Low");
            Check(ui.notice.StartsWith("Windows did not allow that"), "Priority refused");
            Answer(1);
            Answer(2, "Administrator needed");
            pick(open(host.Id), "End task");
            Check(!host.HasExited && ui.notice.EndsWith(" is still running."), "No leaves it running");
            Answer(1);
            Answer(1, "Administrator needed");
            pick(open(host.Id), "End task");
            Check(host.WaitForExit(6000) && ui.notice.StartsWith("Ended "), "Windows' own tool ends it after two yeses");

            var core = open(Rows().First(r => r.Name == "csrss").Pid);
            Check(core.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled).Select(i => i.Text).SequenceEqual(new[] { "Copy details", "Run new task\u2026" }), "Nothing can be done to a core Windows process");
            core.Close();
            window.Close();
        }
        Console.WriteLine("Right click menu checks passed: " + checks);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        string mode = args.FirstOrDefault() ?? "";
        if (mode == "wait") { Thread.Sleep(60000); return 0; }
        if (mode == "tree")
        {
            Console.WriteLine(Start("wait").Id);
            Thread.Sleep(60000);
            return 0;
        }
        if (mode == "later")
        {
            using (var go = new EventWaitHandle(false, EventResetMode.AutoReset, "BillyMonitorTest-" + HeldProcess.Own))
            {
                Console.WriteLine("ready");
                while (go.WaitOne(60000)) Console.WriteLine(Start("wait").Id);
            }
            return 0;
        }
        if (mode == "window" || mode == "hang")
        {
            using (var form = new Form { Text = "Billy's Monitor test", StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) })
            {
                form.Shown += delegate
                {
                    form.Location = new Point(-32000, -32000);
                    Console.WriteLine("ready");
                    if (mode == "hang") form.BeginInvoke((Action)delegate { Thread.Sleep(60000); });
                };
                var limit = new System.Windows.Forms.Timer { Interval = 60000, Enabled = true };
                limit.Tick += delegate { form.Close(); };
                Application.Run(form);
            }
            return 0;
        }
        if (mode == "interface" || mode == "menu")
        {
            try { if (mode == "menu") Menu(); else Interface(); return 0; }
            catch (Exception e) { Console.WriteLine((e.InnerException ?? e).ToString()); return 1; }
            finally { foreach (var child in started) if (!child.HasExited) child.Kill(); }
        }
        string home = Path.Combine(Path.GetTempPath(), "BillyMonitorTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Choices();
            Commands();
            SignIn();
            Signal();
            Lifetime();
            Trees();
            Windows();
            var test = Start("interface", home);
            string said = test.StandardOutput.ReadToEnd();
            Check(test.WaitForExit(5000) && test.ExitCode == 0, "Window test: " + said);
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            {
                test = Start("menu", home);
                said = test.StandardOutput.ReadToEnd();
                Console.Write(said);
                Check(test.WaitForExit(5000) && test.ExitCode == 0, "Menu test: " + said);
            }
        }
        finally
        {
            foreach (var child in started) if (!child.HasExited) child.Kill();
            if (Directory.Exists(home)) Directory.Delete(home, true);
        }
        Console.WriteLine("Task tests passed: " + checks);
        return 0;
    }
}
