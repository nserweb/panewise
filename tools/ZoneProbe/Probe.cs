using System.Diagnostics;
using System.Text;
using Panewise.Core;

namespace ZoneProbe;

/// <summary>
/// Opent testvensters van gewone apps en controleert het gedrag met de echte engine.
/// Raakt alleen vensters die de test zelf opent; muis- en toetsacties gebeuren pas na controle dat het testvenster vooraan staat.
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
        realMouse = args.Remove("--muis");
        string logDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "logs"));
        Log.Init(logDir, "probe");
        Log.ToConsole = true;

        engine = new WindowEngine();
        engine.Start(new EngineOptions());
        WaitFor(() => engine.Layout.Status != EngineLayout.Inactive.Status, 3000);
        var layout = engine.Layout;
        if (!layout.Active)
        {
            Console.WriteLine("Engine niet actief: " + layout.Status);
            return 1;
        }
        z0 = layout.Zones[0];
        z1 = layout.Zones[1];

        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string tmp = Path.Combine(Path.GetTempPath(), "zoneprobe");
        Directory.CreateDirectory(tmp);
        string csv = Path.Combine(tmp, "proef.csv");
        File.WriteAllText(csv, "a;b\r\n1;2\r\n");

        var cases = new List<Case>
        {
            new("Kladblok", "notepad.exe", ""),
            new("Verkenner", Path.Combine(win, "explorer.exe"), $"\"{Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}\""),
            new("Rekenmachine", "calc.exe", ""),
            new("Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), "--new-window about:blank"),
            new("Edge", Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"), "--new-window about:blank"),
            new("Word", Path.Combine(pf, @"Microsoft Office\root\Office16\WINWORD.EXE"), "/q /w"),
            new("Excel", Path.Combine(pf, @"Microsoft Office\root\Office16\EXCEL.EXE"), $"\"{csv}\""),
            new("Paint", "mspaint.exe", ""),
            new("Terminal", "wt.exe", ""),
            new("Instellingen", "ms-settings:", ""),
            new("Configuratiescherm", "control.exe", ""),
            new("Taakbeheer", "taskmgr.exe", ""),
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
        string path = Path.Combine(logDir, $"probe-resultaten-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(path, report, new UTF8Encoding(false));
        Console.WriteLine("Resultaten opgeslagen: " + path);
        return 0;
    }

    static Result RunCase(Case c)
    {
        var res = new Result { App = c.Name };
        if (Path.IsPathRooted(c.Exe) && !File.Exists(c.Exe)) { res.Note = "niet geïnstalleerd"; return res; }

        Native.GetCursorPos(out var originalCursor);
        var before = TopWindows();
        if (realMouse) Native.SetCursorPos(z1.Center.X, z1.Center.Y); // nieuw venster hoort in zone 2 te komen
        try { Process.Start(new ProcessStartInfo(c.Exe, c.Args) { UseShellExecute = true }); }
        catch (Exception ex) { res.Note = "starten mislukt: " + ex.Message; return res; }

        IntPtr w = WaitForNewWindow(before, 25000);
        if (w == IntPtr.Zero) { res.Note = "geen nieuw venster gevonden"; return res; }
        Thread.Sleep(2500);
        res.Window = Native.Describe(w);

        if (realMouse)
        {
            var f = Native.Frame(w);
            bool inZone2 = engine.IsTracked(w) ? InZone(w, z1) : f.Left >= z1.Left - 8 && f.Right <= z1.Right + 8;
            res.Steps.Add(("Nieuw venster opent in zone van de muis (zone 2)", inZone2 ? "OK" : "MISLUKT: " + State(w)));
            Native.SetCursorPos(originalCursor.X, originalCursor.Y);
        }
        else
        {
            res.Steps.Add(("Opent gemaximaliseerd", engine.IsTracked(w) ? "ja, en in zone gezet" : Native.IsZoomed(w) ? "ja, maar NIET in zone gezet" : "nee, normaal venster"));
        }

        try { RunSteps(w, res); }
        catch (Exception ex) { res.Note += " Fout: " + ex.Message; }

        res.Latency = engine.MaxLatency(w);
        Native.PostMessage(w, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        if (!WaitFor(() => !Native.IsWindow(w), 10000)) res.Note += " Venster bleef open na sluiten.";
        engine.Forget(w);
        return res;
    }

    static void RunSteps(IntPtr w, Result res)
    {
        var start0 = Place(w, z0);
        Step(res, "Knop: maximaliseren in zone 1", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => InZone(w, z0));
        Step(res, "Knop nogmaals: terugzetten", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => AtRect(w, start0));
        Step(res, "Dubbelklik titelbalk (bericht): maximaliseren", w, () => PostCaptionDoubleClick(w), () => InZone(w, z0));
        Step(res, "Dubbelklik nogmaals: terugzetten", w, () => PostCaptionDoubleClick(w), () => AtRect(w, start0));

        var start1 = Place(w, z1);
        Step(res, "Knop in zone 2: maximaliseren", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => InZone(w, z1));
        Step(res, "Knop in zone 2: terugzetten", w, () => Post(w, WM_SYSCOMMAND, SC_MAXIMIZE), () => AtRect(w, start1));

        if (!BringToFront(w))
        {
            res.Steps.Add(("Toetsenbord", "overgeslagen: testvenster kreeg geen focus"));
        }
        else
        {
            Step(res, "Win+Omhoog: maximaliseren in zone 2", w, () => SafeWinArrow(w, 0x26), () => InZone(w, z1));
            Step(res, "Win+Omhoog nogmaals: blijft gemaximaliseerd", w, () => SafeWinArrow(w, 0x26), () => { Thread.Sleep(700); return InZone(w, z1); });
            Step(res, "Win+Links: gemaximaliseerd naar zone 1", w, () => SafeWinArrow(w, 0x25), () => InZone(w, z0));
            Step(res, "Win+Omlaag: terugzetten (niet minimaliseren)", w, () => SafeWinArrow(w, 0x28), () => !engine.IsTracked(w) && !Native.IsIconic(w) && !Native.IsZoomed(w));
            var placed = Place(w, z1);
            var expected = Geometry.MoveBetween(Native.Frame(w), z1, z0);
            Step(res, "Win+Links: normaal venster naar zone 1", w, () => SafeWinArrow(w, 0x25), () => Native.Frame(w).Near(expected, 3));
            Step(res, "Win+Shift+Rechts: terug naar zone 2", w, () => SafeWinArrow(w, 0x27, shift: true), () => Native.WindowRect(w).Near(placed, 3));
        }

        if (realMouse) RealMouseSteps(w, res);
    }

    // ---------------------------------------------------------------- echte muis

    static void RealMouseSteps(IntPtr w, Result res)
    {
        Native.GetCursorPos(out var original);
        try
        {
            if (!BringToFront(w)) { res.Steps.Add(("Echte muis", "overgeslagen: testvenster kreeg geen focus")); return; }
            var s = Place(w, z1);
            POINT p = default, end = default;

            Step(res, "Echte muis: dubbelklik titelbalk, maximaliseren in zone 2", w,
                () => CaptionPoint(w, out p) && RealDoubleClick(w, p), () => InZone(w, z1));

            Step(res, "Echte muis: wegslepen, oude grootte met muis op titelbalk", w, () =>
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

            Step(res, "Echte muis: naar bovenrand slepen, maximaliseren in zone 1", w, () =>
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

    // ---------------------------------------------------------------- hulpfuncties

    static bool Post(IntPtr w, uint msg, IntPtr wParam) => Native.PostMessage(w, msg, wParam, IntPtr.Zero);

    static void Step(Result res, string name, IntPtr w, Func<bool> act, Func<bool> check)
    {
        string outcome;
        if (!act()) outcome = "overgeslagen: actie kon niet veilig worden uitgevoerd";
        else
        {
            var sw = Stopwatch.StartNew();
            outcome = WaitFor(check, 3000) ? $"OK ({sw.ElapsedMilliseconds} ms)" : "MISLUKT: " + State(w);
        }
        Log.Write($"   {name}: {outcome}");
        res.Steps.Add((name, outcome));
        Thread.Sleep(400);
    }

    static string State(IntPtr w)
    {
        IntPtr fg = Native.GetForegroundWindow();
        return $"kader {Native.Frame(w)}, venster {Native.WindowRect(w)}, echt gemaximaliseerd={Native.IsZoomed(w)}, " +
               $"zone-gemaximaliseerd={engine.IsTracked(w)}, geminimaliseerd={Native.IsIconic(w)}, " +
               $"voorgrond={(fg == IntPtr.Zero ? "geen" : Native.Describe(fg))}{(Native.GetAncestor(fg, Native.GA_ROOTOWNER) == w ? " (testvenster)" : "")}";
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
        sb.AppendLine("# ZoneProbe: automatische testresultaten");
        sb.AppendLine();
        sb.AppendLine($"Datum: {DateTime.Now:yyyy-MM-dd HH:mm}. Zones: {z0} en {z1}. Echte muis: {(realMouse ? "ja" : "nee")}.");
        int ok = results.Sum(r => r.Steps.Count(s => s.Outcome.StartsWith("OK")));
        int total = results.Sum(r => r.Steps.Count(s => s.Outcome.StartsWith("OK") || s.Outcome.StartsWith("MISLUKT")));
        sb.AppendLine($"Geslaagd: {ok} van {total} gecontroleerde stappen.");
        foreach (var r in results)
        {
            sb.AppendLine();
            sb.AppendLine($"## {r.App}{(r.Window.Length > 0 ? $" ({r.Window})" : "")}");
            if (r.Note.Length > 0) sb.AppendLine("Opmerking: " + r.Note.Trim());
            foreach (var (step, outcome) in r.Steps) sb.AppendLine($"- {step}: {outcome}");
            if (r.Latency >= 0) sb.AppendLine($"- Langste tijd volledig gemaximaliseerd zichtbaar: ~{r.Latency} ms");
        }
        return sb.ToString();
    }
}
