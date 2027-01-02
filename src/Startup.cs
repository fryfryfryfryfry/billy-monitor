using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace Billy
{
    // One program Windows opens at sign in, with the same on or off mark Task Manager uses.
    internal sealed class StartupEntry
    {
        internal string Name, Program, Switch;
        internal bool Enabled, Everyone;
        RegistryKey root;

        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Marks = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        static readonly RegistryKey user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
                                    machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        internal static List<StartupEntry> Read()
        {
            return Read(user, machine, Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
        }
        internal static List<StartupEntry> Read(RegistryKey user, RegistryKey machine, string own, string shared)
        {
            var list = new List<StartupEntry>();
            Attempt(delegate { Values(list, user, Run, "Run", false); });
            Attempt(delegate { Values(list, machine, Run, "Run", true); });
            Attempt(delegate { Values(list, machine, Run.Replace(@"Software\", @"Software\WOW6432Node\"), "Run32", true); });
            Attempt(delegate { Files(list, user, own, false); });
            Attempt(delegate { Files(list, machine, shared, true); });
            return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static bool Attempt(Action work)
        {
            try { work(); return true; }
            catch (IOException) { }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }
        static void Values(List<StartupEntry> list, RegistryKey root, string path, string kind, bool everyone)
        {
            using (var key = root.OpenSubKey(path))
                if (key != null)
                    foreach (string name in key.GetValueNames())
                        if (name != "") Add(list, root, name, name, Target(key.GetValue(name) as string), kind, everyone);
        }
        static void Files(List<StartupEntry> list, RegistryKey root, string folder, bool everyone)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in new DirectoryInfo(folder).GetFiles())
                if ((file.Attributes & FileAttributes.Hidden) == 0)
                    Add(list, root, Path.GetFileNameWithoutExtension(file.Name), file.Name, "Startup folder", "StartupFolder", everyone);
        }
        static void Add(List<StartupEntry> list, RegistryKey root, string title, string name, string program, string kind, bool everyone)
        {
            bool enabled = true;
            Attempt(delegate
            {
                using (var marks = root.OpenSubKey(Marks + kind))
                {
                    var mark = marks == null ? null : marks.GetValue(name) as byte[];
                    enabled = mark == null || mark.Length == 0 || (mark[0] & 1) == 0;
                }
            });
            list.Add(new StartupEntry { Name = ProcessReader.Clean(title), Program = ProcessReader.Clean(program),
                Switch = kind + "\n" + name, Enabled = enabled, Everyone = everyone, root = root });
        }
        // Show the program only. The rest of a command line can hold private details.
        internal static string Target(string command)
        {
            command = (command ?? "").Trim();
            int end = command.StartsWith("\"") ? command.IndexOf('"', 1) : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (command.StartsWith("\"")) return end > 0 ? command.Substring(1, end - 1) : command.Substring(1);
            if (end >= 0) return command.Substring(0, end + 4);
            return command.Split(' ')[0];
        }
        // Entries for every account need an administrator, so only the person's own can change here.
        internal bool Set(bool on)
        {
            if (Everyone) return false;
            var mark = new byte[12];
            mark[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(mark, 4);
            string[] at = Switch.Split(new[] { '\n' }, 2);
            bool saved = Attempt(delegate
            {
                using (var marks = root.CreateSubKey(Marks + at[0]))
                    marks.SetValue(at[1], mark, RegistryValueKind.Binary);
            });
            if (saved) Enabled = on;
            return saved;
        }
    }

    internal partial class Dashboard
    {
        internal const int StartupPage = 5;
        internal List<StartupEntry> startup = new List<StartupEntry>();
        void Startup()
        {
            float x = margin, y = head + 18, w = W - 2 * margin, h = H - head - 71, l = x + 24, r = x + w - 24;
            Card(x, y, w, h, mint);
            Heading(x, y, "play", "Startup apps", mint, "Programs Windows opens when you sign in");
            Pill("winstart", "Windows startup settings", r - 226, y + 14, 226, 40);
            Box(x + 1, y + 63, w - 2, 36, 0, A(bg, 124));
            Text("Name", l, y + 81, 14.5f, dim, 1);
            Text("Program", l + w * .3f, y + 81, 14.5f, dim, 1);
            Text("At sign in", r - 50, y + 81, 14.5f, dim, 1, 1);
            float body = y + 100, room = h - 164, step = 48;
            matches = prefs.HideNames ? 0 : startup.Count;
            shown = Math.Max(1, (int)(room / step));
            offset = Math.Max(0, Math.Min(offset, matches - shown));
            int count = Math.Min(shown, matches - offset);
            for (int i = 0; i < count; i++)
            {
                var item = startup[offset + i];
                float mid = body + (i + .5f) * step;
                if (i > 0) Line(l, body + i * step, r, body + i * step, A(line, 150));
                Text(item.Name, l, mid, 16, item.Enabled ? white : soft, 1, 0, w * .28f);
                Text(item.Program, l + w * .3f, mid, 15, dim, 0, 0, w * .5f);
                if (item.Everyone)
                    Text((item.Enabled ? "On" : "Off") + " for everyone", r, mid, 15, dim, 0, 2);
                else
                    Pill("logon" + (offset + i), item.Enabled ? "On" : "Off", r - 100, mid - 19, 100, 38, item.Enabled,
                        item.Name + (item.Enabled ? ", opens at sign in. Turn off" : ", does not open at sign in. Turn on"));
            }
            if (count == 0)
                Text(prefs.HideNames ? "Names are hidden. Press V to show them." : "No startup programs found", x + w / 2, body + room / 2, 18, dim, 1, 1);
            Text(notice != "" ? notice : "Changes apply the next time you sign in. Store apps and programs set for everyone are in Windows startup settings.",
                l, y + h - 32, 15, notice != "" ? amber : dim, 0, 0, w - 290);
            if (matches > shown)
            {
                Text("Previous", r - 120, y + h - 32, 16, offset > 0 ? blue : soft, 1, 2);
                Text("Next", r - 12, y + h - 32, 16, offset + count < matches ? blue : soft, 1, 2);
                Bind("prev", r - 207, y + h - 52, 100, 40);
                Bind("next", r - 85, y + h - 52, 90, 40);
            }
        }
    }
}
