// Hides the HalfLife overlay while a video is fullscreen on the overlay's monitor.
// Built with the C# compiler that ships with Windows (see build.bat), so C# 5 only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal struct Rect
{
    public int Left, Top, Right, Bottom;
    public Rect(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
    public bool Covers(Rect o)
    {
        return Left <= o.Left && Top <= o.Top && Right >= o.Right && Bottom >= o.Bottom;
    }
}

internal sealed class Win
{
    public Rect Bounds;
    public bool HasCaption;
    public string Process;
}

internal static class Detector
{
    // Windows come in z-order, topmost first. The first one that fills the monitor is what
    // the user is looking at: a video only counts when nothing full-size is on top of it.
    // A maximized window can also fill the monitor (auto-hidden taskbar); it keeps its caption.
    public static bool VideoOn(IEnumerable<Win> windows, Rect monitor, Rect workArea, HashSet<string> videoApps)
    {
        foreach (Win w in windows)
        {
            if (!w.Bounds.Covers(workArea)) continue;
            return w.Bounds.Covers(monitor) && !w.HasCaption && videoApps.Contains(w.Process);
        }
        return false;
    }

    public static HashSet<string> ParseApps(IEnumerable<string> lines)
    {
        var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in lines)
        {
            string s = raw.Trim();
            if (s.Length > 0 && s[0] != '#') apps.Add(s);
        }
        return apps;
    }
}

internal static class Program
{
    private const string Group = "HalfLife";

    private static HashSet<string> apps;
    private static bool hidden;
    private static int misses;

    [STAThread]
    private static int Main(string[] args)
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }

        string list = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "video-apps.txt");
        apps = Detector.ParseApps(File.Exists(list) ? File.ReadAllLines(list) : new string[0]);

        // Diagnostics: VideoGuard.exe --once report.txt
        if (args.Length == 2 && args[0] == "--once") { File.WriteAllText(args[1], Report()); return 0; }

        bool first;
        using (new Mutex(true, "Local\\HalfLifeMonitoring.VideoGuard", out first))
        {
            if (!first) return 0;
            using (var timer = new System.Windows.Forms.Timer())
            {
                timer.Interval = 500;
                timer.Tick += delegate { Tick(); };
                timer.Start();
                Application.Run();
            }
            if (hidden) Bang("!ShowGroup " + Group);
        }
        return 0;
    }

    private static void Tick()
    {
        IntPtr skin = FindSkin();
        if (skin == IntPtr.Zero)
        {
            // Skin unloaded, or Rainmeter closed: nothing left to guard
            if (++misses >= 20) Application.Exit();
            return;
        }
        misses = 0;

        IntPtr mon = MonitorFromWindow(skin, 2);
        bool video = VideoOnMonitor(mon, TopWindows());
        // The second test re-hides a skin that was refreshed during the video
        if (video && (!hidden || IsWindowVisible(skin))) Bang("!HideFadeGroup " + Group);
        else if (!video && hidden) Bang("!ShowFadeGroup " + Group);
        hidden = video;
    }

    private static bool VideoOnMonitor(IntPtr mon, List<Win> windows)
    {
        var mi = new MonitorInfo();
        mi.Size = Marshal.SizeOf(typeof(MonitorInfo));
        return GetMonitorInfo(mon, ref mi) && Detector.VideoOn(windows, mi.Monitor, mi.Work, apps);
    }

    private static List<Win> TopWindows()
    {
        var result = new List<Win>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            // Click-through, tool and non-activating windows are overlays, not content
            if ((GetWindowLong(h, -20) & (0x20 | 0x80 | 0x08000000)) != 0) return true;
            string cls = ClassOf(h);
            if (cls == "Progman" || cls == "WorkerW") return true;

            Rect r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
            result.Add(new Win
            {
                Bounds = r,
                HasCaption = (GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000,
                Process = ProcessOf(h, cls)
            });
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string ProcessOf(IntPtr h, string cls)
    {
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (cls == "ApplicationFrameWindow")
        {
            // Store apps live in a child window owned by the real process
            IntPtr core = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (core != IntPtr.Zero) GetWindowThreadProcessId(core, out pid);
        }
        IntPtr p = OpenProcess(0x1000, false, pid);
        if (p == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024);
            int n = sb.Capacity;
            return QueryFullProcessImageName(p, 0, sb, ref n) ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        }
        finally { CloseHandle(p); }
    }

    private static IntPtr FindSkin()
    {
        IntPtr found = IntPtr.Zero;
        string part = "\\HalfLifeMonitoring\\HalfLifeMonitoring.ini";
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (ClassOf(h) != "RainmeterMeterWindow") return true;
            var t = new StringBuilder(1024);
            GetWindowText(h, t, t.Capacity);
            if (t.ToString().IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string ClassOf(IntPtr h)
    {
        var c = new StringBuilder(256);
        GetClassName(h, c, c.Capacity);
        return c.ToString();
    }

    private static void Bang(string bang)
    {
        IntPtr rm = FindWindow("DummyRainWClass", null);
        if (rm == IntPtr.Zero) return;
        IntPtr text = Marshal.StringToHGlobalUni(bang);
        try
        {
            var cds = new CopyData { Id = new IntPtr(1), Bytes = (bang.Length + 1) * 2, Text = text };
            IntPtr res;
            SendMessageTimeout(rm, 0x4A, IntPtr.Zero, ref cds, 2, 2000, out res);
        }
        finally { Marshal.FreeHGlobal(text); }
    }

    private static string Report()
    {
        var sb = new StringBuilder();
        List<Win> windows = TopWindows();
        foreach (Screen s in Screen.AllScreens)
        {
            var b = s.Bounds;
            IntPtr mon = MonitorFromPoint(new Pt { X = b.Left + 1, Y = b.Top + 1 }, 2);
            sb.AppendLine(s.DeviceName + " video=" + VideoOnMonitor(mon, windows));
        }
        foreach (Win w in windows)
            sb.AppendLine(string.Format("{0} [{1},{2},{3},{4}] caption={5}", w.Process,
                w.Bounds.Left, w.Bounds.Top, w.Bounds.Right, w.Bounds.Bottom, w.HasCaption));
        return sb.ToString();
    }

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct CopyData { public IntPtr Id; public int Bytes; public IntPtr Text; }
    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; }

    [DllImport("user32")] private static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32")] private static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32")] private static extern IntPtr MonitorFromWindow(IntPtr h, int f);
    [DllImport("user32")] private static extern IntPtr MonitorFromPoint(Pt p, int f);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo i);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, ref CopyData l, int f, int t, out IntPtr r);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rect r, int n);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("kernel32")] private static extern IntPtr OpenProcess(int a, bool i, uint pid);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
}
