using Billy;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace Billy
{
    internal partial class Dashboard
    {
        internal IList<Rectangle> Moved
        {
            get
            {
                return moved;
            }
        }

        // Makes the next frame start again from the still layer alone.
        internal void ForgetFrame()
        {
            frameAt = -1;
        }
    }
}

// Between samples only the moving parts of the picture are redrawn. Each such
// frame must equal a picture drawn from nothing at the same moment.
internal static class FrameTests
{
    const int Width = 1180, Height = 860, Threads = 24;
    static readonly DateTime Start = new DateTime(2026, 3, 1, 9, 30, 0);
    static readonly float[] Moments = { 0f, .03f, .2f, .2f, .379f, .381f, .6f, 1f, 1f, .5f, .1f };
    static int checks;

    static void Check(bool ok, string label)
    {
        if (!ok)
            throw new InvalidOperationException(label);
        checks++;
    }

    static double Clamp(double value)
    {
        return Math.Min(100, Math.Max(0, value));
    }

    static Snapshot Sample(int t)
    {
        var random = new Random(977 + t);
        var v = new Snapshot { time = Start.AddSeconds(t), Free = 618 - t % 3, Capacity = 1024, CpuTemp = 49 + t % 5 };
        var s = v.sys;
        s.Adapter = "Ethernet";
        s.Uptime = 32456 + t;
        s.TotalMiB = 65536;
        s.UsedMiB = 26143 + 2840 * Math.Sin(.2 * t);
        s.ClockMHz = 3850 + 200 * Math.Cos(.06 * t);
        s.Threads = Enumerable.Range(0, Threads).Select(i => Clamp(30 + 25 * Math.Cos(t * .27 + i) + 30 * random.NextDouble())).ToArray();
        s.Cpu = s.Threads.Average();
        s.NetDown = 1500000 * (1 + Math.Sin(.19 * t)) * (t % 5 == 0 ? 20 : 1);
        s.NetUp = 140000 * (1 + Math.Cos(.78 * t));
        s.DiskBusy = Clamp(15 * random.NextDouble() + (t % 4 == 0 ? 40 : 0));
        s.DiskRead = s.DiskBusy * 180000;
        s.DiskWrite = 90000 + random.NextDouble() * 1300000;
        v.gpu = new GpuSample { Name = "Example Graphics", Load = Clamp(45 + 28 * Math.Cos(.27 * t)), Temperature = 54 + t % 3,
            Power = 81 + 9 * (t % 5), PowerLimit = 450, TotalMiB = 24576, UsedMiB = 4800 + 300 * (t % 4), ClockMHz = 1845 + t % 5,
            MemClockMHz = 6850, Fan = 25 + t % 2, Encoder = 21, Decoder = 14 };
        var rows = Enumerable.Range(0, 30).Select(i => new ProcessRow { Pid = 100 + 4 * i, Name = "Example " + i,
            Cpu = Clamp(3 * (1.2 + Math.Sin(.9 * t + 2 * i))), MiB = 1750.0 / (1 + i) + t % 3,
            ReadBps = 500000 * random.NextDouble(), WriteBps = 250000 * random.NextDouble() }).ToArray();
        v.procs = new ProcessSample { Rows = rows, Count = rows.Length, ThreadCount = 8400 + t % 9, HandleCount = 238500 + t % 17 };
        return v;
    }

    static Dashboard View(int page, bool compact, bool light, int history, bool steady)
    {
        var d = new Dashboard();
        d.prefs.Theme = light ? 1 : 2;
        d.prefs.History = history;
        d.prefs.SteadyRows = steady;
        d.Palette(false, false);
        d.processor = "Example desktop processor";
        d.data.logical = Enumerable.Range(0, Threads).Select(i => new Series(902)).ToArray();
        d.compact = compact;
        d.GoTo(page);
        return d;
    }

    static int[] Pixels(BufferedGraphics surface, int width, int height)
    {
        using (var copy = new Bitmap(width, height, PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(copy))
                surface.Render(g);
            var area = new Rectangle(0, 0, width, height);
            var bits = copy.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                var pixels = new int[width * height];
                Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
                return pixels;
            }
            finally
            {
                copy.UnlockBits(bits);
            }
        }
    }

    // Null when the pictures match. Otherwise where they differ.
    static string Difference(int[] partial, int[] whole, int width)
    {
        int count = 0, left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1, largest = 0;
        for (int i = 0; i < partial.Length; i++)
        {
            if (partial[i] == whole[i])
                continue;
            count++;
            for (int shift = 0; shift < 24; shift += 8)
                largest = Math.Max(largest, Math.Abs((partial[i] >> shift & 255) - (whole[i] >> shift & 255)));
            left = Math.Min(left, i % width);
            right = Math.Max(right, i % width);
            top = Math.Min(top, i / width);
            bottom = Math.Max(bottom, i / width);
        }
        if (count == 0)
            return null;
        return "differs from a full redraw in " + count + " pixels between " + left + "," + top + " and " + right + "," +
            bottom + " by up to " + largest + " of 255";
    }

    static BufferedGraphics Surface(BufferedGraphicsContext context, Graphics screen, int width, int height)
    {
        context.MaximumBuffer = new Size(width + 1, height + 1);
        return context.Allocate(screen, new Rectangle(0, 0, width, height));
    }

    // Draw each frame from the one before it, then again from the still layer
    // alone. Both use the same layer, so only the partial repaint can differ.
    static void Compare(string name, int width, int height, int page, bool compact, bool light, int history, bool steady)
    {
        using (var d = View(page, compact, light, history, steady))
        using (var screen = Graphics.FromHwnd(IntPtr.Zero))
        using (var context = new BufferedGraphicsContext())
        using (var surface = Surface(context, screen, width, height))
        {
            int filled = Math.Min(history, 150) + 4;
            long redrawn = 0, frames = 0;
            for (int t = 0; t < filled + 9; t++)
            {
                if (t == filled + 3)
                    t += 4;
                d.Accept(Sample(t));
                // The view right after a gap is drawn once from nothing and never
                // repainted in part. Windows can draw the same text a shade
                // differently the next time, so only the next sample is compared.
                if (t < filled || !d.Moving)
                    continue;
                foreach (float moment in Moments)
                {
                    d.PaintFrame(surface.Graphics, width, height, moment);
                    var partial = Pixels(surface, width, height);
                    redrawn += d.Moved.Sum(part => (long)part.Width * part.Height);
                    frames++;
                    d.ForgetFrame();
                    d.PaintFrame(surface.Graphics, width, height, moment);
                    string difference = Difference(partial, Pixels(surface, width, height), width);
                    Check(difference == null, name + " at sample " + t + " moment " + moment + " " + difference);
                }
            }
            Check(redrawn > 0, name + " animates");
            Check(redrawn < frames * width * height * 6 / 10, name + " redraws less than the window");
        }
    }

    static void Window()
    {
        using (var d = View(0, false, false, 60, true))
        using (var screen = Graphics.FromHwnd(IntPtr.Zero))
        using (var context = new BufferedGraphicsContext())
        using (var window = Surface(context, screen, Width, Height))
        {
            var area = new Rectangle(0, 0, Width, Height);
            for (int t = 0; t < 8; t++)
                d.Accept(Sample(t));
            Check(d.Advance(Width, Height) == null, "The first picture is painted in full");
            d.Show(window.Graphics, Width, Height);
            var moved = d.Advance(Width, Height);
            Check(moved != null && moved.Count > 0 && moved.All(area.Contains), "Later frames name the pixels that moved");
            Check(d.Advance(Width + 1, Height) == null, "A resized window is painted in full");
            d.Accept(Sample(8));
            Check(d.Advance(Width, Height) == null, "A new sample is painted in full");
            d.Show(window.Graphics, Width, Height);
            d.paused = true;
            Check(d.Advance(Width, Height) == null, "A paused view is not animated");
            d.Show(window.Graphics, Width, Height);
            var held = Pixels(window, Width, Height);
            d.Show(window.Graphics, Width, Height);
            Check(held.SequenceEqual(Pixels(window, Width, Height)), "A paused view stays as it is");
        }
        var settled = new Mover { Duration = 380 };
        Check(!settled.AtRest(100, 400) && !settled.AtRest(400, 100) && settled.AtRest(380, 900), "A fade rests once it ends");
        Check(!new Mover().AtRest(500, 900), "A sweep never rests");
    }

    [STAThread]
    public static int Main()
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        foreach (bool light in new[] { false, true })
        {
            for (int page = 0; page < 4; page++)
                Compare("Page " + page + (light ? " light" : " dark"), Width, Height, page, false, light, 60, true);
            Compare("Compact" + (light ? " light" : " dark"), 490, 324, 0, true, light, 60, true);
        }
        Compare("Dense overview", Width, Height, 0, false, false, 300, true);
        Compare("Changing ranks", Width, Height, 2, false, false, 60, false);
        Compare("Tall window", 1280, 1392, 0, false, false, 60, true);
        Window();
        Console.WriteLine("Frame tests passed: {0}", checks);
        return 0;
    }
}
