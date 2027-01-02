using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
namespace Billy
{
    internal partial class Dashboard
    {
        static readonly string[] fields = { "Name", "PID", "CPU", "Memory", "I/O read", "I/O write", "GPU" };
        // GPU sits beside CPU on screen. Its number stays last so saved sort keys keep their meaning.
        static readonly int[] across = { 0, 1, 2, 6, 3, 4, 5 };
        double Amount(ProcessRow row)
        {
            return order == 2 ? row.Cpu : order == 3 ? row.MiB : order == 4 ? row.ReadBps : order == 5 ? row.WriteBps : row.Gpu;
        }
        int Compare(ProcessRow a, ProcessRow b)
        {
            int result = 0;
            if (order == 0)
                result = String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            else if (order == 1)
                result = a.Pid.CompareTo(b.Pid);
            else
            {
                double ca = Amount(a), cb = Amount(b);
                if (double.IsNaN(ca) != double.IsNaN(cb))
                    return double.IsNaN(ca) ? 1 : -1;
                result = ca.CompareTo(cb);
            }
            if (result == 0)
                return a.Pid.CompareTo(b.Pid);
            return descending ? -result : result;
        }
        public ProcessRow[] Sorted(bool full)
        {
            ProcessRow[] rows = data.now.procs.Rows;
            if (full && !prefs.HideNames && query.Length > 0)
                rows = rows.Where(o => o.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   o.Pid.ToString().Contains(query))
                           .ToArray();
            else
                rows = (ProcessRow[])rows.Clone();
            if (full && appsOnly)
                rows = rows.Where(o => o.Window).ToArray();
            Array.Sort(rows, Compare);
            return rows;
        }
        public void GoTo(int p)
        {
            ResetRanks();
            page = p;
            offset = 0;
            editing = false;
            hover = "";
            focus = "";
            inspect = -1;
            selected = 0;
            notice = "";
            if (p != 2)
                query = "";
            if (p == StartupPage)
                startup = StartupEntry.Read();
        }
        public void SortBy(int idx)
        {
            ResetRanks();
            descending = idx == order ? !descending : idx >= 2;
            order = idx;
            offset = 0;
        }
        public void Scroll(int n)
        {
            if (page == 2 || page == StartupPage)
                offset = Math.Max(0, Math.Min(matches - shown, offset + n));
        }
        void Processes(float x, float y, float w, float h, bool full)
        {
            var rows = DisplayRows(full);
            matches = rows.Length;
            Card(x, y, w, h, C(0x5c8ddd));
            Heading(x, y, "tasks", full ? "Processes" : "Top processes", dim);
            float l = x + 24, r = x + w - 24, dw = w - 48;
            if (full)
                Pill("apps", "Apps", l + 341, y + 15, 90, 36, appsOnly, appsOnly ? "Show every process" : "Show only processes with an open window");
            if (order >= 2)
            {
                float bx = full ? l + 441 : l + 210;
                Pill("steady", steadyRows ? "Sort every 10 s" : "Sort every sample", bx, y + 15, 165, 36,
                    steadyRows,
                    steadyRows ? "Resort every sample instead of every ten seconds"
                               : "Keep row order for ten seconds");
                if (!paused && (!full || dw > 1120))
                    Text("Values every " + prefs.Interval + " s", bx + 181, y + 33, 15, dim);
            }
            if (full && prefs.HideNames)
            {
                Text("Names and IDs hidden   ·   V to show", r, y + 33, 16, mint, 1, 2);
            }
            else if (full)
            {
                Bind("search", r - 370, y + 14, 370, 40);
                Box(r - 370, y + 14, 370, 40, 10, bg, editing ? blue : line);
                Icon("find", r - 348, y + 34, 19, dim);
                string contents = query.Length == 0 && !editing ? "Search by name or PID   (Ctrl+F)"
                                                                : query + (editing ? "|" : "");
                Text(contents, r - 329, y + 33, 16, query.Length == 0 && !editing ? soft : white, 0, 0, 286);
                if (query.Length > 0)
                    Icon("close", r - 20, y + 34, 16, dim);
                Reading("matched", matches.ToString("N0") + (query == "" ? " running" : " found"), l + 150, y + 34,
                    15, dim);
            }
            else
            {
                Bind("all", r - 123, y + 12, 130, 43);
                Text("View all", r - 24, y + 32, 16, hover == "all" ? white : blue, 1, 2);
                Icon("next", r - 6, y + 33, 16, hover == "all" ? white : blue);
            }
            float[] columns = { 0, .285f, .5f, .7f, .845f, .99f, .58f };
            visible.Clear();
            float headY = y + 81;
            Box(x + 1, headY - 18, w - 2, 36, 0, A(bg, 124));
            foreach (int i in across)
            {
                if (i == 6 && !prefs.ShowGpu)
                    continue;
                float xx = l + columns[i] * dw;
                Color color = order == i || hover == "sort" + i ? blue : dim;
                Text(fields[i], xx, headY, 14.5f, color, 1, i == 0 ? 0 : 2);
                if (order == i)
                    Icon(descending ? "down" : "up", i == 0 ? xx + 61 : xx - Length(fields[i], 14.5f, 1) - 14,
                        headY + 1, 15, color);
                float reach = i == 6 || i == 2 ? 76 : 112;
                Bind("sort" + i, i == 0 ? l : xx - reach, headY - 18, i == 0 ? 180 : reach + 17, 36);
            }
            Text("CPU history", l + dw * .315f, headY, 14.5f, dim, 1);
            float body = y + 100, room = h - 100 - (full ? 50 : 13);
            shown = Math.Max(1, (int)(room / 36.2f));
            if (!full)
                shown = Math.Min(10, shown);
            float rh = room / shown;
            offset = full ? Math.Max(0, Math.Min(offset, matches - shown)) : 0;
            int count = Math.Min(shown, matches - offset);
            for (int j = 0; j < count; j++)
            {
                ProcessRow item = rows[offset + j];
                float yy = body + (j + .5f) * rh;
                if (j > 0)
                    Line(l, body + j * rh, r, body + j * rh, A(line, 150));
                if (!prefs.HideNames)
                {
                    string key = "row" + visible.Count;
                    visible.Add(item);
                    Bind(key, x + 1, body + j * rh, w - 2, rh, RowLabel(item));
                    if (hover == key || IsChosen(item))
                        Box(x + 8, body + j * rh + 1, w - 16, rh - 2, 8, IsChosen(item) ? active : A(roll, 150));
                }
                float x0 = l + dw * columns[2], x1 = l + dw * columns[3];
                string row = "slot/" + j + "/";
                Series history;
                data.processes.TryGetValue(item.Pid, out history);
                bool hung = item.Hung && !prefs.HideNames;
                Reading(row + "name", ProcessName(item), l, yy, 16, hung ? amber : white, 1, 0, dw * .225f - (hung ? 112 : 0), source: history);
                if (hung)
                    Text("Not responding", l + dw * .225f, yy, 14, amber, 0, 2);
                Reading(row + "pid", prefs.HideNames ? "•••" : item.Pid.ToString(), l + dw * columns[1], yy, 15,
                    dim, 0, 2, source: history);
                if (history != null)
                {
                    float start = l + .315f * dw, width = .113f * dw;
                    Line(start, yy + 10, start + width, yy + 10, line);
                    RowPlot(j, history, start, yy - 10, width, Math.Min(61, 60 / prefs.Interval + 1));
                }
                Reading(row + "cpu", Val(item.Cpu, "%", "0.0"), x0, yy, 16, blue, 1, 2, source: history);
                if (prefs.ShowGpu)
                    Reading(row + "gpu", Val(item.Gpu, "%", "0.0"), l + dw * columns[6], yy, 16, purple, 1, 2, source: history);
                ProcessAmount(row + "ram", item.MiB, true, x1, yy, mint, history);
                ProcessAmount(row + "read", item.ReadBps, false, l + dw * columns[4], yy, white, history);
                ProcessAmount(row + "write", item.WriteBps, false, l + dw * columns[5], yy, white, history);
            }
            if (count == 0)
                Text(data.now.procs.Count > 0 ? (appsOnly && full ? "No matching apps with an open window" : "No matching processes") : "Waiting for process data", x + w / 2,
                    body + room / 2, 18, dim, 1, 1);
            if (full)
            {
                float yy = y + h - 27;
                Reading("rows",
                    "Rows " + (matches == 0 ? 0 : offset + 1) + " to " + (offset + count) + " of " + matches +
                        (prefs.HideNames ? "      ·      Scroll or use Page Up and Page Down"
                                         : "      ·      Arrow keys choose, Delete ends, right click for more"),
                    l, yy, 15, dim);
                Text("Previous", r - 120, yy, 16, offset > 0 ? blue : soft, 1, 2);
                Text("Next", r - 12, yy, 16, offset + count < matches ? blue : soft, 1, 2);
                Bind("prev", r - 207, yy - 20, 100, 40);
                Bind("next", r - 85, yy - 20, 90, 40);
                if (shown < matches)
                {
                    Box(r + 10, body, 5, room, 2.5f, line);
                    float thumb = Math.Max(23, room * shown / matches);
                    Box(r + 10, body + (room - thumb) * offset / (matches - shown), 5, thumb, 2.5f, dim);
                }
            }
        }
    }
}
