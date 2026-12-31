using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Billy
{
    // Charts of measured history. A trace passes through every reading and
    // sweeps one sample to the left over each interval.
    internal partial class Dashboard
    {
        // Radius of the glow around the marker at the newest reading.
        const float MarkerReach = 8;

        // While the history is filling, expand its scale continuously too.
        internal static float PlotX(float width, int index, int count, int window, float progress)
        {
            float back = index - 1 + progress;
            float span = Math.Min(window - 1, Math.Max(1, count - 2 + progress));
            return width - width * back / Math.Max(1, span);
        }

        // Device pixels reached by a rectangle in layout units, antialiased edges included.
        Rectangle Device(float x, float y, float width, float height, float margin)
        {
            return Rectangle.FromLTRB((int)Math.Floor((x - margin) * scale) - 2,
                (int)Math.Floor((y - margin) * scale) - 2, (int)Math.Ceiling((x + width + margin) * scale) + 2,
                (int)Math.Ceiling((y + height + margin) * scale) + 2);
        }

        Rectangle MarkerBounds(float x, float y, float h)
        {
            return Device(x, y, 0, h, MarkerReach);
        }

        Rectangle TraceBounds(float x, float y, float w, float h, float weight, bool cursor)
        {
            var line = Device(x, y, w, h + .5f, weight / 2);
            return cursor ? Rectangle.Union(line, MarkerBounds(x + w, y, h)) : line;
        }

        static float[] Heights(Series series, int n, float y, float h, double max)
        {
            var ys = new float[n];
            for (int i = 0; i < n; i++)
                ys[i] = y + h - h * (float)Math.Max(0, Math.Min(1, series[i] / max));
            return ys;
        }

        // The measured series is immutable during a sweep. Transition the
        // screen scale so a new or departing maximum cannot teleport all
        // the older points. Both overlaid network lines use the same max.
        Action<float> Rescale(Series series, TraceCurve curve, float[] ys, float y, float h, double max)
        {
            double before;
            bool changed = boundsLast.TryGetValue(series, out before) && before > 0 && before != max;
            boundsNow[series] = max;
            if (!changed)
                return null;
            float[] from = Heights(series, ys.Length, y, h, before);
            return t => curve.MoveScale(from, ys, FadeWeight(t * prefs.Interval * 1000));
        }

        void Plot(Series series, float x, float y, float w, float h, int span, double max, Color c,
            float thickness = 2.2f, bool fill = true, bool cursor = true)
        {
            if (series.Count == 0 || w < 2 || h < 1 || span < 1)
                return;
            int window = span, count = series.Count;
            // Keep one outgoing sample for a continuous sweep at the left edge.
            int n = Math.Min(count, span + 1);
            if (double.IsNaN(max) || max <= 0)
                max = 1;
            float[] ys = Heights(series, n, y, h, max);
            var curve = new TraceCurve(ys, window);
            Action<float> rescale = collecting ? Rescale(series, curve, ys, y, h, max) : null;
            // Pick a renderer by layout and configured density, not the amount of
            // history filled so far. Keep the same one while inspecting or paused.
            bool dense = h > 28 && (page == 1 || compact || h < 40 || prefs.History / prefs.Interval > 140);
            if (dense && n >= 2)
                Tile(x, y, w, h, curve, count, window, c, thickness, fill, cursor, rescale);
            else if (collecting)
                traces.Add(new Mover
                {
                    Bounds = TraceBounds(x, y, w, h, thickness, cursor),
                    Draw = t =>
                    {
                        if (rescale != null)
                            rescale(t);
                        DrawTrace(x, y, w, h, curve, count, window, c, thickness, fill, cursor, t);
                    }
                });
            else
                DrawTrace(x, y, w, h, curve, count, window, c, thickness, fill, cursor, 1);
        }

        // A segment is monotone, so its two crossings in a column bound all
        // visible values. Include both sides of a turn even below one pixel.
        void Tile(float x, float y, float w, float h, TraceCurve curve, int count, int window, Color c, float weight,
            bool fill, bool cursor, Action<float> rescale)
        {
            var ys = curve.Y;
            int left = (int)Math.Round(x * scale), top = (int)Math.Round(y * scale) - 2;
            int width = Math.Max(2, (int)Math.Round(w * scale)), height = (int)Math.Round(h * scale) + 5;
            var tile = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            int[] pixels = new int[width * height], colors = new int[256];
            for (int i = 0; i < 256; i++)
                colors[i] = (i << 24) | ((c.R * i / 255) << 16) | ((c.G * i / 255) << 8) | (c.B * i / 255);
            float[] low = new float[width], high = new float[width];
            float radius = Math.Max(.6f, scale * weight / 2);
            Action<float> paint = t =>
            {
                if (rescale != null)
                    rescale(t);
                Array.Clear(pixels, 0, pixels.Length);
                for (int i = 0; i < width; i++)
                {
                    low[i] = height;
                    high[i] = -1;
                }
                float step = width / Math.Max(1, Math.Min(window - 1, count - 2 + t));
                for (int j = ys.Length - 1; j > 0; j--)
                {
                    if (float.IsNaN(ys[j]) || float.IsNaN(ys[j - 1]))
                        continue;
                    var segment = curve.Between(j, t);
                    float x1 = width - (j - 1 + t) * step;
                    int start = Math.Max(0, (int)x1), end = Math.Min(width, (int)Math.Ceiling(x1 + step));
                    if (end <= start)
                        continue;
                    float a = segment.At(TraceCurve.Parameter((start - x1) / step)) * scale - top;
                    for (int i = start; i < end; i++)
                    {
                        float b = segment.At(TraceCurve.Parameter((i + 1 - x1) / step)) * scale - top;
                        low[i] = Math.Min(low[i], Math.Min(a, b));
                        high[i] = Math.Max(high[i], Math.Max(a, b));
                        a = b;
                    }
                }
                for (int i = 0; i < width; i++)
                {
                    if (high[i] < 0)
                        continue;
                    float a = low[i] - radius, b = high[i] + radius;
                    int k = Math.Max(0, (int)a), end = Math.Min(height, (int)Math.Ceiling(b));
                    for (; k < end; k++)
                    {
                        int intensity = (int)(255 * (Math.Min(k + 1, b) - Math.Max(k, a)));
                        pixels[k * width + i] = colors[Math.Min(255, Math.Max(0, intensity))];
                    }
                    if (fill)
                        for (; k < height - 2; k++)
                            pixels[k * width + i] = colors[8 + 90 * (height - k) / height];
                }
                var bits = tile.LockBits(
                    new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
                }
                finally
                {
                    tile.UnlockBits(bits);
                }
                var save = g.Save();
                g.ResetTransform();
                g.DrawImageUnscaled(tile, left, top);
                g.Restore(save);
                if (cursor)
                    TraceMarker(curve, x + w, c, t);
            };
            if (!collecting)
            {
                using (tile)
                    paint(1);
                return;
            }
            var bounds = new Rectangle(left, top, width, height);
            tiles.Add(tile);
            traces.Add(new Mover
            {
                Bounds = cursor ? Rectangle.Union(bounds, MarkerBounds(x + w, y, h)) : bounds,
                Draw = paint
            });
        }

        void TraceMarker(TraceCurve curve, float x, Color c, float t)
        {
            var ys = curve.Y;
            if (float.IsNaN(ys[0]))
                return;
            float yy = ys.Length < 2 || float.IsNaN(ys[1]) ? ys[0] : curve.GetY(1, t, t);
            Dot(x, yy, 8, A(c, 40));
            Dot(x, yy, 4.4f, c);
            Dot(x, yy, 2, panel);
        }

        // GDI+ can fail while stroking a cubic clipped to a fraction of a
        // device pixel. Evaluate it here, then draw the same bounded polyline
        // for both the outline and the gradient. Keep every visible knot.
        void DrawTrace(float x, float y, float w, float h, TraceCurve curve, int count, int window, Color c,
            float weight, bool fill, bool cursor, float t)
        {
            var ys = curve.Y;
            var axis = TraceCurve.Axis;
            float step = w / Math.Max(1, Math.Min(window - 1, count - 2 + t));
            var points = new List<PointF>(ys.Length * 5 + 1);
            using (var pen = new Pen(c, weight))
            {
                pen.LineJoin = LineJoin.Round;
                for (int i = ys.Length - 1; i >= 0; i--)
                {
                    if (i > 0 && !float.IsNaN(ys[i]) && !float.IsNaN(ys[i - 1]))
                    {
                        float left = PlotX(w, i, count, window, t), right = PlotX(w, i - 1, count, window, t);
                        if (left >= w || right <= 0)
                            continue;
                        float x0 = x + Math.Max(0, left), x1 = x + Math.Min(w, right);
                        if (x1 <= x0)
                            continue;
                        var seg = curve.Between(i, t);
                        float a = left < 0 ? TraceCurve.Parameter(-left / step) : 0;
                        float b = right > w ? TraceCurve.Parameter(t) : 1;
                        if (points.Count == 0)
                            points.Add(new PointF(x0, seg.At(a)));
                        // Both handles are inside the segment. The deviation of
                        // the control polygon from its chord bounds curvature.
                        float dy = seg.End - seg.Start;
                        float bend = Math.Max(Math.Abs(seg.First - seg.Start - dy * axis.First),
                            Math.Abs(seg.Second - seg.Start - dy * axis.Second));
                        int parts = Math.Min(48, (int)Math.Ceiling((b - a) * Math.Sqrt(6 * scale * bend)));
                        for (int k = 1; k < parts; k++)
                        {
                            float u = a + (b - a) * k / parts;
                            float px = x + left + step * axis.At(u);
                            if (px > points[points.Count - 1].X && px < x1)
                                points.Add(new PointF(px, seg.At(u)));
                        }
                        points.Add(new PointF(x1, seg.At(b)));
                        continue;
                    }
                    if (points.Count < 2)
                        continue;
                    var line = points.ToArray();
                    if (fill)
                    {
                        using (var area = new GraphicsPath())
                        using (var brush = new LinearGradientBrush(new PointF(x, y - 1), new PointF(x, y + h + 2),
                            A(c, 98 * c.A / 255), A(c, 9 * c.A / 255)))
                        {
                            area.AddLines(line);
                            area.AddLine(line[line.Length - 1].X, y + h + .5f, line[0].X, y + h + .5f);
                            area.CloseFigure();
                            g.FillPath(brush, area);
                        }
                    }
                    g.DrawLines(pen, line);
                    points.Clear();
                }
            }
            if (cursor)
                TraceMarker(curve, x + w, c, t);
        }
    }
}
