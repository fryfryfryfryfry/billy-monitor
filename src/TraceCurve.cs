using System;

namespace Billy
{
    // Screen coordinates, newest first. Interpolate only for display.
    // Each control lies within its segment. Flat tangents at turning points
    // round the tops and bottoms without moving or averaging any reading.
    internal sealed class TraceCurve
    {
        internal readonly float[] Y;
        readonly float[] handles;
        readonly bool scrolling;
        const float Reach = .46f;

        internal TraceCurve(float[] y, int window)
        {
            Y = (float[])y.Clone();
            scrolling = y.Length > window;
            handles = new float[y.Length];
            Tangents();
        }
        float priorMix = -1;
        internal void MoveScale(float[] from, float[] to, float mix)
        {
            if (mix == priorMix)
                return;
            priorMix = mix;
            for (int i = 0; i < Y.Length; i++)
                Y[i] = mix >= 1 ? to[i] : mix <= 0 ? from[i] : from[i] + (to[i] - from[i]) * mix;
            Tangents();
        }
        void Tangents()
        {
            var y = Y;
            for (int i = 1; i < y.Length - 1; i++)
            {
                handles[i] = 0;
                float before = y[i] - y[i + 1], after = y[i - 1] - y[i];
                if (before * after > 0)
                    handles[i] = Reach * Math.Sign(after) * Math.Min(Math.Abs(before), Math.Abs(after));
            }
        }

        float Handle(int i, float progress)
        {
            // Ease the arriving and departing tangents into place. The last
            // frame of one sample must equal the first frame of the next.
            float h = handles[i];
            if (i == 1)
                h *= progress;
            if (scrolling && i == Y.Length - 2)
                h *= 1 - progress;
            return h;
        }

        internal Segment Between(int older, float progress)
        {
            return new Segment(Y[older], Y[older] + Handle(older, progress),
                Y[older - 1] - Handle(older - 1, progress), Y[older - 1]);
        }
        internal float GetY(int older, float fraction, float progress)
        {
            return Between(older, progress).At(Parameter(fraction));
        }

        // The same horizontal handles give every curve a slightly wider
        // shoulder than a uniform cubic. Invert the shared x coordinate once
        // for the pixel renderer, the clipped ends and the live marker.
        const int Steps = 1024;
        internal static readonly Segment Axis = new Segment(0, Reach, 1 - Reach, 1);
        static readonly float[] inverse = MakeInverse();
        static float[] MakeInverse()
        {
            var a = new float[Steps + 1];
            for (int i = 0; i <= Steps; i++)
            {
                float x = (float)i / Steps, u = x;
                for (int k = 0; k < 4; k++)
                    u -= (Axis.At(u) - x) / (3 * Axis.ThirdSlope(u));
                a[i] = u;
            }
            return a;
        }
        internal static float Parameter(float x)
        {
            if (x <= 0)
                return 0;
            if (x >= 1)
                return 1;
            float f = x * Steps;
            int i = (int)f;
            return inverse[i] + (f - i) * (inverse[i + 1] - inverse[i]);
        }
        internal struct Segment
        {
            internal readonly float Start, First, Second, End;
            internal Segment(float start, float first, float second, float end)
            {
                Start = start;
                First = first;
                Second = second;
                End = end;
            }
            internal float At(float t)
            {
                if (t == 0)
                    return Start;
                if (t == 1)
                    return End;
                float s = 1 - t;
                return Start +
                    t * (3 * s * s * (First - Start) + 3 * s * t * (Second - Start) + t * t * (End - Start));
            }
            internal float ThirdSlope(float t)
            {
                float s = 1 - t;
                return s * s * (First - Start) + 2 * s * t * (Second - First) + t * t * (End - Second);
            }
        }
    }
}
