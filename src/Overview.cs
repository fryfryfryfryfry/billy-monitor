using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Linq;

namespace Billy
{
    internal partial class Dashboard
    {
        internal Data data = new Data();
        internal string processor = Snapshot.cpu;
        internal int page, order = 2, offset, shown, matches;
        internal bool descending = true, pinned, paused, editing;
        internal Color CaptionColor
        {
            get {
                return bar;
            }
        }
        internal string query = "", hover = "";
        internal int inspect = -1;
        public Dictionary<string, RectangleF> buttons = new Dictionary<string, RectangleF>();
        float W, H;
        public float scale;
        internal Preferences prefs = new Preferences();
        internal int span
        {
            get {
                return data.Back(prefs.History);
            }
        }
        internal bool compact, saveFailed;
        internal int corePage, selected;
        internal string focus = "";
        internal readonly List<string> keys = new List<string>();
        internal readonly Dictionary<string, string> labels = new Dictionary<string, string>();
        internal string Temp(double v)
        {
            return Val(prefs.Fahrenheit ? v * 1.8 + 32 : v, prefs.Fahrenheit ? " °F" : " °C", "0.0");
        }
        internal string Transfer(double v)
        {
            return Rate(v, !prefs.NetworkBytes);
        }
        internal string ProcessName(ProcessRow r)
        {
            return prefs.HideNames ? "Private process" : r.Name;
        }
        internal string State
        {
            get {
                var v = data.now;
                if (paused)
                    return "Paused";
                if (v.time == DateTime.MinValue)
                    return "Starting";
                if ((DateTime.Now - v.time).TotalSeconds > prefs.Interval * 2.5 + 1)
                    return "Delayed";
                if (data.cpu.Count < 2)
                    return "Starting";
                return double.IsNaN(v.sys.Cpu) || double.IsNaN(v.sys.TotalMiB) || v.procs.Count == 0 ? "Partial"
                                                                                                     : "Live";
            }
        }
        const float margin = 24, gap = 16, head = 76;
        public static string Num(double v, string format = "0")
        {
            return double.IsNaN(v) ? "—" : v.ToString(format);
        }
        static string Val(double v, string unit, string format = "0")
        {
            return double.IsNaN(v) ? "—" : Num(v, format) + unit;
        }
        static string Pct(double v)
        {
            return Val(v, "%");
        }
        static readonly string[] bitUnits = { "bps", "Kbps", "Mbps", "Gbps", "Tbps" };
        static readonly string[] byteUnits = { "B/s", "KiB/s", "MiB/s", "GiB/s", "TiB/s" };
        static double ScaleRate(double bytes, bool bits, out string unit)
        {
            double b = bits ? 8 * bytes : bytes, k = bits ? 1000 : 1024;
            string[] units = bits ? bitUnits : byteUnits;
            int i = 0;
            while (b >= k && i < units.Length - 1)
            {
                b /= k;
                i++;
            }
            unit = units[i];
            return b;
        }
        static string Rate(double v, bool bits = false)
        {
            if (double.IsNaN(v))
                return "—";
            string unit;
            double b = ScaleRate(v, bits, out unit);
            return Num(b,
                       unit == (bits ? bitUnits : byteUnits)[0] || b >= 100 ? "0"
                           : b < 10                                         ? "0.00"
                                                                            : "0.0") +
                " " + unit;
        }
        // Use two anchors so crossing a digit or unit boundary never moves the decimal.
        void RateReading(string key, double bytes, float numericRight, float y, float size, Color color,
            bool bits = false, int weight = 1)
        {
            string unit;
            double b = ScaleRate(bytes, bits, out unit);
            Reading(key, Num(b, "0.00"), numericRight, y, size, color, weight, 2);
            if (!double.IsNaN(b))
                Reading(key + ".unit", unit, numericRight + size * .28f, y, size, color, weight);
        }
        static string Memory(double mib)
        {
            return double.IsNaN(mib) ? "—"
                : mib >= 1024        ? Num(mib / 1024, "0.00") + " GiB"
                                     : Num(mib, "0.0") + " MiB";
        }
        static string TimeUp(double seconds)
        {
            if (double.IsNaN(seconds))
                return "—";
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            return (t.Days > 0 ? t.Days + "d " : "") + t.ToString(@"hh\:mm\:ss");
        }
        public void Render(Graphics canvas, int width, int height)
        {
            if (width < 1 || height < 1)
                return;
            g = canvas;
            var saved = g.Save();
            float mini = Math.Min(width / 490f, height / 324f);
            if (mini < 1)
                mini = Math.Min(1, Math.Min(width / 352f, height / 244f));
            scale = Math.Max(.05f, compact ? mini : Math.Min(width / 1400f, height / 1030f));
            if (scale > 1)
                scale = 1 + (scale - 1) * .58f;
            W = width / scale;
            H = height / scale;
            buttons.Clear();
            keys.Clear();
            labels.Clear();
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(bg);
            if (compact)
                Compact();
            else
            {
                Header();
                if (page == 0)
                    Overview();
                if (page == 1)
                    Cores();
                if (page == 2)
                    {
                    Processes(margin, head + 18, W - margin * 2, H - head - 167, true);
                    TaskPanel(margin, H - 137, W - margin * 2, 84);
                }
                if (page == 3)
                    Timeline();
                if (page == 4)
                    Settings();
                if (page == StartupPage)
                    Startup();
                Footer();
            }
            if (focus != "" && buttons.ContainsKey(focus))
            {
                var f = buttons[focus];
                Box(f.X + 1, f.Y + 1, f.Width - 2, f.Height - 2, 7, Color.Transparent, blue, 2.5f);
            }
            Box(.6f, .6f, W - 1.2f, H - 1.2f, 0, Color.Transparent, edge, 1.2f);
            g.Restore(saved);
            g = null;
        }
        void Bind(string id, float x, float y, float w, float h, string label = null)
        {
            buttons[id] = new RectangleF(x, y, w, h);
            keys.Add(id);
            labels[id] = label ?? Label(id);
        }
        internal string Hit(float x, float y)
        {
            foreach (var pair in buttons)
                if (pair.Value.Contains(x / scale, y / scale))
                    return pair.Key;
            return "";
        }
        internal bool HeaderDrag(Point p)
        {
            return scale > 0 && p.X >= 0 && p.X < W * scale && p.Y >= 0 && p.Y < (compact ? 56 : head) * scale &&
                Hit(p.X, p.Y) == "";
        }
        internal int InspectIndex(string key, float x)
        {
            if (!key.StartsWith("chart.") || !buttons.ContainsKey(key))
                return -1;
            RectangleF rect = buttons[key];
            return Math.Max(
                0, (int)Math.Round((rect.Right - x / scale) / rect.Width * Math.Min(data.cpu.Count - 1, span)));
        }
        void CrossHair(string key, Series series, float x, float y, float w, float h, Color c)
        {
            Bind(key, x, y, w, h);
            int n = Math.Min(span, series.Count - 1);
            if (key != hover || n < 1 || inspect < 0 || inspect > n)
                return;
            float at = x + w - w * inspect / n;
            double value = series[inspect];
            Line(at, y, at, y + h, A(c, 172), 1.3f);
            if (!double.IsNaN(value))
            {
                float mid = y + h - h * (float)value / 100;
                Dot(at, mid, 5, c);
                Dot(at, mid, 2.4f, bg);
            }
            double degrees = (key == "chart.cpu" ? data.cpuHeat : data.gpuHeat)[inspect];
            float pos = Math.Max(x, Math.Min(x + w - 224, at - 112));
            float top = value >= 58 ? y + h - 35 : y + 3;
            Box(pos, top, 224, 31, 7, bar, A(c, 164));
            if (!double.IsNaN(data.stamps[inspect]))
            {
                Text(At(inspect), pos + 12, top + 15, 15, white, 1);
                Text(Pct(value), pos + 127, top + 15, 15, white, 1, 2);
                Text(Temp(degrees), pos + 212, top + 15, 15, white, 1, 2);
            }
            else
                Text("No sample", pos + 12, top + 15, 15, dim);
        }
        void Control(string name, float x, float y, bool active = false)
        {
            Bind(name, x - 19, y - 19, 38, 38);
            if (hover == name || active)
                Box(x - 19, y - 19, 38, 38, 9, active ? this.active : roll);
            Icon(name == "pause" && paused ? "play" : name, x, y, 20, active ? blue : hover == name ? white : dim);
        }
        void Pin(float x, float y, float width)
        {
            Bind("pin", x, y - 19, width, 38);
            bool label = width >= 94;
            Color ink = pinned ? blue : hover == "pin" ? white : dim;
            Box(x, y - 19, width, 38, 9,
                pinned               ? active
                    : hover == "pin" ? roll
                                     : fill,
                pinned ? blue : edge, pinned ? 1.6f : 1);
            Icon("pin", x + 19, y, 19, ink);
            if (label)
                Text(pinned ? "Pinned" : "Pin on top", x + 36, y - 1, 15, ink, 1, 0, width - 40);
            else if (pinned)
                Dot(x + 31, y - 12, 3, blue);
        }
        void Header()
        {
            Box(0, 0, W, head, 0, bar);
            Line(0, head, W, head, line);
            g.DrawImage(orb, 18, 9, 58, 58);
            Text(MonitorForm.ProductTitle, 84, 36, 25, white, 1);
            Line(271, 24, 271, 53, line, 1.6f);
            float start = 349 + (W - 1400) * .45f;
            for (int n = 0; n < 5; n++)
            {
                int i = n == 4 ? StartupPage : n;
                string title = n == 4 ? "Startup" : Pages[n];
                float x = start + n * 120;
                Bind("page" + i, x - 59, 10, 118, 62, title);
                Text(title, x, 38, 17.5f, page == i ? white : hover == "page" + i ? blue : dim, 1, 1);
                if (page == i)
                {
                    float w = Length(title, 17.5f, 1) + 14;
                    Box(x - w / 2, head - 3, w, 3, 1.5f, blue);
                }
            }
            string label = State;
            Color color = label == "Live" ? mint : amber;
            float led = W - 478;
            Dot(led, 38, 8, A(color, 28));
            Dot(led, 38, 4, color);
            Text(label, led + 14, 37, 15.5f, color, 1);
            float px = W - 382;
            Bind("period", px, 18, 70, 40);
            Box(px, 18, 70, 40, 8, hover == "period" ? roll : fill, line);
            Text((prefs.History / 60) + " min", px + 35, 37, 15, white, 1, 1);
            Control("pause", W - 282, 38, paused);
            Pin(W - 250, 38, 126);
            Line(W - 113, 25, W - 113, 51, line);
            Control("compact", W - 82, 38);
            Control("settings", W - 36, 38, page == 4);
        }
        void Footer()
        {
            var s = data.now;
            float y = H - 26;
            Icon("clock", 36, y, 18, dim);
            Text("Uptime", 54, y, 15, dim);
            Reading("uptime", TimeUp(s.sys.Uptime), 247, y, 15, white, 1, 2);
            float x = 290;
            string[] tags = { "Processes", "Threads", "Process handles" };
            int[] nums = { s.procs.Count, s.procs.ThreadCount, s.procs.HandleCount };
            for (int i = 0; i < 3; i++)
            {
                Line(x - 21, y - 8, x - 21, y + 8, line);
                Text(tags[i], x, y, 15, dim);
                Reading(tags[i], s.procs.Count > 0 ? nums[i].ToString("N0") : "—", x + (i == 2 ? 194 : 136), y, 15,
                    white, 1, 2);
                x += 181;
            }
            if (saveFailed)
                Text("Settings only saved for this session", W - margin, y, 15, amber, 1, 2);
            else if (s.time != DateTime.MinValue)
            {
                Text(paused ? "Frozen at" : "Sampled", W - margin - 218, y, 15, dim, 0, 2);
                Reading("sampled", s.time.ToString("hh:mm:ss tt"), W - margin - 121, y, 15, dim, 0, 2);
                Text("·     " + prefs.Interval + " s interval", W - margin, y, 15, dim, 0, 2);
            }
        }
        Bitmap landscape, scene;
        int sceneWidth, sceneHeight;
        bool sceneLight, sceneGpu, sceneContrast;
        void Stage(float y, float h)
        {
            int w = (int)Math.Ceiling(W * scale), height = (int)Math.Ceiling((y + h) * scale) + 1;
            if (scene == null || sceneWidth != w || sceneHeight != height || sceneLight != light ||
                sceneGpu != prefs.ShowGpu || sceneContrast != highContrast)
            {
                if (scene != null)
                    scene.Dispose();
                sceneWidth = w;
                sceneHeight = height;
                sceneLight = light;
                sceneGpu = prefs.ShowGpu;
                sceneContrast = highContrast;
                scene = new Bitmap(w, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                var keep = g;
                using (var surface = Graphics.FromImage(scene))
                {
                    g = surface;
                    g.ScaleTransform(scale, scale);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Landscape(y, h);
                }
                g = keep;
            }
            var state = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(scene, 0, 0);
            g.Restore(state);
        }
        bool day;
        void Landscape(float y, float h)
        {
            float w = prefs.ShowGpu ? (W - 2 * margin - gap) / 2 : W - 2 * margin;
            if (!highContrast && (landscape == null || day != light))
            {
                if (landscape != null)
                    landscape.Dispose();
                day = light;
                using (var file = typeof(Dashboard).Assembly.GetManifestResourceStream(
                           day ? "sunlake" : "moonlake")) using (var source = Image.FromStream(file)) landscape =
                    new Bitmap(source);
            }
            for (int i = 0; i < (prefs.ShowGpu ? 2 : 1); i++)
            {
                float x = margin + i * (w + gap);
                Card(x, y, w, h, i == 0 ? blue : purple);
                if (highContrast)
                    continue;
                // Keep just the outer foothills. Leave the middle of the painting out of the charts.
                using (var path = Round(x + 1, y + 1, w - 2, h - 2, 17)) using (var tone = new ImageAttributes())
                {
                    var state = g.Save();
                    g.SetClip(path);
                    tone.SetColorMatrix(new ColorMatrix { Matrix33 = light ? .09f : .12f });
                    float crop = landscape.Width * .392f;
                    var target = new[] { new PointF(x, y), new PointF(x + w, y), new PointF(x, y + h) };
                    g.DrawImage(landscape, target,
                        new RectangleF(i == 0 ? 0 : landscape.Width - crop, 0, crop, landscape.Height),
                        GraphicsUnit.Pixel, tone);
                    g.Restore(state);
                }
            }
        }
        void Overview()
        {
            float y = head + 18, h = 365 + Math.Min(100, (H - 1108) * .23f), w = (W - 2 * margin - gap) / 2;
            Stage(y, h);
            Hero(margin, y, prefs.ShowGpu ? w : W - 2 * margin, h, false);
            if (prefs.ShowGpu)
                Hero(margin + w + gap, y, w, h, true);
            y += h + gap;
            w = (W - 2 * margin - 2 * gap) / 3;
            for (int i = 0; i < 3; i++)
                Small(margin + i * (w + gap), y, w, 202, i);
            y += 202 + gap;
            Processes(margin, y, W - 2 * margin, H - 53 - y, false);
        }
        void Heading(float x, float y, string icon, string label, Color c, string detail = "")
        {
            Icon(icon, x + 35, y + 33, 24, c);
            Text(label, x + 58, y + 32, 21, white, 1);
            if (detail != "")
            {
                float step = Length(label, 21, 1) + x + 76;
                Line(step, y + 24, step, y + 43, edge);
                Text(detail, step + 16, y + 33, 16, dim, 0, 0, icon == "cpu" ? 260 : 380);
            }
        }
        void Hero(float x, float y, float w, float h, bool gpu)
        {
            var v = data.now;
            var s = v.sys;
            var a = v.gpu;
            float l = x + 24, r = x + w - 24;
            Color c = gpu ? purple : blue;
            string metric = gpu ? "gpu" : "cpu";
            float mid = y + h - 154;
            float left = l, right = r;
            Icon(gpu ? "gpu" : "cpu", left + 12, y + 33, 23, c);
            Text(gpu ? "GPU" : "CPU", left + 33, y + 32, 20, white, 1);
            Text(gpu ? a.Name : processor, left + 94, y + 33, 16.5f, white, 0, 0, right - left - 200);
            Reading(metric + "temp", Temp(gpu ? a.Temperature : v.CpuTemp), right, y + 32, 18, c, 1, 2);
            Series hist = gpu ? data.gpu : data.cpu;
            double load = gpu ? a.Load : s.Cpu;
            float cy = (y + 53 + mid) / 2 - 13;
            float loadRight = left + Length("888", 68, 1);
            Bind(gpu ? "gpuInfo" : "bycpu", left, y + 54, 164, mid - y - 54,
                gpu ? "GPU history" : "Processes by CPU share");
            Reading(metric, Num(load), loadRight, cy, 68, load >= prefs.Threshold ? amber : white, 1, 2);
            if (!double.IsNaN(load))
                Text("%", loadRight + 5, cy + 12, 29, c, 1);
            Text("Avg", left, cy + 53, 15, white, 1);
            Reading(metric + "avg", Pct(hist.Avg(span + 1)), left + 72, cy + 53, 15, white, 1, 2);
            Text("Peak", left + 84, cy + 53, 15, white, 1);
            Reading(metric + "peak", Pct(hist.Max(span + 1)), left + 165, cy + 53, 15, white, 1, 2);
            float px = left + 195, pw = right - px - 7, py = y + 68, ph = mid - py - 35;
            for (int i = 0; i <= 4; i++)
            {
                float yy = py + ph * i / 4;
                Line(px, yy, px + pw, yy, i == 4 ? edge : line);
                if (i % 2 == 0)
                    Text((100 - i * 25).ToString(), px - 10, yy, 12.5f, soft, 0, 2);
            }
            for (int i = 1; i < 6; i++)
            {
                float xx = px + pw * i / 6;
                Line(xx, py, xx, py + ph, A(line, 150));
            }
            int n = Math.Min(hist.Count - 1, span);
            Plot(hist, px, py, pw, ph, span + 1, 100, c, 2.4f);
            CrossHair(gpu ? "chart.gpu" : "chart.cpu", hist, px, py, pw, ph, c);
            if (n > 0 && !double.IsNaN(data.stamps[n]))
                n = (int)Math.Round((data.now.time - DateTime.FromOADate(data.stamps[n])).TotalSeconds);
            if (n > 0)
            {
                Reading(metric + "time", n < 120 ? n.ToString() : (n / 60.0).ToString("0.0"), px + 26, py + ph + 15,
                    13, dim, 0, 2);
                Reading(metric + "ageUnit", n < 120 ? "s ago" : "m ago", px + 27, py + ph + 15, 13, dim);
            }
            Text(paused ? "Paused" : "Now", px + pw, py + ph + 15, 13, dim, 0, 2);
            Line(l, mid + 3, r, mid + 3, A(dim, 80));
            if (gpu && (a.EngineOnly || (double.IsNaN(a.Load) && double.IsNaN(a.UsedMiB) && double.IsNaN(a.Power))))
            {
                bool hasEngines = a.EngineOnly && !double.IsNaN(a.Load);
                Text(hasEngines ? "Windows GPU engines" : "GPU data unavailable", l, mid + 38, 21, white, 1);
                Text(hasEngines ? "Shows the busiest engine across adapters."
                                : "This driver may not expose supported counters.",
                    l, mid + 77, 17, dim);
                Text(hasEngines ? "Temperature, clocks and power need compatible hardware."
                                : "You can hide this panel in Settings.",
                    l, mid + 108, 16, dim);
            }
            else if (gpu)
            {
                float cw = (w - 48 - 34) / 2;
                for (int i = 0; i < 2; i++)
                {
                    float q = l + i * (cw + 34);
                    double use = i == 0 ? a.UsedMiB / 1024 : a.Power,
                           total = i == 0 ? a.TotalMiB / 1024 : a.PowerLimit;
                    string fmt = i == 0 ? "0.0" : "0";
                    Text(i == 0 ? "VRAM" : "Power", q, mid + 31, 16, dim, 1);
                    float slash = q + cw - (i == 0 ? 86 : 68);
                    Reading("resources" + i, Num(use, fmt), slash - 7, mid + 31, 16.5f, white, 1, 2);
                    Text("/", slash, mid + 31, 16.5f, white, 1);
                    Reading("limit" + i, Num(total, fmt) + (i == 0 ? " GiB" : " W"), q + cw, mid + 31, 16.5f, white,
                        1, 2);
                    Rail(i, q, mid + 52, cw, use / total, i == 0 ? purple : amber, 9, 38);
                }
                string[] titles = { "Graphics clock", "Memory clock", "Fan", "Encode", "Decode" };
                string[] values = { Val(a.ClockMHz, " MHz"), Val(a.MemClockMHz, " MHz"), Pct(a.Fan), Pct(a.Encoder),
                    Pct(a.Decoder) };
                float[] positions = { 0, .25f, .5f, .67f, .86f };
                for (int i = 0; i < 5; i++)
                {
                    float xx = l + positions[i] * (w - 48);
                    Text(titles[i], xx, mid + 93, 14.5f, dim);
                    Reading("engine" + i, values[i], xx + (i < 2 ? 98 : 53), mid + 121, 19, white, 1, 2);
                }
            }
            else
            {
                Text("Logical processors     ·", l, mid + 27, 15.5f, dim, 1);
                Reading("speed", Val(s.ClockMHz / 1000, " GHz", "0.00"), l + 244, mid + 27, 15.5f, dim, 1, 2);
                Bind("expand", l, mid + 8, r - l, 131);
                Text(
                    data.logical.Length + " threads", r - 21, mid + 27, 15, hover == "expand" ? white : blue, 1, 2);
                Icon("next", r - 6, mid + 28, 15, blue);
                int visible = Math.Min(data.logical.Length, 64), cols = (visible + 1) / 2;
                float cell = (w - 48 + 5) / cols;
                for (int i = 0; i < visible; i++)
                {
                    float tile = l + cell * (i % cols), top = mid + 47 + (i / cols) * 44;
                    Box(tile, top, cell - 5, 38, 5, A(bg, 180), edge);
                    Plot(data.logical[i], tile + 3, top + 3, cell - 11, 31, Math.Min(data.Back(60) + 1, span + 1),
                        100, c, 1.2f, true, false);
                }
            }
        }
        void Small(float x, float y, float w, float h, int i)
        {
            var s = data.now.sys;
            float l = x + 24, r = x + w - 24;
            Color c = i == 0 ? mint : i == 1 ? amber : sky;
            Card(x, y, w, h, c);
            Heading(x, y,
                i == 0       ? "ram"
                    : i == 1 ? "disk"
                             : "net",
                i == 0       ? "Memory"
                    : i == 1 ? "Storage"
                             : "Network",
                c);
            Bind(i == 0 ? "bymem" : i == 1 ? "bydisk" : "bynet", x, y, w, h);
            if (i < 2)
            {
                double total = i == 0 ? s.TotalMiB / 1024 : data.now.Capacity;
                double used = i == 0 ? s.UsedMiB / 1024 : total - data.now.Free;
                if (i == 0)
                    Text("Physical RAM", r, y + 33, 15, dim, 0, 2);
                else
                {
                    Text(Snapshot.drive.Substring(0, 2) + "   ·", r - 227, y + 33, 15, dim, 0, 2);
                    Reading("free", Val(data.now.Free, " GiB free", "N0"), r - 108, y + 33, 15, dim, 0, 2);
                    Text("·", r - 97, y + 33, 15, dim, 0, 1);
                    Reading("busy", Val(s.DiskBusy, "% active"), r, y + 33, 15, dim, 0, 2);
                }
                string format = i == 0 ? "0.0" : "N0", capacity = Num(total, format);
                // Reserve enough digits for the full device, independent of current usage.
                float amountRight = l + Math.Max(Length(i == 0 ? "88.8" : "8,888", 36, 1), Length(capacity, 36, 1));
                Reading("used" + i, Num(used, format), amountRight, y + 78, 36, white, 1, 2);
                Reading("capacity" + i, "/  " + capacity + " GiB", amountRight + 11, y + 85, 18, dim);
                Reading("share" + i, Pct(100 * used / total), r, y + 81, 25, c, 1, 2);
                Rail(2 + i, l, y + 114, w - 48, used / total, c, 11, 52);
                if (i == 0)
                {
                    Text("Available", l, y + 162, 16, dim);
                    Reading("available", Val(total - used, " GiB", "0.0"), r, y + 161, 19, white, 1, 2);
                }
                else
                {
                    Text("All read", l, y + 161, 15, dim);
                    RateReading("read", s.DiskRead, l + 125, y + 161, 16, white);
                    Text("All write", x + .51f * w, y + 161, 15, dim);
                    RateReading("write", s.DiskWrite, x + .51f * w + 132, y + 161, 16, white);
                }
            }
            else
            {
                Text(prefs.HideNames ? "Network adapters" : s.Adapter, r, y + 32, 15, dim, 0, 2, w - 196);
                float high = (float)Math.Max(1, Math.Max(data.down.Max(span + 1), data.up.Max(span + 1)));
                for (int j = 0; j < 3; j++)
                    Line(l, y + 65 + j * 30, r, y + 65 + j * 30, line);
                Plot(data.down, l, y + 65, w - 48, 60, span + 1, high, sky, 1.9f, true, false);
                Plot(data.up, l, y + 65, w - 48, 60, span + 1, high, mint, 1.8f, false, false);
                Icon("down", l + 8, y + 162, 18, sky);
                RateReading("down", s.NetDown, l + 90, y + 161, 17, white, !prefs.NetworkBytes);
                Icon("up", x + w * .54f, y + 162, 18, mint);
                RateReading("up", s.NetUp, x + w * .54f + 82, y + 161, 17, white, !prefs.NetworkBytes);
            }
        }
        void Cores()
        {
            var s = data.now.sys;
            int total = data.logical.Length, first = corePage * 24, count = Math.Min(24, total - first);
            Text(processor, margin, head + 40, 23, white, 1, 0, 450);
            float r = W - margin, summaryY = head + 40;
            Text(total + " threads    ·", r - 488, summaryY, 17, dim, 1, 2);
            Reading("coreLoad", Pct(s.Cpu), r - 425, summaryY, 17, dim, 1, 2);
            Text("total    ·", r - 417, summaryY, 17, dim, 1);
            Reading("coreSpeed", Val(s.ClockMHz / 1000, " GHz", "0.00"), r - 263, summaryY, 17, dim, 1, 2);
            Text("·", r - 247, summaryY, 17, dim, 1, 1);
            Reading("coreTemp", Temp(data.now.CpuTemp), r - 154, summaryY, 17, dim, 1, 2);
            Text("·    Peak", r - 138, summaryY, 17, dim, 1);
            Reading("corePeakTemp", Temp(data.cpuHeat.Max(span + 1)), r, summaryY, 17, dim, 1, 2);
            float top = head + 80;
            int columns = count <= 2 ? Math.Max(1, count)
                : count <= 6         ? 3
                : count <= 16        ? 4
                                     : 6,
                rows = Math.Max(1, (count + columns - 1) / columns);
            float w = (W - 2 * margin - (columns - 1) * gap) / columns,
                  h = (H - top - 53 - (total > 24 ? 64 : 0) - (rows - 1) * gap) / rows;
            for (int j = 0; j < count; j++)
            {
                int i = j + first;
                Series a = data.logical[i];
                float x = margin + (w + gap) * (j % columns), y = top + (h + gap) * (j / columns);
                Color c = blue;
                Card(x, y, w, h, c);
                Text("CPU " + i, x + 16, y + 28, 16, dim, 1);
                Reading(
                    "core" + i, Pct(a[0]), x + w - 16, y + 27, 22, a[0] >= prefs.Threshold ? amber : white, 1, 2);
                for (int k = 0; k <= 4; k++)
                    Line(x + 17, y + 57 + (h - 100) * k / 4, x + w - 17, y + 57 + (h - 100) * k / 4, line);
                Plot(a, x + 17, y + 57, w - 34, h - 100, span + 1, 100, c, 1.65f);
                Text("Avg", x + 16, y + h - 21, 14, dim);
                Reading("coreAverage" + i, Pct(a.Avg(span + 1)), x + 82, y + h - 21, 14, dim, 0, 2);
                Text("Peak", x + w - 89, y + h - 21, 14, dim);
                Reading("corePeak" + i, Pct(a.Max(span + 1)), x + w - 16, y + h - 21, 14, dim, 0, 2);
            }
            if (total > 24)
            {
                Text("Threads " + (first + 1) + " to " + (first + count) + " of " + total, margin, H - 80, 17, dim);
                if (first > 0)
                    Pill("coresPrev", "Previous", W - 300, H - 104, 126, 45);
                if (first + count < total)
                    Pill("coresNext", "Next", W - 160, H - 104, 126, 45);
            }
        }
    }
}
