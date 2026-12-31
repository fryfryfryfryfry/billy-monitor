using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Linq;
namespace Billy
{
    internal partial class Dashboard : IDisposable
    {
        internal static Color C(int c)
        {
            return Color.FromArgb(255, (c >> 16) & 255, (c >> 8) & 255, c & 255);
        }
        static Color A(Color c, int alpha)
        {
            return Color.FromArgb(alpha, c);
        }
        Color bg = C(0x04101a), panel = C(0x0f1928), white = C(0xf2f7ff), dim = C(0x9eb1c8), soft = C(0x8197b0),
              line = C(0x26364b), blue = C(0x61d2ff), purple = C(0xb69aff), mint = C(0x59e5bd), amber = C(0xffc47b),
              sky = C(0x71a3ff), coral = C(0xff888d);
        Color bar, edge, fill, track, active, roll;
        internal bool light, highContrast;
        internal void Palette(bool systemLight, bool contrast)
        {
            highContrast = contrast;
            light = prefs.Theme == 1 || (prefs.Theme == 0 && systemLight);
            if (contrast)
            {
                bg = panel = bar = fill = SystemColors.Window;
                white = dim = soft = blue = mint = purple = sky = coral = amber = SystemColors.WindowText;
                line = edge = track = A(white, 120);
                active = roll = A(white, 36);
            }
            else if (light)
            {
                bg = C(0xeef2f7);
                panel = C(0xffffff);
                bar = C(0xfafcff);
                fill = C(0xf5f8fc);
                white = C(0x102034);
                dim = C(0x43556d);
                soft = C(0x4c5f76);
                line = C(0xd7e0ed);
                edge = C(0xc5d1e2);
                blue = C(0x005785);
                purple = C(0x6431aa);
                mint = C(0x00644b);
                amber = C(0x884500);
                sky = C(0x1d50b4);
                coral = C(0x9f2737);
                track = C(0xd3deec);
                active = C(0xdaedfa);
                roll = C(0xe4ebf3);
            }
            else
            {
                bg = C(0x070d17);
                panel = C(0x0f1928);
                bar = C(0x07131f);
                fill = C(0x091622);
                white = C(0xf2f7ff);
                dim = C(0xb0c0d4);
                soft = C(0x99adc5);
                line = C(0x28394d);
                edge = C(0x314256);
                blue = C(0x61d2ff);
                purple = C(0xb69aff);
                mint = C(0x59e5bd);
                amber = C(0xffc47b);
                sky = C(0x80b2ff);
                coral = C(0xff959a);
                track = C(0x2a3a4e);
                active = C(0x19394d);
                roll = C(0x203046);
            }
        }
        internal Color Background
        {
            get {
                return bg;
            }
        }
        internal Color Foreground
        {
            get {
                return white;
            }
        }
        Graphics g;
        Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        Bitmap orb;
        public Dashboard()
        {
            Palette(false, false);
            orb = Emblem(192);
        }
        public void Dispose()
        {
            ReleaseCache();
            stillContext.Dispose();
            frameContext.Dispose();
            if (scene != null)
                scene.Dispose();
            if (landscape != null)
                landscape.Dispose();
            foreach (var f in fonts.Values)
                f.Dispose();
            orb.Dispose();
        }
        static readonly int[] iconSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        public void SaveIcon(System.IO.Stream stream)
        {
            SaveIcon(stream, iconSizes);
        }
        // The window's icon holds the emblem drawn at both sizes Windows shows, so neither is the other scaled.
        internal Icon WindowIcon(int small, int big)
        {
            using (var ico = new System.IO.MemoryStream())
            {
                SaveIcon(ico, new[] { small, big });
                ico.Position = 0;
                return new Icon(ico, big, big);
            }
        }
        void SaveIcon(System.IO.Stream stream, int[] sizes)
        {
            byte[][] images = sizes.Select(IconImage).ToArray();
            var w = new System.IO.BinaryWriter(stream);
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)images.Length);
            int offset = 6 + 16 * images.Length;
            for (int i = 0; i < images.Length; i++)
            {
                // A size byte holds 0 for 256 pixels, which is what the cast leaves.
                w.Write((byte)sizes[i]);
                w.Write((byte)sizes[i]);
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)32);
                w.Write(images[i].Length);
                w.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images)
                w.Write(image);
            w.Flush();
        }
        byte[] IconImage(int size)
        {
            using (Bitmap emblem = Emblem(size))
            using (var bytes = new System.IO.MemoryStream())
            {
                if (size < 256)
                    WriteIconBitmap(bytes, emblem);
                else
                    emblem.Save(bytes, ImageFormat.Png);
                return bytes.ToArray();
            }
        }
        // Below 256 pixels Windows expects a bitmap: colour rows from the bottom up, then a mask of clear pixels.
        static void WriteIconBitmap(System.IO.Stream stream, Bitmap emblem)
        {
            int size = emblem.Width;
            var w = new System.IO.BinaryWriter(stream);
            w.Write(40);
            w.Write(size);
            w.Write(size * 2);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(new byte[24]);
            for (int y = size - 1; y >= 0; y--)
                for (int x = 0; x < size; x++)
                    w.Write(emblem.GetPixel(x, y).ToArgb());
            for (int y = size - 1; y >= 0; y--)
            {
                var clear = new byte[(size + 31) / 32 * 4];
                for (int x = 0; x < size; x++)
                    if (emblem.GetPixel(x, y).A == 0)
                        clear[x / 8] |= (byte)(128 >> x % 8);
                w.Write(clear);
            }
            w.Flush();
        }
        Font F(float sz, int wt = 0)
        {
            string k = sz.ToString() + "/" + wt;
            Font f;
            if (!fonts.TryGetValue(k, out f))
                fonts[k] = f = new Font(wt == 1 ? "Segoe UI Semibold"
                        : wt == 2               ? "Bahnschrift"
                        : wt == 3               ? "Consolas"
                                                : "Segoe UI",
                    sz, FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }
        float Length(string t, float size, int wt = 0)
        {
            using (var fmt = StringFormat.GenericTypographic) return g.MeasureString(t, F(size, wt), 5000, fmt)
                .Width;
        }
        void Text(string t, float x, float y, float size, Color c, int wt = 0, int align = 0, float w = 0)
        {
            if (String.IsNullOrEmpty(t))
                return;
            if (w <= 0)
                w = 1500;
            using (var b = new SolidBrush(c)) using (var f = StringFormat.GenericTypographic)
            {
                f.Alignment = align == 2 ? StringAlignment.Far
                    : align == 1         ? StringAlignment.Center
                                         : StringAlignment.Near;
                f.LineAlignment = StringAlignment.Center;
                f.Trimming = StringTrimming.EllipsisCharacter;
                f.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                var box = new RectangleF(x - w * align / 2, y - size * 1.12f, w, size * 2.24f);
                g.DrawString(t, F(size, wt), b, box, f);
            }
        }
        static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(Math.Min(w, h), r * 2);
            if (d <= 0)
            {
                p.AddRectangle(new RectangleF(x, y, w, h));
                return p;
            }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        void Box(float x, float y, float w, float h, float r, Color fill, Color? edge = null, float thick = 1)
        {
            if (w <= 0 || h <= 0)
                return;
            using (var p = Round(x, y, w, h, r))
            {
                if (fill.A != 0)
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (edge.HasValue)
                    using (var pn = new Pen(edge.Value, thick)) g.DrawPath(pn, p);
            }
        }
        void Card(float x, float y, float w, float h, Color tint)
        {
            using (var path = Round(x, y, w, h, 18))
            {
                using (var b = new LinearGradientBrush(new PointF(x - 2, y - 2), new PointF(x + w + 2, y + h + 2),
                           panel, fill)) g.FillPath(b, path);
                using (var b = new LinearGradientBrush(new PointF(x - 2, y - 2), new PointF(x + w + 2, y + h + 2),
                           A(tint, light ? 6 : 12), A(tint, 0)))
                {
                    b.Blend = new Blend(3) { Factors = new[] { 0f, 1f, 1f }, Positions = new[] { 0f, .65f, 1f } };
                    g.FillPath(b, path);
                }
                using (var p = new Pen(line, 1)) g.DrawPath(p, path);
            }
        }
        void Line(float x, float y, float x2, float y2, Color c, float weight = 1)
        {
            using (var pen = new Pen(c, weight))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x, y, x2, y2);
            }
        }
        void Dot(float x, float y, float r, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
        }
        void Ring(float x, float y, float r, Color c, float weight)
        {
            using (var p = new Pen(c, weight)) g.DrawEllipse(p, x - r, y - r, r * 2, r * 2);
        }
        void Poly(Color c, float weight, params float[] p)
        {
            PointF[] pts = new PointF[p.Length / 2];
            for (int i = 0; i < pts.Length; i++)
                pts[i] = new PointF(p[2 * i], p[2 * i + 1]);
            using (var pen = new Pen(c, weight))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }
        // The emblem keeps its own colours, so no theme or palette can recolour the brand.
        static readonly Color brandMint = C(0x59e5bd), brandWhite = C(0xf2f7ff), brandBlue = C(0x61d2ff),
                              brandInk = C(0x06122a);
        static readonly float[] pulse = { 3,  34, 17,    34, 20.5f, 30, 24, 34, 27, 34, 31, 17,
                                          36, 47, 39.5f, 34, 43,    34, 46, 31, 49, 34, 61, 34 };
        // The ring of dots turns to noise at this size and below.
        const int SmallEmblem = 24;
        internal Bitmap Emblem(int size)
        {
            bool small = size <= SmallEmblem;
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics canvas = Graphics.FromImage(bitmap))
            {
                canvas.SmoothingMode = SmoothingMode.AntiAlias;
                canvas.PixelOffsetMode = PixelOffsetMode.Half;
                // A small emblem shows the middle 51.2 of the 64 units, so the sphere fills more of it.
                float unit = size / (small ? 51.2f : 64f);
                canvas.TranslateTransform(size / 2f, size / 2f);
                canvas.ScaleTransform(unit, unit);
                canvas.TranslateTransform(-32, -32);
                g = canvas;
                Marble(small, small ? 1.2f / unit : 2.3f);
                g = null;
            }
            return bitmap;
        }
        // A small emblem trades the waves and the gauge for a larger sphere and a pulse 1.2 pixels wide.
        void Marble(bool small, float weight)
        {
            using (var sphere = new GraphicsPath())
            {
                sphere.AddEllipse(10, 10, 44, 44);
                Sphere(sphere);
                if (!small)
                    Waves(sphere);
                Ring(32, 32, 22, A(brandBlue, 175), 1);
                Dot(23, 18, 2.4f, A(brandWhite, 208));
                if (!small)
                    Gauge();
                Pulse(sphere, weight);
            }
        }
        void Sphere(GraphicsPath sphere)
        {
            using (var brush = new PathGradientBrush(sphere))
            {
                brush.CenterPoint = new PointF(22, 18);
                brush.InterpolationColors =
                    new ColorBlend(6) { Colors = new[] { C(0xaca0ff), C(0x4636a7), C(0x1b49a4), C(0x00bdd5),
                                           C(0x9ff6ff), Color.White },
                        Positions = new[] { 0f, .08f, .35f, .68f, .92f, 1f } };
                g.FillPath(brush, sphere);
            }
        }
        void Waves(GraphicsPath sphere)
        {
            var saved = g.Save();
            g.SetClip(sphere);
            g.TranslateTransform(32, 32);
            g.RotateTransform(-32);
            for (int i = 0; i < 4; i++)
                using (var pen = new Pen(A(i < 3 ? brandMint : brandWhite, 210 - i * 25), 1.1f))
                    g.DrawBezier(pen, -26, -12 + i * 3, -14, 19 + i * 3, 13, -22 + i * 3, 26, 7 + i * 3);
            g.Restore(saved);
        }
        // Fourteen dots make a gauge: ten lit and four unlit, the large one where the pulse ends.
        void Gauge()
        {
            for (int i = 0; i < 14; i++)
            {
                double angle = i * 2 * Math.PI / 14;
                Dot(32 + 28.7f * (float)Math.Cos(angle), 32 + 28.7f * (float)Math.Sin(angle), i == 0 ? 2.5f : 1.5f,
                    i == 0 || i > 4 ? brandMint : A(brandBlue, 71));
            }
        }
        // Mint outside the sphere; inside it, white on a dark edge.
        void Pulse(GraphicsPath sphere, float weight)
        {
            float nudge = Nudge(weight);
            float[] line = pulse.Select((v, i) => i % 2 == 0 ? v : v + nudge).ToArray();
            Poly(brandMint, weight, line);
            var saved = g.Save();
            g.SetClip(sphere);
            Poly(A(brandInk, 140), weight + 2.4f, line);
            Poly(brandWhite, weight, line);
            g.Restore(saved);
        }
        // How far to move the pulse so that the top of its level run meets a row of pixels and stays crisp.
        float Nudge(float weight)
        {
            using (Matrix m = g.Transform)
            {
                float top = m.OffsetY + (34 - weight / 2) * m.Elements[3];
                return ((float)Math.Round(top) - top) / m.Elements[3];
            }
        }
        void Icon(string key, float x, float y, float sz, Color c)
        {
            var saved = g.Save();
            g.TranslateTransform(x - sz / 2, y - sz / 2);
            g.ScaleTransform(sz / 24, sz / 24);
            float d = 1.8f;
            switch (key)
            {
            case "settings":
                for (int i = 0; i < 3; i++)
                {
                    float q = 5 + i * 7, at = i == 1 ? 15 : 9;
                    Line(3, q, 21, q, c, d);
                    Dot(at, q, 3, bar);
                    Ring(at, q, 2.6f, c, d);
                }
                break;
            case "compact":
                Box(2, 4, 20, 16, 2, Color.Transparent, c, d);
                Box(10, 11, 9, 6, 1, c);
                break;
            case "cpu":
                Box(4.5f, 4.5f, 15, 15, 3, Color.Transparent, c, d);
                Box(8.5f, 8.5f, 7, 7, 1, Color.Transparent, c, 1.5f);
                for (int j = 8; j < 18; j += 4)
                {
                    Line(j, 2, j, 4, c, d);
                    Line(j, 20, j, 22, c, d);
                    Line(2, j, 4, j, c, d);
                    Line(20, j, 22, j, c, d);
                }
                break;
            case "gpu":
                Box(3, 5.5f, 19, 12, 2, Color.Transparent, c, d);
                Ring(9, 11.5f, 3.3f, c, 1.6f);
                Line(16, 9, 19, 9, c, d);
                Line(16, 13, 19, 13, c, d);
                Line(7, 20.5f, 16, 20.5f, c, d);
                Line(2, 3, 2, 20, c, d);
                break;
            case "ram":
                Box(1.5f, 5, 21, 12, 2, Color.Transparent, c, d);
                for (int i = 6; i <= 18; i += 4)
                    Line(i, 9, i, 13, c, d);
                Line(4, 20, 10, 20, c, d);
                Line(14, 20, 20, 20, c, d);
                break;
            case "disk":
                Box(2, 11, 20, 8, 2.4f, Color.Transparent, c, d);
                Poly(c, d, 2.5f, 12, 5, 5, 19, 5, 21.5f, 12);
                Dot(17.5f, 15, 1.1f, c);
                Line(6, 15, 9, 15, c, d);
                break;
            case "net":
                Box(8, 2, 8, 6, 1.5f, Color.Transparent, c, d);
                Box(1.5f, 16, 8, 6, 1.5f, Color.Transparent, c, d);
                Box(14.5f, 16, 8, 6, 1.5f, Color.Transparent, c, d);
                Poly(c, d, 5.5f, 16, 5.5f, 12, 18.5f, 12, 18.5f, 16);
                Line(12, 8, 12, 12, c, d);
                break;
            case "tasks":
                for (int j = 5; j <= 19; j += 7)
                {
                    Line(8, j, 21, j, c, d);
                    Dot(3, j, 1.5f, c);
                }
                break;
            case "pause":
                Box(5, 4, 4, 16, 1, c);
                Box(15, 4, 4, 16, 1, c);
                break;
            case "play":
                using (var b = new SolidBrush(c))
                    g.FillPolygon(b, new[] { new PointF(6, 3), new PointF(20, 12), new PointF(6, 21) });
                break;
            case "min":
                Line(5, 12, 19, 12, c, d);
                break;
            case "max":
                Box(5, 5, 14, 14, 1, Color.Transparent, c, d);
                break;
            case "restore":
                Box(4, 8, 12, 12, 1, Color.Transparent, c, d);
                Poly(c, d, 8, 7, 8, 4, 20, 4, 20, 16, 17, 16);
                break;
            case "close":
                Line(5, 5, 19, 19, c, d);
                Line(19, 5, 5, 19, c, d);
                break;
            case "pin":
                g.TranslateTransform(12, 12);
                g.RotateTransform(39);
                g.TranslateTransform(-12, -12);
                Poly(c, d, 6, 3, 18, 3, 16, 5, 16, 11, 19, 13, 19, 15, 5, 15, 5, 13, 8, 11, 8, 5, 6, 3);
                Line(12, 15, 12, 22, c, d);
                break;
            case "clock":
                Ring(12, 12, 9.5f, c, d);
                Poly(c, d, 12, 6, 12, 12, 16, 14);
                break;
            case "pc":
                Box(2, 3, 20, 14, 2, Color.Transparent, c, d);
                Line(12, 17, 12, 21, c, d);
                Line(7, 21, 17, 21, c, d);
                break;
            case "next":
                Poly(c, d, 9, 5, 16, 12, 9, 19);
                break;
            case "up":
                Line(12, 3, 12, 21, c, 2);
                Poly(c, 2, 5, 10, 12, 3, 19, 10);
                break;
            case "down":
                Line(12, 3, 12, 21, c, 2);
                Poly(c, 2, 5, 14, 12, 21, 19, 14);
                break;
            case "find":
                Ring(10, 10, 7, c, d);
                Line(15, 15, 21, 21, c, d);
                break;
            case "temp":
                Poly(c, d, 9, 14, 9, 4, 11, 2, 13, 2, 15, 4, 15, 14);
                using (var p = new Pen(c, d)) g.DrawArc(p, 7, 12, 10, 10, -55, 290);
                Line(12, 9, 12, 17, c, 2);
                Dot(12, 17, 2, c);
                break;
            }
            g.Restore(saved);
        }
        void Rail(
            int key, float x, float y, float w, double ratio, Color color, float height = 9, int segments = 46)
        {
            double r = double.IsNaN(ratio) ? 0 : Math.Min(1, Math.Max(0, ratio));
            if (tracking)
                bars[key] = double.IsNaN(ratio) ? double.NaN : r;
            double old = collecting && !highContrast && !double.IsNaN(priorBars[key]) && !double.IsNaN(ratio)
                ? priorBars[key]
                : r;
            float step = w / segments;
            for (int j = 0; j < segments; j++)
            {
                float part = (float)Math.Min(1, Math.Max(0, r * segments - j));
                float bw = step - 2;
                Box(x + step * j, y, bw, height, 1.6f, track);
                if (part > 0 && (old == r || j + 1 <= old * segments && part == 1))
                    Box(x + step * j, y, bw * part, height, 1.6f, A(color, 180 + 75 * j / segments));
            }
            if (old == r)
                return;
            int first = (int)(Math.Min(old, r) * segments);
            traces.Add(new Mover
            {
                Bounds = Device(x, y, w, height, 0),
                Duration = FadeMilliseconds,
                Draw = t =>
                {
                    double edge = (old + (r - old) * FadeWeight(t * prefs.Interval * 1000)) * segments;
                    for (int j = first; j < segments && j < edge; j++)
                        Box(x + step * j, y, (step - 2) * (float)Math.Min(1, edge - j), height, 1.6f,
                            A(color, 180 + 75 * j / segments));
                }
            });
        }
    }
}
