// Run: test.bat
using System;
using System.Collections.Generic;

internal static class Tests
{
    private static int failed;
    private static readonly Rect Mon = new Rect(0, 0, 1920, 1080), Work = new Rect(0, 0, 1920, 1032);
    private static readonly HashSet<string> Apps = Detector.ParseApps(new[] { "# comment", "", " chrome ", "vlc" });

    private static Win W(string p, Rect r, bool caption) { return new Win { Process = p, Bounds = r, HasCaption = caption }; }

    private static void Check(string name, bool expected, Rect work, params Win[] w)
    {
        bool ok = Detector.VideoOn(w, Mon, work, Apps) == expected;
        if (!ok) failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + name);
    }

    private static int Main()
    {
        Rect small = new Rect(100, 100, 900, 700), second = new Rect(1920, -154, 3840, 926);
        Check("empty desktop", false, Work);
        Check("browser fullscreen", true, Work, W("chrome", Mon, false));
        Check("process name ignores case", true, Work, W("VLC", Mon, false));
        Check("game fullscreen", false, Work, W("hl2", Mon, false));
        Check("browser maximized", false, Work, W("chrome", Work, true));
        Check("browser maximized, auto-hidden taskbar", false, Mon, W("chrome", Mon, true));
        Check("small window over the video", true, Work, W("notepad", small, true), W("chrome", Mon, false));
        Check("game over the video", false, Work, W("hl2", Mon, false), W("chrome", Mon, false));
        Check("maximized window over the video", false, Work, W("code", Work, true), W("chrome", Mon, false));
        Check("video on the other monitor", false, Work, W("chrome", second, false));
        Check("game here, video on the other monitor", false, Work, W("chrome", second, false), W("hl2", Mon, false));
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
