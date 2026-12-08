using System.Diagnostics;
using System.Text;
using Panewise.Core;

namespace ZoneProbe;

/// <summary>
/// Opens test windows of ordinary apps and checks the behaviour with the real engine.
/// Only touches windows the test opens itself; mouse and key actions only happen after checking the test window is in front.
/// </summary>
static class Probe
{
    const uint WM_CLOSE = 0x0010, WM_SYSCOMMAND = 0x0112, WM_NCLBUTTONDBLCLK = 0x00A3;
    static readonly IntPtr SC_MAXIMIZE = new(0xF030);

    sealed record Case(string Name, string Exe, string Args);

    sealed class Result
    {
        public required string App;
        public string Window = "", Note = "";
        public int Latency = -1;
        public readonly List<(string Step, string Outcome)> Steps = new();
    }

    static WindowEngine engine = null!;
    static bool realMouse;
    static RECT z0, z1;

    public static int Run(List<string> args)
    {
        realMouse = args.Remove("--mouse") | args.Remove("--muis");
        string logDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "logs"));
        Log.Init(logDir, "probe");
        Log.ToConsole = true;

        engine = new WindowEngine();
        engine.Start(new EngineOptions());
        WaitFor(() => engine.Layout.Status != EngineLayout.Inactive.Status, 3000);
        var layout = engine.Layout;
        if (!layout.Active)
        {
            Console.WriteLine("Engine not active: " + layout.Status);
            return 1;
        }
        z0 = layout.Zones[0];
        z1 = layout.Zones[1];

        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string tmp = Path.Combine(Path.GetTempPath(), "zoneprobe");
        Directory.CreateDirectory(tmp);
        string csv = Path.Combine(tmp, "sample.csv");
        File.WriteAllText(csv, "a;b\r\n1;2\r\n");

        var cases = new List<Case>
        {
            new("Notepad", "notepad.exe", ""),
            new("Explorer", Path.Combine(win, "explorer.exe"), $"\"{Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}\""),
            new("Calculator", "calc.exe", ""),
            new("Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), "--new-window about:blank"),
            new("Edge", Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"), "--new-window about:blank"),
            new("Word", Path.Combine(pf, @"Microsoft Office\root\Office16\WINWORD.EXE"), "/q /w"),
            new("Excel", Path.Combine(pf, @"Microsoft Office\root\Office16\EXCEL.EXE"), $"\"{csv}\""),
            new("Paint", "mspaint.exe", ""),
            new("Terminal", "wt.exe", ""),
            new("Settings", "ms-settings:", ""),
            new("ControlPanel", "control.exe", ""),
            new("TaskManager", "taskmgr.exe", ""),
        };

        var results = new List<Result>();
        foreach (var c in cases)
        {
            if (args.Count > 0 && !args.Any(a => a.Equals(c.Name, StringComparison.OrdinalIgnoreCase))) continue;
            Log.Write($"=== {c.Name} ===");
            results.Add(RunCase(c));
        }
        engine.Stop();

        string report = Report(results);
        Console.WriteLine();
        Console.WriteLine(report);
        string path = Path.Combine(logDir, $"probe-results-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(path, report, new UTF8Encoding(false));
        Console.WriteLine("Results saved: " + path);
        return 0;
    }

    static Result RunCase(Case c)
    {
        var res = new Result { App = c.Name };
        if (Path.IsPathRooted(c.Exe) && !File.Exists(c.Exe)) { res.Note = "not installed"; return res; }

        Native.GetCursorPos(out var originalCursor);
        var before = TopWindows();
        if (realMouse) Native.SetCursorPos(z1.Center.X, z1.Center.Y); // the new window should end up in zone 2
        try { Process.Start(new ProcessStartInfo(c.Exe, c.Args) { UseShellExecute = true }); }
        catch (Exception ex) { res.Note = "start failed: " + ex.Message; return res; }

        IntPtr w = WaitForNewWindow(before, 25000);
        if (w == IntPtr.Zero) { res.Note = "no new window found"; return res; }
        Thread.Sleep(2500);
        res.Window = Native.Describe(w);

        if (realMouse)
        {
            var f = Native.Frame(w);
            bool inZone2 = engine.IsTracked(w) ? InZone(w, z1) : f.Left >= z1.Left - 8 && f.Right <= z1.Right + 8;
            res.Steps.Add(("New window opens in the mouse's zone (zone 2)", inZone2 ? "OK" : "FAILED: " + State(w)));
            Native.SetCursorPos(originalCursor.X, originalCursor.Y);
        }
        else
        {
            res.Steps.Add(("Opens maximized", engine.IsTracked(w) ? "yes, and placed in the zone" : Native.IsZoomed(w) ? "yes, but NOT placed in the zone" : "no, normal window"));
        }

        try { RunSteps(w, res); }
        catch (Exception ex) { res.Note += " Error: " + ex.Message; }

        res.Latency = engine.MaxLatency(w);
        Native.PostMessage(w, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        if (!WaitFor(() => !Native.IsWindow(w), 10000)) res.Note += " Window stayed open after closing.";
        engine.Forget(w);
        return res;
    }

    static void RunSteps(IntPtr w, Result res)
    {
        var start0 = Place(w, z0);
        Step(res, "Button: maximize in zone 1", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => InZone(w, z0));
        Step(res, "Button again: restore", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => AtRect(w, start0));
        Step(res, "Title bar double-click (message): maximize", w, () => PostCaptionDoubleClick(w), () => InZone(w, z0));
        Step(res, "Double-click again: restore", w, () => PostCaptionDoubleClick(w), () => AtRect(w, start0));

        var start1 = Place(w, z1);
        Step(res, "Button in zone 2: maximize", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => InZone(w, z1));
        Step(res, "Button in zone 2: restore", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => AtRect(w, start1));

        if (!BringToFront(w))
        {
            res.Steps.Add(("Keyboard", "skipped: the test window didn't get focus"));
        }
        else
        {
            Step(res, "Win+Up: maximize in zone 2", w, () => SafeWinArrow(w, 0x26), () => InZone(w, z1));
            Step(res, "Win+Up again: stays maximized", w, () => SafeWinArrow(w, 0x26), () => { Thread.Sleep(700); return InZone(w, z1); });
            Step(res, "Win+Left: maximized to zone 1", w, () => SafeWinArrow(w, 0x25), () => InZone(w, z0));
            Step(res, "Win+Down: restore (not minimize)", w, () => SafeWinArrow(w, 0x28), () => !engine.IsTracked(w) && !Native.IsIconic(w) && !Native.IsZoomed(w));
            var placed = Place(w, z1);
            var expected = Geometry.MoveBetween(Native.Frame(w), z1, z0);
            Step(res, "Win+Left: normal window to zone 1", w, () => SafeWinArrow(w, 0x25), () => Native.Frame(w).Near(expected, 3));
            Step(res, "Win+Shift+Right: back to zone 2", w, () => SafeWinArrow(w, 0x27, shift: true), () => Native.WindowRect(w).Near(placed, 3));
        }

        if (realMouse) RealMouseSteps(w, res);
    }

    // ---------------------------------------------------------------- real mouse

    static void RealMouseSteps(IntPtr w, Result res)
    {
        Native.GetCursorPos(out var original);
        try
        {
            if (!BringToFront(w)) { res.Steps.Add(("Real mouse", "skipped: the test window didn't get focus")); return; }
            var s = Place(w, z1);
            POINT p = default, end = default;

            Step(res, "Real mouse: title bar double-click, maximize in zone 2", w,
                () => CaptionPoint(w, out p) && RealDoubleClick(w, p), () => InZone(w, z1));

            Step(res, "Real mouse: drag away, old size with the mouse on the title bar", w, () =>
            {
                if (!InZone(w, z1))
                {
                    Post(w, WM_SYSCOMMAND, SC_MAXIMIZE);
                    if (!WaitFor(() => InZone(w, z1), 3000)) return false;
                    Thread.Sleep(300);
                }
                if (!CaptionPoint(w, out p)) return false;
                end = new POINT(p.X - 350, p.Y + 200);
                return RealDrag(w, p, end, 0);
            }, () =>
            {
                var f = Native.Frame(w);
                var wr = Native.WindowRect(w);
                bool size = Math.Abs(wr.Width - s.Width) <= 3 && Math.Abs(wr.Height - s.Height) <= 3;
                bool cursorOnTop = end.X > f.Left && end.X < f.Right && end.Y >= f.Top && end.Y < f.Top + 80;
                return size && cursorOnTop && !engine.IsTracked(w) && !Native.IsZoomed(w);
            });

            Step(res, "Real mouse: drag to the top edge, maximize in zone 1", w, () =>
            {
                if (!CaptionPoint(w, out p)) return false;
                return RealDrag(w, p, new POINT(z0.Center.X, engine.Layout.Monitor!.Bounds.Top), 600);
            }, () => InZone(w, z0));
        }
        finally
        {
            Native.SetCursorPos(original.X, original.Y);
        }
    }

    static bool PointIsOn(IntPtr w, POINT p)
    {
        IntPtr hit = Native.WindowFromPoint(p);
        return hit != IntPtr.Zero && (Native.GetAncestor(hit, Native.GA_ROOT) == w || Native.GetAncestor(hit, Native.GA_ROOTOWNER) == w);
    }

    static bool CaptionPoint(IntPtr w, out POINT p)
    {
        var f = Native.Frame(w);
        double[] fractions = [0.5, 0.42, 0.58, 0.35, 0.65, 0.28, 0.72];
        int[] offsets = [24, 18, 30, 14];
        foreach (int dy in offsets)
            foreach (double fx in fractions)
            {
                var c = new POINT(f.Left + (int)(f.Width * fx), f.Top + dy);
                IntPtr lp = new((c.Y << 16) | (c.X & 0xFFFF));
                if (Native.SendMessageTimeout(w, 0x0084, IntPtr.Zero, lp, 2, 300, out IntPtr hit) != IntPtr.Zero && hit.ToInt64() == 2 && PointIsOn(w, c))
                {
                    p = c;
                    return true;
                }
            }
        p = default;
        return false;
    }

    static bool RealDoubleClick(IntPtr w, POINT p)
    {
        Input.MoveMouse(p.X, p.Y);
        Thread.Sleep(80);
        if (!PointIsOn(w, p)) return false;
        Input.LeftButton(false); Thread.Sleep(60); Input.LeftButton(true);
        Thread.Sleep(90);
        Input.LeftButton(false); Thread.Sleep(60); Input.LeftButton(true);
        return true;
    }

    static bool RealDrag(IntPtr w, POINT from, POINT to, int holdMs)
    {
        Input.MoveMouse(from.X, from.Y);
        Thread.Sleep(80);
        if (!PointIsOn(w, from)) return false;
        Input.LeftButton(false);
        Thread.Sleep(120);
        const int steps = 25;
        for (int i = 1; i <= steps; i++)
        {
            Input.MoveMouse(from.X + (to.X - from.X) * i / steps, from.Y + (to.Y - from.Y) * i / steps);
            Thread.Sleep(20);
        }
        Thread.Sleep(250 + holdMs);
        Input.LeftButton(true);
        Thread.Sleep(300);
        return true;
    }

    // ---------------------------------------------------------------- helpers

    static bool Post(IntPtr w, uint msg, IntPtr wParam) => Native.PostMessage(w, msg, wParam, IntPtr.Zero);

    static void Step(Result res, string name, IntPtr w, Func<bool> act, Func<bool> check)
    {
        string outcome;
        if (!act()) outcome = "skipped: the action couldn't be done safely";
        else
        {
            var sw = Stopwatch.StartNew();
            outcome = WaitFor(check, 3000) ? $"OK ({sw.ElapsedMilliseconds} ms)" : "FAILED: " + State(w);
        }
        Log.Write($"   {name}: {outcome}");
        res.Steps.Add((name, outcome));
        Thread.Sleep(400);
    }

    static string State(IntPtr w)
    {
        IntPtr fg = Native.GetForegroundWindow();
        return $"frame {Native.Frame(w)}, window {Native.WindowRect(w)}, truly maximized={Native.IsZoomed(w)}, " +
               $"zone-maximized={engine.IsTracked(w)}, minimized={Native.IsIconic(w)}, " +
               $"foreground={(fg == IntPtr.Zero ? "none" : Native.Describe(fg))}{(Native.GetAncestor(fg, Native.GA_ROOTOWNER) == w ? " (test window)" : "")}";
    }

    static RECT Place(IntPtr w, RECT zone)
    {
        engine.Forget(w);
        if (Native.IsZoomed(w) || Native.IsIconic(w)) { Native.ShowWindow(w, Native.SW_SHOWNOACTIVATE); Thread.Sleep(600); }
        engine.Forget(w);
        int width = Math.Min(900, zone.Width - 240), height = Math.Min(650, zone.Height - 200);
        Native.SetWindowPos(w, IntPtr.Zero, zone.Left + 120, zone.Top + 100, width, height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        Thread.Sleep(600);
        return Native.WindowRect(w);
    }

    static bool InZone(IntPtr w, RECT zone) => Native.Frame(w).Near(zone, 3) && !Native.IsZoomed(w) && engine.IsTracked(w);

    static bool AtRect(IntPtr w, RECT r) => Native.WindowRect(w).Near(r, 3) && !Native.IsZoomed(w) && !engine.IsTracked(w);

    static bool PostCaptionDoubleClick(IntPtr w)
    {
        var f = Native.Frame(w);
        int x = f.Center.X, y = f.Top + 10;
        return Native.PostMessage(w, WM_NCLBUTTONDBLCLK, new IntPtr(2), new IntPtr((y << 16) | (x & 0xFFFF)));
    }

    static bool BringToFront(IntPtr w)
    {
        for (int i = 0; i < 3; i++)
        {
            Input.SendDummyKey();
            Native.SetForegroundWindow(w);
            Thread.Sleep(400);
            if (Native.GetAncestor(Native.GetForegroundWindow(), Native.GA_ROOTOWNER) == w) return true;
        }
        return false;
    }

    static bool SafeWinArrow(IntPtr w, ushort vk, bool shift = false)
    {
        if (Native.GetAncestor(Native.GetForegroundWindow(), Native.GA_ROOTOWNER) != w && !BringToFront(w)) return false;
        Input.SendWinArrow(vk, shift);
        return true;
    }

    static HashSet<IntPtr> TopWindows()
    {
        var set = new HashSet<IntPtr>();
        Native.EnumWindows((h, _) => { set.Add(h); return true; }, IntPtr.Zero);
        return set;
    }

    static IntPtr WaitForNewWindow(HashSet<IntPtr> before, int timeoutMs)
    {
        IntPtr found = IntPtr.Zero;
        WaitFor(() =>
        {
            Native.EnumWindows((h, _) =>
            {
                if (before.Contains(h) || !IsCandidate(h)) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found != IntPtr.Zero;
        }, timeoutMs);
        return found;
    }

    static bool IsCandidate(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.GetWindowTextLength(h) == 0) return false;
        if ((Native.Style(h) & Native.WS_MAXIMIZEBOX) == 0 || (Native.ExStyle(h) & Native.WS_EX_TOOLWINDOW) != 0) return false;
        if (Native.IsCloaked(h)) return false;
        var r = Native.WindowRect(h);
        return r.Width >= 300 && r.Height >= 200;
    }

    static bool WaitFor(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            if (condition()) return true;
            if (sw.ElapsedMilliseconds > timeoutMs) return false;
            Thread.Sleep(50);
        }
    }

    static string Report(List<Result> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# ZoneProbe: automated test results");
        sb.AppendLine();
        sb.AppendLine($"Date: {DateTime.Now:yyyy-MM-dd HH:mm}. Zones: {z0} and {z1}. Real mouse: {(realMouse ? "yes" : "no")}.");
        int ok = results.Sum(r => r.Steps.Count(s => s.Outcome.StartsWith("OK")));
        int total = results.Sum(r => r.Steps.Count(s => s.Outcome.StartsWith("OK") || s.Outcome.StartsWith("FAILED")));
        sb.AppendLine($"Passed: {ok} of {total} checked steps.");
        foreach (var r in results)
        {
            sb.AppendLine();
            sb.AppendLine($"## {r.App}{(r.Window.Length > 0 ? $" ({r.Window})" : "")}");
            if (r.Note.Length > 0) sb.AppendLine("Note: " + r.Note.Trim());
            foreach (var (step, outcome) in r.Steps) sb.AppendLine($"- {step}: {outcome}");
            if (r.Latency >= 0) sb.AppendLine($"- Longest time visibly maximized across the whole screen: ~{r.Latency} ms");
        }
        return sb.ToString();
    }
}
