using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace Billy
{
    // Only display choices belong on disk. Never persist process names, search
    // text, device identifiers or samples. Paths cannot be set in the file.
    internal sealed class Preferences
    {
        public int Theme = 0, Interval = 1, History = 60, StartPage = 0, Threshold = 90;
        public bool Pinned, HideNames, Fahrenheit, NetworkBytes, Remember = true, Compact, ShowGpu = true, Smooth = true;
        public Rectangle Bounds = Rectangle.Empty;

        const string FileName = "preferences.ini";
        const int SizeLimit = 4096;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // A developer or tester can keep a candidate build away from the saved
        // choices by naming another local folder in this environment variable.
        // An unusable value disables saving. It never falls back to the real file.
        internal const string HomeVariable = "BILLY_MONITOR_HOME";
        internal static readonly string Home = Environment.GetEnvironmentVariable(HomeVariable);

        internal static string Folder(string home, string standard)
        {
            if (String.IsNullOrEmpty(home))
                return IsLocal(standard) ? Path.Combine(standard, "Billy Monitor") : null;
            if (home.Length > 200 || home.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !IsLocal(home)) return null;
            string full = Path.GetFullPath(home);
            return String.Equals(full, home, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        static string AppFolder()
        {
            try
            {
                return Folder(Home, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify));
            }
            catch (SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        static bool IsLocal(string path)
        {
            return !String.IsNullOrEmpty(path) && path.Length >= 3 && path[1] == ':' &&
                path[2] == '\\' && new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Fixed;
        }

        public static string FilePath
        {
            get
            {
                string folder = AppFolder();
                return folder == null ? String.Empty : Path.Combine(folder, FileName);
            }
        }

        internal static readonly bool SessionOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "--no-settings") > 0;
        public static Preferences Load() { return SessionOnly ? new Preferences() : Load(AppFolder()); }
        internal static readonly bool Preview = Array.IndexOf(Environment.GetCommandLineArgs(), "--motion-preview") > 0;
        public bool Save() { return SessionOnly || Preview || Save(AppFolder()); }
        public bool Reset() { return SessionOnly || Preview || Reset(AppFolder()); }
        public bool SteadyRows=true;

        // Reject links at the app directory and file. Treat missing paths as
        // normal on first use, while leaving permission errors to the caller.
        static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        static bool Available(string folder)
        {
            return IsLocal(folder) && !IsLink(folder) && !IsLink(Path.Combine(folder, FileName));
        }

        static int Choice(string value, int fallback, params int[] options)
        {
            int number;
            return Int32.TryParse(value, NumberStyles.None, Invariant, out number) &&
                Array.IndexOf(options, number) >= 0 ? number : fallback;
        }

        static bool Flag(string value, bool fallback)
        {
            bool flag;
            return Boolean.TryParse(value, out flag) ? flag : fallback;
        }

        static Rectangle ParseBounds(string value)
        {
            string[] parts = value.Split(',');
            if (parts.Length != 4) return Rectangle.Empty;
            int[] n = new int[4];
            for (int i = 0; i < n.Length; i++)
            {
                if (!Int32.TryParse(parts[i], NumberStyles.AllowLeadingSign, Invariant, out n[i]) ||
                    n[i] < -65535 || n[i] > 65535) return Rectangle.Empty;
            }
            if (n[2] < 1 || n[3] < 1 || n[2] > 16384 || n[3] > 16384) return Rectangle.Empty;
            return new Rectangle(n[0], n[1], n[2], n[3]);
        }

        static Preferences Parse(string text)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in text.Split('\n'))
            {
                int i = line.IndexOf('=');
                if (i > 0) values[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            Func<string, string> get = key => values.ContainsKey(key) ? values[key] : "";
            var p = new Preferences();
            p.Theme = Choice(get("Theme"), p.Theme, 0, 1, 2);
            p.Interval = Choice(get("Interval"), p.Interval, 1, 2, 5);
            p.History = Choice(get("History"), p.History, 60, 300, 900);
            p.StartPage = Choice(get("StartPage"), p.StartPage, 0, 1, 2, 3);
            p.Threshold = Choice(get("Threshold"), p.Threshold, 70, 80, 90, 95, 100);
            p.Pinned = Flag(get("Pinned"), p.Pinned);
            p.HideNames = Flag(get("HideNames"), p.HideNames);
            p.Fahrenheit = Flag(get("Fahrenheit"), p.Fahrenheit);
            p.NetworkBytes = Flag(get("NetworkBytes"), p.NetworkBytes);
            p.Remember = Flag(get("Remember"), p.Remember);
            p.Compact = Flag(get("Compact"), p.Compact);
            p.ShowGpu = Flag(get("ShowGpu"), p.ShowGpu);
            p.Smooth = Flag(get("Smooth"), p.Smooth);
            p.SteadyRows = Flag(get("SteadyRows"),p.SteadyRows);
            if (p.Remember) p.Bounds = ParseBounds(get("Bounds"));
            return p;
        }

        string Serialize()
        {
            var text = new StringBuilder();
            text.AppendFormat(Invariant, "Theme={0}\nInterval={1}\nHistory={2}\nStartPage={3}\nThreshold={4}\n",
                Theme, Interval, History, StartPage, Threshold);
            text.AppendFormat(Invariant, "Pinned={0}\nHideNames={1}\nFahrenheit={2}\nNetworkBytes={3}\n",
                Pinned, HideNames, Fahrenheit, NetworkBytes);
            text.AppendFormat(Invariant, "Remember={0}\nCompact={1}\nShowGpu={2}\n", Remember, Compact, ShowGpu);
            text.AppendFormat(Invariant, "Smooth={0}\n", Smooth);
            text.AppendFormat(Invariant, "SteadyRows={0}\n", SteadyRows);
            if (Remember && !Bounds.IsEmpty)
                text.AppendFormat(Invariant, "Bounds={0},{1},{2},{3}\n", Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height);
            return text.ToString();
        }

        // The overloads below let tests operate entirely in a temporary folder.
        internal static Preferences Load(string folder)
        {
            try
            {
                if (!Available(folder)) return new Preferences();
                using (var file = new FileStream(Path.Combine(folder, FileName), FileMode.Open,
                    FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (file.Length > SizeLimit) return new Preferences();
                    using (var reader = new StreamReader(file, Encoding.UTF8))
                        return Parse(reader.ReadToEnd());
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            return new Preferences();
        }

        internal bool Save(string folder)
        {
            try
            {
                if (!Available(folder)) return false;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, FileName);
                string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                bool cleanup = false;
                try
                {
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        cleanup = true;
                        byte[] bytes = Encoding.UTF8.GetBytes(Serialize());
                        file.Write(bytes, 0, bytes.Length);
                        file.Flush(true);
                    }
                    // Keep the previous file intact if writing or replacement fails.
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                    cleanup = false;
                    return true;
                }
                finally { if (cleanup) File.Delete(temp); }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
        }

        internal bool Reset(string folder)
        {
            try
            {
                if (!Available(folder)) return false;
                File.Delete(Path.Combine(folder, FileName));
                return true;
            }
            catch (DirectoryNotFoundException) { return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
            catch (ArgumentException) { return false; }
        }
    }
}
