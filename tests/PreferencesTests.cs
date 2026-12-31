using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Billy;

internal static class PreferencesTests
{
    static int checks;

    static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        checks++;
    }

    static bool Defaults(Preferences p)
    {
        return p.Theme == 0 && p.History == 60 && p.Interval == 1 && p.StartPage == 0 &&
            p.Threshold == 90 && !p.Pinned && !p.HideNames && !p.Fahrenheit && !p.NetworkBytes &&
            p.Remember && !p.Compact && p.ShowGpu && p.Smooth && p.Bounds.IsEmpty;
    }

    static void Run(string folder)
    {
        string path = Path.Combine(folder, "preferences.ini");
        Check(Defaults(Preferences.Load(folder)), "Defaults on first run");
        Check(new Preferences().Reset(folder), "Reset before first save");
        Check(!Directory.Exists(folder), "Reading preferences does not create files");
        Check(!new Preferences().Save(null) && !new Preferences().Save("relative"), "No current directory fallback");
        Check(!new Preferences().Save(@"\\invalid.example\share"), "Reject UNC paths");
        string local = Path.GetPathRoot(folder) + "Example";
        Check(Preferences.Folder(null, local) == Path.Combine(local, "Billy Monitor") &&
            Preferences.Folder("", local) == Path.Combine(local, "Billy Monitor"), "Standard folder without an override");
        Check(Preferences.Folder(folder, local) == folder, "Isolated folder replaces the standard one");
        foreach (string bad in new[] { "relative", @"\\invalid.example\share", folder + @"\..\other", folder + @"\.",
            "C:", "|", new String('x', 201) })
            Check(Preferences.Folder(bad, local) == null, "Unusable override never falls back " + bad);
        Check(Preferences.Folder(null, "relative") == null && Preferences.HomeVariable == "BILLY_MONITOR_HOME", "No relative standard folder");

        var expected = new Rectangle(-1920, -1080, 1460, 1030);
        var p = new Preferences {
            Theme = 2, Interval = 5, History = 900, StartPage = 3, Threshold = 95,
            Pinned = true, HideNames = true, Fahrenheit = true, NetworkBytes = true,
            Compact = true, ShowGpu = false, Smooth = false, Bounds = expected
        };
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
        Check(p.Save(folder), "Initial save");
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var q = Preferences.Load(folder);
        Check(q.Theme == 2 && q.Interval == 5 && q.History == 900 && q.StartPage == 3 &&
            q.Threshold == 95, "Numerical settings");
        Check(q.Pinned && q.HideNames && q.Fahrenheit && q.NetworkBytes &&
            q.Remember && q.Compact && !q.ShowGpu, "Flags");
        Check(q.Bounds == expected, "Negative monitor coordinates survive culture change");
        Check(!q.Smooth, "Motion preference");

        p.Remember = false;
        Check(p.Save(folder), "Atomic replacement");
        Check(!File.ReadAllText(path).Contains("Bounds="), "No saved geometry when disabled");
        File.AppendAllText(path, "Bounds=40,50,1600,900\n");
        q = Preferences.Load(folder);
        Check(q.Bounds.IsEmpty && !q.Remember, "Stale coordinates ignored");

        File.WriteAllText(path, "Theme=1\r\n Interval = 2\r\nHistory=300\nthreshold=80\nStartPage=2\n" +
            "HideNames=tRuE\nunknown=value\nMalformed\n=invalid\n", Encoding.UTF8);
        q = Preferences.Load(folder);
        Check(q.Theme == 1 && q.Interval == 2 && q.History == 300 && q.Threshold == 80 &&
            q.StartPage == 2 && q.HideNames && q.Remember, "Tolerate BOM, whitespace and unknown keys");
        foreach (var threshold in new[] { 70, 80, 90, 95, 100 })
        {
            p.Threshold = threshold;
            Check(p.Save(folder) && Preferences.Load(folder).Threshold == threshold, "Threshold " + threshold);
        }
        File.WriteAllText(path, "Theme=-1\nInterval=0\nHistory=301\nStartPage=4\nThreshold=101\n" +
            "Pinned=ok\nRemember=no\nShowGpu=1234\nCompact=x\n");
        Check(Defaults(Preferences.Load(folder)), "Invalid choices do not reach the UI");
        foreach (string bounds in new[] { "0,0,0,900", "0,0,900,-1", "0,0,16385,900", "-65536,0,900,900",
            "2147483647,0,1,1", "0,0,1,2147483648", "1,2,3", "1,2,3,4,5", "one,2,3,4" })
        {
            File.WriteAllText(path, "HideNames=True\nBounds=" + bounds);
            q = Preferences.Load(folder);
            Check(q.Bounds.IsEmpty && q.HideNames, "Invalid rectangle isolated from other settings");
        }
        File.WriteAllText(path, "Pinned=True\n" + new String('x', 4096));
        Check(Defaults(Preferences.Load(folder)), "Oversized file rejected");
        Check(p.Save(folder), "Replace oversized file");
        string old = File.ReadAllText(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check(Defaults(Preferences.Load(folder)), "No read when locked");
            Check(!new Preferences().Save(folder), "Report failed replacement");
            Check(!p.Reset(folder), "Report failed reset");
        }
        Check(File.ReadAllText(path) == old, "Previous preferences preserved");
        Check(Directory.GetFiles(folder).Length == 1, "Failed save cleaned up temporary file");
        var unrelated = Path.Combine(folder, "other.txt");
        File.WriteAllText(unrelated, "Keep");
        Check(p.Reset(folder) && !File.Exists(path), "Delete only preferences");
        Check(File.ReadAllText(unrelated) == "Keep", "Preserve unrelated files");
        Check(p.Reset(folder) && Defaults(Preferences.Load(folder)), "Repeat reset");
        Check(!p.Save(unrelated), "Handle invalid directory");
    }

    public static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "BillyPreferencesTests-" + Guid.NewGuid().ToString("N"));
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Run(folder);
            Console.WriteLine("Preferences: {0} checks passed", checks);
            return 0;
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
