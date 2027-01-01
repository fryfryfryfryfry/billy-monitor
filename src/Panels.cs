using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Billy
{
    internal partial class Dashboard
    {
        internal static readonly string[] Pages = { "Overview", "CPU cores", "Processes", "Timeline" };
        internal static readonly string[] Themes = { "System", "Light", "Dark" };
        internal static readonly int[] Limits = { 70, 80, 90, 95, 100 };
        internal string Label(string key)
        {
            switch (key)
            {
            case "pause":
                return paused ? "Resume live readings (Space)" : "Pause live readings (Space)";
            case "compact":
                return compact ? "Return to dashboard (M)" : "Compact view (M)";
            case "settings":
                return "Settings and appearance (Ctrl+,)";
            case "pin":
                return pinned ? "Unpin " + MonitorForm.ProductTitle + " from the top (P)" : "Keep " + MonitorForm.ProductTitle + " on top (P)";
            case "period":
                return "Chart history, " + (prefs.History == 60 ? "1 minute" : (prefs.History / 60) + " minutes") +
                    " (H)";
            case "expand":
                return "Explore logical processors";
            case "all":
                return "View all processes";
            case "bycpu":
                return "Processes by CPU";
            case "bymem":
                return "Processes by working set";
            case "bydisk":
                return "Processes by read I/O, including devices";
            case "bynet":
                return "Explore network history";
            case "search":
                return "Filter processes by name or PID (Ctrl+F)";
            case "prev":
                return "Previous rows";
            case "next":
                return "Next rows";
            }
            if (key.StartsWith("sort"))
                return "Sort by " + fields[key[4] - '0'];
            if (key.StartsWith("chart."))
                return "Inspect this sample in Timeline";
            return key;
        }
        void Pill(
            string key, string title, float x, float y, float w, float h, bool chosen = false, string label = null)
        {
            Bind(key, x, y, w, h, label ?? title);
            Box(x, y, w, h, 10,
                chosen             ? active
                    : hover == key ? roll
                                   : fill,
                chosen ? blue : edge, chosen ? 1.6f : 1f);
            Text(title, x + w / 2, y + h / 2 - 1, 16, chosen ? blue : white, 1, 1, w - 8);
        }
        void Choice(
            string key, string title, string detail, float x, float y, float w, string[] choices, int current)
        {
            Text(title, x, y, 19, white, 1);
            Text(detail, x, y + 29, 15, dim, 0, 0, w);
            float full = (w + 8) / choices.Length;
            for (int i = 0; i < choices.Length; i++)
                Pill(key + i, choices[i], x + full * i, y + 54, full - 8, 50, i == current,
                    title + ", " + choices[i] + (i == current ? ", selected" : ""));
        }
        void Settings()
        {
            float y = head + 28, w = (W - 2 * margin - gap) / 2, h = H - y - 55;
            float l = margin + 28, r = l + w + gap, room = w - 56;
            Card(margin, y, w, h, blue);
            Card(margin + w + gap, y, w, h, mint);
            Text("Appearance", l, y + 41, 28, white, 1);
            Text("Readings", r, y + 41, 28, white, 1);
            float step = (h - 160) / 5;
            float top = y + 103;
            Choice("theme", "Theme",
                highContrast ? "Windows contrast colors are active."
                             : "System follows your Windows app colors. Press T to cycle.",
                l, top, room, Themes, prefs.Theme);
            Choice("start", "Opening page", "Choose your full dashboard at launch.", l, top + step, room, Pages,
                prefs.StartPage);
            Choice("layout", "Window", "Press M to switch layouts. Press P to keep this window on top.", l,
                top + 2 * step, room, new[] { "Dashboard", "Compact" }, prefs.Compact ? 1 : 0);
            Choice("remember", "Remember position", "Reopen on the same display when available.", l, top + 3 * step,
                room, new[] { "Center", "Remember" }, prefs.Remember ? 1 : 0);
            Choice("hide", "Screen sharing", "Mask process names, IDs and network labels. Shortcut V.", l,
                top + 4 * step, room, new[] { "Show names", "Mask names" }, prefs.HideNames ? 1 : 0);
            Choice("speed", "Refresh interval", "Changing the interval starts a new history.", r, top, room,
                new[] { "1 second", "2 seconds", "5 seconds" },
                prefs.Interval == 1       ? 0
                    : prefs.Interval == 2 ? 1
                                          : 2);
            Choice("limit", "Highlight high usage", "Mark CPU, GPU or memory samples at this level in Timeline.", r,
                top + step, room, Limits.Select(i => i + "%").ToArray(), Array.IndexOf(Limits, prefs.Threshold));
            Choice("gpu", "GPU monitoring", "Turning this off skips GPU queries and restarts history.", r,
                top + step * 2, room, new[] { "Off", "On" }, prefs.ShowGpu ? 1 : 0);
            Choice("temp", "Temperature", "CPU temperature needs a recent compatible HWiNFO feed.", r,
                top + step * 3, room, new[] { "Celsius", "Fahrenheit" }, prefs.Fahrenheit ? 1 : 0);
            Choice("units", "Network speed", "Use decimal bits or binary bytes per second.", r, top + step * 4,
                room, new[] { "Bits / s", "Bytes / s" }, prefs.NetworkBytes ? 1 : 0);
            Pill("summary", "Summary  ·  F2", l, y + h - 65, 166, 46);
            Pill("help", "Shortcuts  ·  F1", l + 176, y + h - 65, 158, 46);
            Pill("motion", prefs.Smooth ? "Motion: Smooth" : "Motion: Steps", l + 344, y + h - 65, 208, 46,
                prefs.Smooth);
            Pill("defaults", "Reset settings", r, y + h - 65, 174, 46);
            if (SupportPage.Offered)
                Pill("support", SupportPage.Title, r + 186, y + h - 65, room - 334, 46, false,
                    SupportPage.Title + " " + SupportPage.Description);
            Pill("back", "Done", r + room - 136, y + h - 65, 136, 46, true);
        }
        internal int Peak()
        {
            double max = data.cpu.Max(span + 1);
            for (int i = 0; i <= span; i++)
                if (data.cpu[i] == max)
                    return i;
            return 0;
        }
        internal string At(int back)
        {
            double t = data.stamps[back];
            return double.IsNaN(t) ? (data.stamps.Count > back ? "Gap" : "Waiting")
                                   : DateTime.FromOADate(t).ToString("HH:mm:ss");
        }
        internal int Viewed
        {
            get {
                return Math.Max(0, Math.Min(span, inspect >= 0 ? inspect : selected));
            }
        }
        string Lead(int i)
        {
            var leader = data.Leader(i);
            return leader == null ? "No measurable CPU leader"
                                  : ProcessName(leader) + "   " + Val(leader.Cpu, "%", "0.0");
        }
        void Timeline()
        {
            int n = span, b = Viewed;
            float l = margin + 24, r = W - l, y = head + 18;
            Card(margin, y, W - margin * 2, 127, blue);
            Reading("time", At(b), l, y + 42, 33, white, 1);
            Text(b == 0 ? (paused ? "Paused" : "Latest sample")
                    : double.IsNaN(data.stamps[b])
                    ? "No sample"
                    : Math.Round((data.stamps[0] - data.stamps[b]) * 86400) + " s earlier",
                l, y + 88, 16, dim);
            Line(l + 167, y + 22, l + 167, y + 106, line);
            Text("Highest CPU share at this sample", l + 195, y + 37, 16, dim);
            var leader = data.Leader(b);
            float leadWidth = Math.Min(544, W - 855);
            Reading("leadName", leader != null ? ProcessName(leader) : "No measurable CPU leader", l + 195, y + 80,
                25, white, 1, 0, leadWidth - 110);
            if (leader != null)
                Reading("leadShare", Val(leader.Cpu, "%", "0.0"), l + 195 + leadWidth, y + 80, 25, white, 1, 2);
            Pill("peak", "CPU peak", r - 396, y + 20, 124, 47);
            Pill("older", "Earlier", r - 262, y + 20, 96, 47);
            Pill("newer", "Later", r - 156, y + 20, 84, 47);
            Pill("latest", "Now", r - 62, y + 20, 64, 47, b == 0 && !paused);
            Text("Select a point to pause. Use the arrow keys to step.", r, y + 93, 15, dim, 0, 2);
            y += 143;
            var lines = new List<Series> { data.cpu, data.gpu, data.memory, data.disk, data.down, data.up };
            string[] labels = { "CPU", "GPU", "Memory", "Disk active", "Download", "Upload" };
            Color[] colors = { blue, purple, mint, amber, sky, mint };
            float x = l + 261, w = r - x - 186;
            int count = prefs.ShowGpu ? 6 : 5;
            float rh = (H - y - 135) / count;
            Card(margin, y, W - margin * 2, H - y - 68, sky);
            int row = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == 1 && !prefs.ShowGpu)
                    continue;
                var a = lines[i];
                double v = a[b];
                Color c = colors[i];
                float top = y + 20 + rh * row++, h = rh - 36, mid = top + rh / 2;
                if (row > 1)
                    Line(l, top, r, top, line);
                Dot(l + 6, mid - 17, 5, c);
                Text(labels[i], l + 23, mid - 18, 19, dim, 1);
                bool warn = i < 3 && v >= prefs.Threshold;
                if (i < 4)
                {
                    Reading("value" + i, Pct(v), l + 90, mid + 16, 25, warn ? amber : white, 1, 2);
                    if (i < 3)
                        Reading("warn" + i, "High", l + 111, mid + 16, 25, warn ? amber : Color.Transparent, 1);
                }
                else
                    RateReading("value" + i, v, l + 124, mid + 16, 25, white, !prefs.NetworkBytes);
                double max = a.Max(n + 1), ceiling = i < 4 ? 100 : Math.Max(1, max);
                float yy = top + 18;
                for (int j = 0; j < 3; j++)
                    Line(x, yy + h * j / 2, x + w, yy + h * j / 2, line);
                for (int j = 0; j <= 8; j++)
                    Line(x + w * j / 8, yy, x + w * j / 8, yy + h, line);
                Plot(a, x, yy, w, h, n + 1, ceiling, c, 2.2f, true, false);
                Bind("chart." + i, x, yy - 10, w, h + 20, "Inspect " + labels[i] + " at " + At(b));
                float marker = x + w - w * b / Math.Max(n, 1);
                if (!collecting)
                    Line(marker, yy - 5, marker, yy + h + 5, dim, 1.5f);
                if (!collecting && !double.IsNaN(v))
                {
                    float at = yy + h - h * (float)Math.Min(1, v / ceiling);
                    Dot(marker, at, 5, c);
                    Dot(marker, at, 2, panel);
                }
                Text("Peak", r, mid - 17, 16, dim, 0, 2);
                if (i < 4)
                    Reading("peak" + i, Pct(max), r, mid + 15, 20, c, 1, 2);
                else
                    RateReading("peak" + i, max, r - 58, mid + 15, 20, c, !prefs.NetworkBytes);
            }
            Reading("from", At(n), x, H - 99, 16, dim);
            Text("High at " + prefs.Threshold + "%   ·", x + w / 2 - 30, H - 99, 15, dim, 1, 2);
            Reading("capacity", data.SampleCount(n).ToString("N0"), x + w / 2 + 14, H - 99, 15, dim, 1, 2);
            Text("samples shown", x + w / 2 + 20, H - 99, 15, dim, 1);
            Reading("to", At(0), x + w, H - 99, 16, dim, 0, 2);
        }
        void Compact()
        {
            g.DrawImage(orb, 8, 8, 40, 40);
            Text(MonitorForm.ProductTitle, 51, 17, W < 390 ? 15.5f : 17, white, 1);
            Text(State, 51, 37, 14, State == "Live" ? mint : amber, 1);
            float pinWidth = W >= 443 ? 119 : 38;
            Control("pause", W - 122 - pinWidth, 28, paused);
            Pin(W - 97 - pinWidth, 28, pinWidth);
            Control("compact", W - 72, 28, true);
            Control("settings", W - 28, 28);
            Line(0, 56, W, 56, line);
            Series[] a = { data.cpu, data.gpu, data.memory, data.disk, data.down };
            string[] names = { "CPU", "GPU", "RAM", "Disk", "Down" };
            Color[] cs = { blue, purple, mint, amber, sky };
            int row = 0;
            float rh = (H - 66) / (prefs.ShowGpu ? 5 : 4);
            for (int i = 0; i < 5; i++)
            {
                if (i == 1 && !prefs.ShowGpu)
                    continue;
                float y = 61 + (row++) * rh;
                if (row > 1)
                    Line(19, y, W - 19, y, line);
                double v = a[i][0];
                Color c = cs[i];
                Dot(21, y + rh / 2, 4, c);
                Text(names[i], 35, y + rh / 2, 16, dim, 1);
                if (i < 4)
                    Reading("compact" + i, Pct(v), 136, y + rh / 2, 18,
                        i < 3 && v >= prefs.Threshold ? amber : white, 1, 2);
                else
                    RateReading("compact" + i, v, W < 420 ? 143 : 154, y + rh / 2, W < 420 ? 15.5f : 18, white,
                        !prefs.NetworkBytes);
                float start = W < 420 ? 189 : 219;
                Plot(a[i], start, y + 10, W - start - 26, rh - 20, span + 1,
                    i < 4 ? 100 : Math.Max(1, a[i].Max(span + 1)), c, 1.8f);
                Bind("mini" + i, 10, y, W - 20, rh, i == 4 ? "Download speed and timeline" : names[i] + " details");
            }
        }
        internal string Summary()
        {
            var v = data.now;
            var s = v.sys;
            var b = new StringBuilder();
            b.AppendLine(State + "  ·  " + At(0) + "  ·  " + prefs.Interval + " s refresh");
            b.AppendLine(
                "CPU  " + Pct(s.Cpu) + "    " + Temp(v.CpuTemp) + "    " + Val(s.ClockMHz / 1000, " GHz", "0.00"));
            if (prefs.ShowGpu)
                b.AppendLine("GPU  " + Pct(v.gpu.Load) + "    " + Temp(v.gpu.Temperature) + "    " + v.gpu.Name);
            b.AppendLine(
                "Memory  " + Memory(s.UsedMiB) + " of " + Memory(s.TotalMiB) + "    " + Pct(data.memory[0]));
            b.AppendLine("System drive  " + Val(v.Free, " GiB free", "N0") + "    " + Pct(s.DiskBusy) + " active");
            b.AppendLine("Disk read  " + Rate(s.DiskRead) + "    Write  " + Rate(s.DiskWrite));
            b.AppendLine("Download  " + Transfer(s.NetDown) + "    Upload  " + Transfer(s.NetUp));
            b.AppendLine("Uptime  " + TimeUp(s.Uptime));
            int j = page == 3 ? Viewed : Peak();
            b.AppendLine();
            b.AppendLine((page == 3 ? "Selected sample" : "CPU peak") + "  " + At(j) + "    " + Pct(data.cpu[j]));
            b.AppendLine("Highest CPU share then    " + Lead(j));
            b.AppendLine();
            if (page == 3)
            {
                if (prefs.ShowGpu)
                    b.AppendLine("GPU  " + Pct(data.gpu[j]));
                b.AppendLine("RAM  " + Pct(data.memory[j]) + "    Disk active  " + Pct(data.disk[j]));
                b.AppendLine("Read  " + Rate(data.reads[j]) + "    Write  " + Rate(data.writes[j]));
                b.AppendLine("Download  " + Transfer(data.down[j]) + "    Upload  " + Transfer(data.up[j]));
            }
            var rows = DisplayRows(page == 2);
            int first = page == 2 ? offset : 0;
            b.AppendLine("Processes now    " + rows.Length + " matches, starting at row " +
                (rows.Length == 0 ? 0 : first + 1));
            foreach (var a in rows.Skip(first).Take(page == 2 ? shown : 30))
                b.AppendLine(ProcessName(a) + (prefs.HideNames ? "" : "  PID " + a.Pid) + "    CPU " +
                    Val(a.Cpu, "%", "0.0") + "    RAM " + Memory(a.MiB));
            return b.ToString().Replace("—", "unavailable");
        }
    }
}
