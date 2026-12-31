using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Billy
{
    internal partial class Dashboard
    {
        // Only presentation changes between samples. Keep the original formatted
        // values (and units) together. Never invent intermediate measurements.
        internal const int FadeMilliseconds = 380;
        internal const int IdentityMilliseconds = 320;
        internal static float FadeWeight(float elapsedMs)
        {
            return Ease(elapsedMs / FadeMilliseconds);
        }
        static float Ease(float fraction)
        {
            float t = Math.Max(0, Math.Min(1, fraction));
            return t * t * (3 - 2 * t);
        }
        sealed class ReadingInk
        {
            internal string value, suffix;
            internal float x, y, size, width, suffixSize, suffixX, suffixY;
            internal int weight, alignment, suffixWeight;
            internal Color color, accent;
            internal object source;
            internal void Draw(Dashboard d)
            {
                d.Text(value, x, y, size, color, weight, alignment, width);
                if (!String.IsNullOrEmpty(suffix))
                    d.Text(suffix, suffixX, suffixY, suffixSize, accent, suffixWeight);
            }
            internal float Span(Dashboard d)
            {
                float w = d.Length(value, size, weight);
                if (width > 0)
                    w = Math.Min(w, width);
                if (!String.IsNullOrEmpty(suffix))
                    w = Math.Max(w, suffixX - x + d.Length(suffix, suffixSize, suffixWeight));
                return w;
            }
        }
        Dictionary<string, ReadingInk> priorInk = new Dictionary<string, ReadingInk>();
        Dictionary<string, ReadingInk> ink = new Dictionary<string, ReadingInk>();
        readonly List<Mover> fades = new List<Mover>();
        double[] bars = new double[4], priorBars = new double[4];
        void ClearBars(double[] values)
        {
            for (int i = 0; i < values.Length; i++)
                values[i] = double.NaN;
        }
        bool tracking;
        string layout;
        internal int Fades
        {
            get {
                return fades.Count;
            }
        }
        void ResetReadings()
        {
            newGraphs.Clear();
            oldGraphs.Clear();
            priorInk.Clear();
            ink.Clear();
            fades.Clear();
            layout = null;
            ClearBars(bars);
            ClearBars(priorBars);
        }
        void AdvanceReadings()
        {
            StepRowGraphs();
            var temp = priorInk;
            priorInk = ink;
            ink = temp;
            ink.Clear();
            fades.Clear();
            var swap = priorBars;
            priorBars = bars;
            bars = swap;
            ClearBars(bars);
            if (data.cpu.Count < 2)
            {
                priorInk.Clear();
                oldGraphs.Clear();
                ResetRanks();
            }
        }
        void TrackReadings(Graphics target, int width, int height)
        {
            string id = String.Join("/", width, height, page, compact, light, highContrast, corePage,
                prefs.HideNames, prefs.ShowGpu, prefs.NetworkBytes, prefs.Fahrenheit, prefs.Interval, prefs.History,
                order, descending, offset, query, steadyRows);
            if (id != layout || !collecting)
                ResetReadings();
            layout = id;
            ink.Clear();
            fades.Clear();
            tracking = true;
            try
            {
                Render(target, width, height);
            }
            finally
            {
                tracking = false;
            }
        }
        int ValueMix(float progress)
        {
            return (int)Math.Round(256 * FadeWeight(progress * prefs.Interval * 1000));
        }
        int IdentityMix(float progress)
        {
            return (int)Math.Round(256 * Ease(progress * prefs.Interval * 1000 / IdentityMilliseconds));
        }
        void Reading(string key, string value, float x, float y, float size, Color color, int wt = 0, int align = 0,
            float w = 0, string suffix = null, float sx = 0, float sy = 0, float ss = 0,
            Color accent = default(Color), int sw = 0, object source = null)
        {
            var next = new ReadingInk { value = value, x = x, y = y, size = size, color = color, weight = wt,
                alignment = align, width = w, suffix = suffix, suffixX = sx, suffixY = sy, suffixSize = ss,
                suffixWeight = sw, accent = accent, source = source };
            if (tracking)
                ink[key] = next;
            ReadingInk old;
            bool slot = key.StartsWith("slot/", StringComparison.Ordinal);
            if (!collecting || highContrast || !priorInk.TryGetValue(key, out old) ||
                (!slot && old.source != source) || old.size != size || old.x != x || old.y != y ||
                old.alignment != align || (old.value == value && old.suffix == suffix && old.color == color) ||
                (!slot &&
                    (String.IsNullOrEmpty(value) || String.IsNullOrEmpty(old.value) || value.Contains("—") ||
                        old.value.Contains("—"))))
            {
                next.Draw(this);
                return;
            }
            // Render both states once, at the same physical pixel positions as the
            // static text. Blend premultiplied pixels so common strokes stay opaque.
            float span = Math.Max(old.Span(this), next.Span(this)), pad = size * .32f + 3;
            int left = (int)Math.Floor((x - span * align / 2 - pad) * scale);
            int top = (int)Math.Floor((y - size) * scale);
            int width = (int)Math.Ceiling((span + 2 * pad) * scale) + 2;
            int height = (int)Math.Ceiling(2 * size * scale) + 2;
            var tile = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            tiles.Add(tile);
            int[] a = Raster(tile, old, left, top), b = Raster(tile, next, left, top);
            int[] indices = new int[a.Length];
            int count = 0;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    indices[count++] = i;
            int[] pixels = (int[])b.Clone();
            int last = 256;
            bool rename = slot && old.source != source && (key.EndsWith("/name") || key.EndsWith("/pid"));
            fades.Add(new Mover
            {
                Bounds = new Rectangle(left, top, width, height),
                Duration = FadeMilliseconds,
                Draw = progress =>
                {
                    int mix = rename ? IdentityMix(progress) : ValueMix(progress);
                    if (last != mix)
                    {
                        for (int j = 0; j < count; j++)
                        {
                            int i = indices[j];
                            pixels[i] = MixPixel(a[i], b[i], mix);
                        }
                        var area = new Rectangle(0, 0, width, height);
                        var bits = tile.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                        try
                        {
                            Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
                        }
                        finally
                        {
                            tile.UnlockBits(bits);
                        }
                        last = mix;
                    }
                    g.DrawImageUnscaled(tile, left, top);
                }
            });
        }
        internal static int MixPixel(int a, int b, int mix)
        {
            const uint mask = 0x00ff00ff;
            uint l = (uint)(256 - mix), r = (uint)mix, u = (uint)a, v = (uint)b;
            uint rb = ((u & mask) * l + (v & mask) * r + 0x00800080) >> 8;
            uint ag = ((u >> 8 & mask) * l + (v >> 8 & mask) * r + 0x00800080);
            return unchecked((int)((rb & mask) | (ag & 0xff00ff00)));
        }
        int[] Raster(Bitmap tile, ReadingInk reading, int left, int top)
        {
            var saved = g;
            using (var layer = Graphics.FromImage(tile))
            {
                g = layer;
                try
                {
                    g.Clear(Color.Transparent);
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.TranslateTransform(-left, -top);
                    g.ScaleTransform(scale, scale);
                    reading.Draw(this);
                }
                finally
                {
                    g = saved;
                }
            }
            var pixels = new int[tile.Width * tile.Height];
            var bits = tile.LockBits(
                new Rectangle(0, 0, tile.Width, tile.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            }
            finally
            {
                tile.UnlockBits(bits);
            }
            return pixels;
        }
    }
}
