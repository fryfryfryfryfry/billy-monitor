using System;
using System.Collections.Generic;
using System.Drawing;

namespace Billy
{
    internal partial class Dashboard
    {
        // Freeze rank, never data. New snapshots are joined to existing slots using
        // the process lifetime, not just a reusable Windows process number.
        internal bool steadyRows
        {
            get {
                return prefs.SteadyRows;
            }
            set {
                prefs.SteadyRows = value;
            }
        }
        readonly List<Series> rankSlots = new List<Series>();
        string rankContext;
        DateTime rankedAt;
        internal int rankChanges;
        internal void ResetRanks()
        {
            rankContext = null;
            rankSlots.Clear();
        }
        internal ProcessRow[] DisplayRows(bool full)
        {
            var sorted = Sorted(full);
            if (!steadyRows || order < 2 || data.cpu.Count < 2 || sorted.Length == 0)
            {
                ResetRanks();
                return sorted;
            }
            string id = String.Join("/", full, order, descending, prefs.HideNames, appsOnly, query);
            double age = (data.now.time - rankedAt).TotalSeconds;
            if (rankContext != id || age < 0 || age >= 10 || data.cpu.Count == 2)
            {
                rankSlots.Clear();
                rankedAt = data.now.time;
                rankContext = id;
                foreach (var row in sorted)
                {
                    Series line;
                    if (!data.processes.TryGetValue(row.Pid, out line))
                    {
                        ResetRanks();
                        return sorted;
                    }
                    rankSlots.Add(line);
                }
                rankChanges++;
                return sorted;
            }
            var live = new Dictionary<Series, ProcessRow>(sorted.Length);
            foreach (var item in sorted)
            {
                Series line;
                if (!data.processes.TryGetValue(item.Pid, out line))
                {
                    ResetRanks();
                    return sorted;
                }
                live[line] = item;
            }
            var output = new ProcessRow[sorted.Length];
            if (rankSlots.Count > output.Length)
                rankSlots.RemoveRange(output.Length, rankSlots.Count - output.Length);
            for (int i = 0; i < rankSlots.Count; i++)
            {
                ProcessRow current;
                if (live.TryGetValue(rankSlots[i], out current))
                {
                    output[i] = current;
                    live.Remove(rankSlots[i]);
                }
            }
            // An exited process leaves one vacant slot. Fill it without moving
            // every surviving process that happens to be below that slot.
            int free = 0;
            foreach (var row in sorted)
            {
                Series line = data.processes[row.Pid];
                if (!live.ContainsKey(line))
                    continue;
                while (free < output.Length && output[free] != null)
                    free++;
                if (free == output.Length)
                    break;
                output[free] = row;
                if (free >= rankSlots.Count)
                    rankSlots.Add(line);
                else
                    rankSlots[free] = line;
                free++;
            }
            return output;
        }

        // Keep scale, quantity and unit in independent columns. Number precision
        // stays fixed within a unit, even when the integer part changes length.
        void ProcessAmount(string key, double amount, bool memory, float right, float y, Color c, Series owner)
        {
            string suffix = "";
            double quantity = amount;
            if (!double.IsNaN(quantity))
            {
                if (memory)
                {
                    suffix = quantity >= 1024 ? "GiB" : "MiB";
                    if (quantity >= 1024)
                        quantity /= 1024;
                }
                else
                {
                    int i = 0;
                    while (quantity >= 1024 && i < 4)
                    {
                        quantity /= 1024;
                        i++;
                    }
                    suffix = IOUnits[i];
                }
            }
            string fmt = memory ? (suffix == "GiB" ? "0.00" : "0.0") : (suffix == "B/s" ? "0" : "0.00");
            float unitWidth = memory ? 33f : 44f;
            Reading(key, Num(quantity, fmt), right - unitWidth, y, 16, c, 0, 2, source: owner);
            Reading(key + "u", suffix, right - unitWidth + 5, y, 16, c, source: owner);
        }
        static readonly string[] IOUnits = { "B/s", "KiB/s", "MiB/s", "GiB/s", "TiB/s" };

        sealed class RowGraph
        {
            internal Series owner;
            internal TraceCurve curve;
            internal float x, y, w;
            internal int window, count;
        }
        Dictionary<int, RowGraph> oldGraphs = new Dictionary<int, RowGraph>(),
                                  newGraphs = new Dictionary<int, RowGraph>();
        void StepRowGraphs()
        {
            var old = oldGraphs;
            oldGraphs = newGraphs;
            newGraphs = old;
            newGraphs.Clear();
        }
        void RowPlot(int slot, Series series, float x, float y, float w, int window)
        {
            double peak = Math.Max(5, series.Max(window));
            if (double.IsNaN(peak))
                peak = 5;
            // Keep a small, immutable description of the outgoing graph. Never
            // connect traces across processes, even when Windows reuses a PID.
            RowGraph old;
            var next = new RowGraph { owner = series, x = x, y = y, w = w, window = window, count = series.Count };
            if (collecting)
            {
                var ys = new float[Math.Min(series.Count, window + 1)];
                for (int i = 0; i < ys.Length; i++)
                    ys[i] = y + 20 - 20 * (float)Math.Max(0, Math.Min(1, series[i] / peak));
                next.curve = new TraceCurve(ys, window);
                newGraphs[slot] = next;
            }
            if (!collecting || !oldGraphs.TryGetValue(slot, out old) || old.owner == series || old.x != x ||
                old.y != y || old.w != w || highContrast)
            {
                Plot(series, x, y, w, 20, window, peak, blue, 1.45f, true, false);
                return;
            }
            // Fade the outgoing and incoming histories at the same rate as
            // the PID and the readings. Both histories use real samples only.
            traces.Add(new Mover
            {
                Bounds = TraceBounds(x, y, w, 20, 1.45f, false),
                Draw = t =>
                {
                    float f = FadeWeight(t * prefs.Interval * 1000);
                    if (f < 1)
                        DrawTrace(x, y, w, 20, old.curve, old.count, old.window, A(blue, (int)(255 * (1 - f))),
                            1.45f, true, false, 1);
                    if (f > 0)
                        DrawTrace(x, y, w, 20, next.curve, next.count, next.window, A(blue, (int)(255 * f)), 1.45f,
                            true, false, t);
                }
            });
        }
    }
}
