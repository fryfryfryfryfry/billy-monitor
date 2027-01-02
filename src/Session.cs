using System;
using System.Collections.Generic;
using System.Threading;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace Billy
{
    internal static class InstanceSignal
    {
        internal static string Name()
        {
            string key = Application.ExecutablePath.ToUpperInvariant() +
                (Preferences.SessionOnly ? "|transient" : "") + (Preferences.Preview ? "|preview" : "") +
                (String.IsNullOrEmpty(Preferences.Home) ? "" : "|home|" + Preferences.Home.ToUpperInvariant());
            using (var hash = SHA256.Create())
            {
                return @"Local\BillyMonitor." + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(key)));
            }
        }
        internal static EventWaitHandle Open(out bool first)
        {
            // A copy that someone started as administrator keeps its signal to itself.
            try { return new EventWaitHandle(false, EventResetMode.AutoReset, Name(), out first); }
            catch (UnauthorizedAccessException) { first = false; return null; }
        }
    }
    internal sealed class PendingSamples
    {
        // Only one UI callback is outstanding. Capture every sample through
        // ordinary resizes, but bound memory during an extended UI stall.
        readonly Queue<Snapshot> points = new Queue<Snapshot>();
        int revision;
        internal bool Push(int epoch, Snapshot point)
        {
            lock (points)
            {
                bool post = points.Count == 0;
                if (epoch != revision)
                {
                    points.Clear();
                    revision = epoch;
                }
                if (points.Count == 60)
                    points.Dequeue();
                points.Enqueue(point);
                return post;
            }
        }
        internal Snapshot[] Take(int epoch)
        {
            lock (points)
            {
                var batch = epoch == revision ? points.ToArray() : new Snapshot[0];
                points.Clear();
                return batch;
            }
        }
    }
}
