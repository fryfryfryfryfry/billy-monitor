using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Billy
{
    // A part of the picture that changes between two samples: a sweeping
    // trace, a growing bar or a digit that fades in.
    internal sealed class Mover
    {
        // The device pixels this part can reach.
        internal Rectangle Bounds;
        internal Action<float> Draw;
        // Milliseconds after a sample at which the part comes to rest.
        // Zero for a part that moves until the next sample.
        internal int Duration;

        internal bool AtRest(float before, float now)
        {
            return Duration > 0 && before >= Duration && now >= Duration;
        }
    }

    // The source has one value per sample. A render clock reveals the newest
    // measured segment over the next interval. Never write a frame into history.
    internal partial class Dashboard
    {
        // Larger windows draw each sample once instead of animating.
        internal const long LargestAnimatedArea = 16588800;
        const int SourceCopy = 0x00CC0020;

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("gdi32.dll", ExactSpelling = true)]
        static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX,
            int sourceY, int operation);

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<Mover> traces = new List<Mover>();
        readonly List<Bitmap> tiles = new List<Bitmap>();
        readonly List<Rectangle> moved = new List<Rectangle>();
        Dictionary<Series, double> boundsNow = new Dictionary<Series, double>();
        Dictionary<Series, double> boundsLast = new Dictionary<Series, double>();
        // The still layer holds everything that waits for the next sample. The
        // frame is the window's picture: the still layer with the moving parts
        // drawn over it. Between samples only the moving parts are redrawn.
        BufferedGraphics still, frame;
        readonly BufferedGraphicsContext stillContext = new BufferedGraphicsContext();
        readonly BufferedGraphicsContext frameContext = new BufferedGraphicsContext();
        Size bufferSize;
        // Progress of the picture held in the frame. Negative when it holds none.
        float frameAt = -1;
        bool collecting;
        bool finishedWhileInspecting;
        internal bool dirty = true, allowMotion = true;

        internal bool Moving
        {
            get
            {
                return prefs.Smooth && allowMotion && !paused && inspect < 0 && (compact || page != 4) &&
                    data.cpu.Count >= 2 && !double.IsNaN(data.stamps[1]);
            }
        }

        internal bool NeedsFrame
        {
            get
            {
                // Leave time for one more frame at the slowest pacing, so a sweep comes to rest.
                return Moving && clock.ElapsedMilliseconds <= prefs.Interval * 1000 + 120;
            }
        }

        internal float Progress
        {
            get
            {
                if (!Moving || finishedWhileInspecting)
                    return 1;
                return Math.Min(1f, (float)clock.Elapsed.TotalSeconds / prefs.Interval);
            }
        }

        void ClearTraces()
        {
            traces.Clear();
            foreach (var tile in tiles)
                tile.Dispose();
            tiles.Clear();
        }

        internal void Accept(Snapshot sample)
        {
            data.Add(sample);
            var held = boundsLast;
            boundsLast = boundsNow;
            boundsNow = held;
            boundsNow.Clear();
            if (data.cpu.Count < 2)
                boundsLast.Clear();
            AdvanceReadings();
            finishedWhileInspecting = false;
            clock.Restart();
            dirty = true;
        }

        internal void ReleaseCache()
        {
            boundsLast.Clear();
            boundsNow.Clear();
            ResetReadings();
            ClearTraces();
            if (still != null)
            {
                still.Dispose();
                frame.Dispose();
                still = frame = null;
            }
            frameAt = -1;
            dirty = true;
        }

        bool Animated(int width, int height)
        {
            return Moving && (long)width * height <= LargestAnimatedArea;
        }

        // True when the frame holds a finished picture of this size.
        bool Current(int width, int height)
        {
            return !dirty && frame != null && frameAt >= 0 && bufferSize.Width == width && bufferSize.Height == height;
        }

        // Draws the picture for one moment onto any surface.
        internal void PaintFrame(Graphics target, int width, int height, float progress)
        {
            if (width < 1 || height < 1)
                return;
            if (!Animated(width, height))
            {
                finishedWhileInspecting = true;
                ReleaseCache();
                TrackReadings(target, width, height);
                return;
            }
            Reserve(target, width, height);
            if (dirty)
                Rebuild(width, height);
            Compose(progress);
            frame.Render(target);
        }

        // Paints the window. An animated view keeps its layers between frames.
        // Any other view is drawn into a buffer that lives for this call only.
        internal void Show(Graphics window, int width, int height)
        {
            if (width < 1 || height < 1)
                return;
            if (Animated(width, height) && Current(width, height))
                frame.Render(window);
            else if (Animated(width, height))
                PaintFrame(window, width, height, Progress);
            else
                using (var buffer = BufferedGraphicsManager.Current.Allocate(window, new Rectangle(0, 0, width, height)))
                {
                    PaintFrame(buffer.Graphics, width, height, 1);
                    buffer.Render();
                }
        }

        // Moves the window's picture to the present moment. Returns the pixels
        // to repaint, or null when the window has to be painted in full.
        internal IList<Rectangle> Advance(int width, int height)
        {
            if (!Animated(width, height) || !Current(width, height))
                return null;
            Compose(Progress);
            return moved;
        }

        void Reserve(Graphics like, int width, int height)
        {
            if (still != null && bufferSize.Width == width && bufferSize.Height == height)
                return;
            if (still != null)
                ReleaseCache();
            bufferSize = new Size(width, height);
            var area = new Rectangle(0, 0, width, height);
            stillContext.MaximumBuffer = frameContext.MaximumBuffer = new Size(width + 1, height + 1);
            still = stillContext.Allocate(like, area);
            frame = frameContext.Allocate(like, area);
        }

        // Cache the static layout. Later frames repaint just the sweep and changed glyphs.
        void Rebuild(int width, int height)
        {
            ClearTraces();
            collecting = true;
            try
            {
                TrackReadings(still.Graphics, width, height);
            }
            finally
            {
                collecting = false;
            }
            dirty = false;
            frameAt = -1;
        }

        void Compose(float progress)
        {
            bool whole = frameAt < 0;
            moved.Clear();
            if (whole)
                still.Render(frame.Graphics);
            else if (progress != frameAt)
                RestoreMoved(progress);
            if (whole || moved.Count > 0)
                DrawMovers(progress, whole);
            frameAt = progress;
        }

        // Puts the still layer back under every part that changed since the last frame.
        void RestoreMoved(float progress)
        {
            float before = frameAt * prefs.Interval * 1000, now = progress * prefs.Interval * 1000;
            Collect(traces, before, now);
            Collect(fades, before, now);
            IntPtr source = still.Graphics.GetHdc();
            try
            {
                IntPtr target = frame.Graphics.GetHdc();
                try
                {
                    foreach (var part in moved)
                        BitBlt(target, part.X, part.Y, part.Width, part.Height, source, part.X, part.Y, SourceCopy);
                }
                finally
                {
                    frame.Graphics.ReleaseHdc(target);
                }
            }
            finally
            {
                still.Graphics.ReleaseHdc(source);
            }
        }

        void Collect(List<Mover> parts, float before, float now)
        {
            var area = new Rectangle(Point.Empty, bufferSize);
            foreach (var part in parts)
            {
                var bounds = Rectangle.Intersect(part.Bounds, area);
                if (!bounds.IsEmpty && !part.AtRest(before, now) && !Covered(bounds))
                    moved.Add(bounds);
            }
        }

        bool Covered(Rectangle bounds)
        {
            foreach (var part in moved)
                if (part.Contains(bounds))
                    return true;
            return false;
        }

        bool Touched(Rectangle bounds)
        {
            foreach (var part in moved)
                if (part.IntersectsWith(bounds))
                    return true;
            return false;
        }

        // A part at rest is drawn again only where a moving part crossed it.
        void DrawMovers(float progress, bool whole)
        {
            g = frame.Graphics;
            var state = g.Save();
            try
            {
                if (!whole)
                    ClipToMoved();
                g.ScaleTransform(scale, scale);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawParts(traces, progress, whole);
                g.ResetTransform();
                DrawParts(fades, progress, whole);
            }
            finally
            {
                g.Restore(state);
                g = null;
            }
        }

        void ClipToMoved()
        {
            using (var clip = new Region(Rectangle.Empty))
            {
                foreach (var part in moved)
                    clip.Union(part);
                g.Clip = clip;
            }
        }

        void DrawParts(List<Mover> parts, float progress, bool whole)
        {
            foreach (var part in parts)
                if (whole || Touched(part.Bounds))
                    part.Draw(progress);
        }
    }
}
