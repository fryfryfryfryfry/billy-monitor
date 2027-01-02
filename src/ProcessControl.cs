using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Billy
{
    internal enum Outcome { Done, Gone, Denied, Windows, Self, NoWindow }

    // Windows reuses process numbers. This handle pins one process, checked by its start
    // time, so a command can never reach a later process with the same number.
    internal sealed class HeldProcess : IDisposable
    {
        const uint TerminateRight = 1, SetInformation = 0x200, QueryLimited = 0x1000, Synchronize = 0x100000;
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(SafeProcessHandle process, uint code);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern uint GetPriorityClass(SafeProcessHandle process);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        static extern bool SetPriorityClass(SafeProcessHandle process, uint priority);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref uint length);

        internal static readonly int Own = OwnId();
        static int OwnId()
        {
            using (var self = Process.GetCurrentProcess()) return self.Id;
        }
        readonly SafeProcessHandle handle;
        internal readonly ProcessRow Row;
        HeldProcess(SafeProcessHandle handle, ProcessRow row)
        {
            this.handle = handle;
            Row = row;
        }
        public void Dispose() { handle.Dispose(); }

        internal static HeldProcess Open(ProcessRow row, out Outcome result)
        {
            result = row.Pid == Own ? Outcome.Self : Outcome.Windows;
            if (row.Pid == Own || row.Pid <= 4 || row.Started <= 0) return null;
            var handle = OpenProcess(QueryLimited | Synchronize, false, row.Pid);
            if (handle.IsInvalid)
            {
                // 87 is an unknown process number. Anything else is a process Windows keeps to itself.
                if (Marshal.GetLastWin32Error() == 87) result = Outcome.Gone;
                handle.Dispose();
                return null;
            }
            var held = new HeldProcess(handle, row);
            long created, exited, kernel, user;
            bool critical;
            if (!GetProcessTimes(handle, out created, out exited, out kernel, out user) || created != row.Started || held.Exited(0))
                result = Outcome.Gone;
            else if (!IsProcessCritical(handle, out critical) || critical || IsCore(row.Name, held.FilePath))
                result = Outcome.Windows;
            else
            {
                result = Outcome.Done;
                return held;
            }
            held.Dispose();
            return null;
        }
        // Windows restarts or signs out if one of these ends, yet does not mark them all as critical.
        // The folder matters, because malware likes to borrow these names.
        static readonly string[] core = { "csrss", "lsass", "services", "smss", "wininit", "winlogon" };
        internal static bool IsCore(string name, string path)
        {
            return core.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                String.Equals(path, Path.Combine(Environment.SystemDirectory, name + ".exe"), StringComparison.OrdinalIgnoreCase);
        }
        internal bool Exited(int milliseconds) { return WaitForSingleObject(handle, (uint)milliseconds) == 0; }

        Outcome Use(uint right, Func<SafeProcessHandle, bool> action)
        {
            if (Exited(0)) return Outcome.Gone;
            using (var allowed = OpenProcess(right, false, Row.Pid))
                return !allowed.IsInvalid && action(allowed) ? Outcome.Done : Exited(0) ? Outcome.Gone : Outcome.Denied;
        }
        internal Outcome End() { return Use(TerminateRight, h => TerminateProcess(h, 1)); }
        internal Outcome SetPriority(uint priority) { return Use(SetInformation, h => SetPriorityClass(h, priority)); }
        internal uint Priority { get { return GetPriorityClass(handle); } }

        internal string FilePath
        {
            get
            {
                var path = new StringBuilder(32768);
                uint length = (uint)path.Capacity;
                return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : "";
            }
        }

        // The process and everything it started, from one snapshot. A child is always younger than its parent.
        internal static List<ProcessRow> Tree(ProcessRow root, ProcessRow[] rows)
        {
            var tree = new List<ProcessRow> { root };
            for (int i = 0; i < tree.Count; i++)
                tree.AddRange(rows.Where(r => r.Parent == tree[i].Pid && r.Started >= tree[i].Started && r.Pid != Own && !tree.Contains(r)));
            return tree;
        }

        // Billy's Monitor never runs as administrator itself. Windows asks first, then its own
        // taskkill ends exactly these processes while their handles are still held here.
        internal static ProcessStartInfo Elevated(IEnumerable<HeldProcess> targets)
        {
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                "/F" + String.Concat(targets.Select(t => " /PID " + t.Row.Pid)))
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        }
        internal static Outcome EndElevated(IEnumerable<HeldProcess> targets)
        {
            try
            {
                using (var tool = Process.Start(Elevated(targets)))
                    if (tool != null) tool.WaitForExit(5000);
                return targets.All(t => t.Exited(500)) ? Outcome.Done : Outcome.Denied;
            }
            catch (Win32Exception) { return Outcome.Denied; } // No was the answer.
        }
    }

    // Top level windows a person can see, as the taskbar would list them.
    internal static class AppWindows
    {
        delegate bool Visitor(IntPtr window, IntPtr state);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern bool EnumWindows(Visitor visit, IntPtr state);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr window, uint relation);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern IntPtr GetShellWindow();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int GetWindowLong(IntPtr window, int index);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window, out int pid);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")]
        static extern bool IsHungAppWindow(IntPtr window);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", EntryPoint = "PostMessageW")]
        static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        static void Visit(Action<IntPtr, int> accept)
        {
            IntPtr shell = GetShellWindow();
            Visitor visit = delegate(IntPtr window, IntPtr state)
            {
                int pid, cloaked;
                // Skip the desktop itself, owned dialogs, tool windows and windows parked by Windows.
                if (window != shell && IsWindowVisible(window) && GetWindow(window, 4) == IntPtr.Zero &&
                    (GetWindowLong(window, -20) & 0x80) == 0 &&
                    (DwmGetWindowAttribute(window, 14, out cloaked, 4) != 0 || cloaked == 0) &&
                    GetWindowThreadProcessId(window, out pid) != 0) accept(window, pid);
                return true;
            };
            EnumWindows(visit, IntPtr.Zero);
        }
        internal static void Mark(ProcessRow[] rows)
        {
            var hung = new Dictionary<int, bool>();
            Visit(delegate(IntPtr window, int pid)
            {
                bool before;
                hung.TryGetValue(pid, out before);
                hung[pid] = before || IsHungAppWindow(window);
            });
            foreach (var row in rows)
                row.Window = hung.TryGetValue(row.Pid, out row.Hung);
        }
        // The same request as the window's own close button. The app can still ask to save.
        internal static Outcome Close(HeldProcess target)
        {
            int found = 0, sent = 0;
            Visit(delegate(IntPtr window, int pid)
            {
                if (pid != target.Row.Pid) return;
                found++;
                if (PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero)) sent++;
            });
            return found == 0 ? Outcome.NoWindow : sent == found ? Outcome.Done : Outcome.Denied;
        }
    }
}
