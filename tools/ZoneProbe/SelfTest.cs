using Panewise.Core;

namespace ZoneProbe;

static class SelfTest
{
    static int passed, failed;

    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) passed++; else failed++;
        Console.WriteLine($"{(ok ? "OK     " : "FAILED ")} {name}{(ok || detail == "" ? "" : "  → " + detail)}");
    }

    static void Eq<T>(string name, T actual, T expected) =>
        Check(name, EqualityComparer<T>.Default.Equals(actual, expected), $"expected {expected}, got {actual}");

    public static int Run()
    {
        Text.SetLanguage("en");
        var work = new RECT(0, 0, 2560, 1392);

        // Zones
        var z = Geometry.ComputeZones(work, [1, 1]);
        Eq("50/50: two zones", z.Count, 2);
        Eq("50/50: zone 1", z[0], new RECT(0, 0, 1280, 1392));
        Eq("50/50: zone 2", z[1], new RECT(1280, 0, 2560, 1392));
        var z21 = Geometry.ComputeZones(work, [2, 1]);
        Eq("2/3 + 1/3: widths", (z21[0].Width, z21[1].Width), (1707, 853));
        var z3 = Geometry.ComputeZones(work, [1, 1, 1]);
        Check("3 columns: touch and fill the screen",
            z3[0].Left == 0 && z3[0].Right == z3[1].Left && z3[1].Right == z3[2].Left && z3[2].Right == 2560,
            string.Join(", ", z3));
        var offset = Geometry.ComputeZones(new RECT(-1920, 0, 0, 1020), [1, 1]);
        Eq("Zones on a screen left of the main screen", offset[1], new RECT(-960, 0, 0, 1020));

        Eq("Zone at x=1279", Geometry.ZoneIndexAt(z, new POINT(1279, 10)), 0);
        Eq("Zone at x=1280", Geometry.ZoneIndexAt(z, new POINT(1280, 10)), 1);
        Eq("Zone left of the screen", Geometry.ZoneIndexAt(z, new POINT(-5, 10)), 0);
        Eq("Zone right of the screen", Geometry.ZoneIndexAt(z, new POINT(3000, 10)), 1);

        // Dragging away
        Eq("Drag away: mouse in the middle stays in the middle",
            Geometry.DragRestoreRect(z[1], new POINT(1920, 20), 900, 650), new RECT(1470, 0, 2370, 650));
        var edge = Geometry.DragRestoreRect(z[1], new POINT(2550, 20), 900, 650);
        Check("Drag away: mouse at the edge stays above the window", edge.Left == 1690 && edge.Right == 2590, edge.ToString());

        // Moving
        Eq("Moving to zone 2 keeps the relative position",
            Geometry.MoveBetween(new RECT(120, 100, 1020, 750), z[0], z[1]), new RECT(1400, 100, 2300, 750));
        var big = Geometry.MoveBetween(new RECT(0, 0, 1700, 1392), z21[0], z21[1]);
        Check("Moving: a window that is too wide is made to fit", big.Width == 853 && big.Left == 1707, big.ToString());
        Eq("Centring in a zone", Geometry.CenterInArea(new RECT(1000, 200, 1800, 800), z[0]), new RECT(240, 200, 1040, 800));

        // Divider
        var lines = Geometry.DividerRects(Geometry.Compute(work, LayoutTemplates.Columns(1, 1)).Splits, 2);
        Check("Divider: one 2 px line on the border", lines.Count == 1 && lines[0].Equals(new RECT(1279, 0, 1281, 1392)), string.Join(", ", lines));
        Eq("Three columns: two lines", Geometry.DividerRects(Geometry.Compute(work, LayoutTemplates.Columns(1, 1, 1)).Splits, 2).Count, 2);
        Check("Colour #5A5A5A is read", Geometry.TryParseColor("#5A5A5A", out byte r, out byte g, out byte b) && r == 0x5A && g == 0x5A && b == 0x5A);
        Check("An invalid colour is rejected", !Geometry.TryParseColor("grey", out _, out _, out _));

        LayoutTests(work);
        EditingTests();
        GapAndTaskbarTests(work);
        TextTests();

        // Settings
        var defaults = new AppSettings();
        Check("Default settings are valid", defaults.Validate().Count == 0, string.Join(" ", defaults.Validate()));
        Eq("Defaults: three layouts", defaults.Layouts.Count, 3);
        Eq("Defaults: Windows 11 taskbar style", defaults.Taskbars.Style, TaskbarSettings.StyleWindows11);
        string saved = SettingsStore.Serialize(defaults);
        var round = SettingsStore.Parse(saved);
        Check("Settings: save and read back",
            round.Layouts.Count == 3 && Math.Abs(round.Layouts[1].Zones[0].Width - 2 / 3.0) < 0.001 && round.Divider.Color == defaults.Divider.Color
            && round.Version == AppSettings.CurrentVersion && round.Language == AppSettings.LanguageAuto && round.Taskbars.Style == TaskbarSettings.StyleWindows11);
        Check("Saved settings use English names only",
            saved.Contains("\"layouts\"") && saved.Contains("\"windowsTaskbar\": \"normal\"") && saved.Contains("\"language\": \"auto\"")
            && !System.Text.RegularExpressions.Regex.IsMatch(saved, "\"(versie|indelingen|vakken|breedte|hoogte|taal|taakbalken|scheidingslijn|normaal|automatisch|midden)\""));
        Check("Settings with comments and a trailing comma",
            SettingsStore.TryParse("{ // my settings\n \"version\": 4, \"gap\": 8, }", out var c1, out _) && c1.Gap == 8);
        Check("A file without a version is read as the current format",
            SettingsStore.TryParse("{ \"gap\": 6, \"language\": \"en\" }", out var noVersion, out string? env) && noVersion.Gap == 6 && noVersion.Language == "en", env ?? "");
        Check("A typo in a name gives a clear message",
            !SettingsStore.TryParse("{ \"version\": 4, \"gapp\": 8 }", out _, out string? e1) && e1!.Contains("unknown setting \"gapp\""), e1 ?? "");
        Check("A zone without width is rejected",
            !SettingsStore.TryParse("{ \"layouts\": [{ \"name\": \"x\", \"zones\": [{ \"x\": 0, \"y\": 0, \"width\": 0, \"height\": 1 }] }] }", out _, out string? e0), e0 ?? "");
        Check("A zone outside the screen is rejected",
            !SettingsStore.TryParse("{ \"layouts\": [{ \"name\": \"x\", \"zones\": [{ \"x\": 0.8, \"y\": 0, \"width\": 0.5, \"height\": 1 }] }] }", out _, out _));
        Check("An unknown taskbar position is rejected",
            !SettingsStore.TryParse("{ \"layouts\": [{ \"name\": \"x\", \"zones\": [{ \"x\": 0, \"y\": 0, \"width\": 1, \"height\": 1, \"taskbar\": \"left\" }] }] }", out _, out _));
        Check("A layout without zones is rejected",
            !SettingsStore.TryParse("{ \"layouts\": [{ \"name\": \"x\", \"zones\": [] }] }", out _, out _));
        Check("Two layouts with the same name are rejected",
            !SettingsStore.TryParse("{ \"layouts\": [{ \"name\": \"A\" }, { \"name\": \"a\" }] }", out _, out _));
        Check("An unknown language is rejected", !SettingsStore.TryParse("{ \"language\": \"fr\" }", out _, out _));
        Check("Language English is read", SettingsStore.TryParse("{ \"language\": \"en\" }", out var en, out _) && en.Language == "en");
        Check("A 30 px divider is rejected", !SettingsStore.TryParse("{ \"divider\": { \"thickness\": 30 } }", out _, out _));
        Check("A 100 px taskbar is rejected", !SettingsStore.TryParse("{ \"taskbars\": { \"height\": 100 } }", out _, out _));
        Check("Broken JSON is rejected with a line number",
            !SettingsStore.TryParse("{\n\"gap\": [1, 1\n}", out _, out string? e2) && e2!.Contains("line"), e2 ?? "");
        var compact = TaskbarSettings.Preset(TaskbarSettings.StyleCompact);
        Check("Compact style: titles, left, without Windows 11 parts",
            !compact.IsWindows11 && compact.ShowTitles && compact.Alignment == TaskbarSettings.AlignLeft && !compact.Search && !compact.PinnedApps);
        Check("Windows 11 style: everything like Windows",
            TaskbarSettings.Preset(TaskbarSettings.StyleWindows11) is { IsWindows11: true, StartButton: true, Search: true, Clock: true, Alignment: TaskbarSettings.AlignCenter, Height: 48 });

        // Version 3: Dutch names, converted to English
        const string v3json = """
            { "versie": 3, "taal": "automatisch", "actieveIndeling": "Werk", "tussenruimte": 4, "randruimte": 2,
              "scheidingslijn": { "aan": false, "dikte": 3, "kleur": "#112233", "dekking": 50, "verbergBijVolledigScherm": false },
              "taakbalken": { "stijl": "compact", "hoogte": 36, "uitlijning": "links", "titels": true, "zoekvak": false, "voorbeeldBijAanwijzen": false },
              "toetsenbord": { "pijlen": true, "verticaal": false, "indelingWisselen": true },
              "scherm": { "apparaat": "\\\\.\\DISPLAY4", "breedte": 2560, "hoogte": 1440 },
              "nieuweVenstersInZoneVanMuis": false, "wegslepenKrimptTerug": false, "animatieOnderdrukken": false,
              "uitzonderingen": [ "game" ], "eersteStartAfgerond": true, "alsAdministrator": true,
              "indelingen": [ { "naam": "Werk", "windowsTaakbalk": "automatischVerbergen", "vakken": [
                { "x": 0, "y": 0, "breedte": 0.5, "hoogte": 1, "taakbalk": "onder" },
                { "x": 0.5, "y": 0, "breedte": 0.5, "hoogte": 1, "taakbalk": "boven" } ] } ] }
            """;
        Check("Version 3 (Dutch names) is read", SettingsStore.TryParse(v3json, out var v3, out string? ev3), ev3 ?? "");
        if (v3 is not null)
        {
            var l3 = v3.GetActiveLayout();
            Check("Version 3: every value is kept",
                v3.Version == AppSettings.CurrentVersion && v3.Language == AppSettings.LanguageAuto && v3.ActiveLayout == "Werk" && v3.Gap == 4 && v3.Margin == 2
                && !v3.Divider.Enabled && v3.Divider.Thickness == 3 && v3.Divider.Color == "#112233" && v3.Divider.Opacity == 50 && !v3.Divider.HideForFullscreen
                && v3.Taskbars.Style == TaskbarSettings.StyleCompact && v3.Taskbars.Height == 36 && v3.Taskbars.Alignment == TaskbarSettings.AlignLeft
                && v3.Taskbars.ShowTitles && !v3.Taskbars.SearchBox && !v3.Taskbars.Previews
                && v3.Keyboard.Arrows && !v3.Keyboard.Vertical && v3.Keyboard.SwitchLayouts
                && v3.Monitor is { Device: @"\\.\DISPLAY4", Width: 2560, Height: 1440 }
                && !v3.NewWindowsToCursorZone && !v3.DragRestore && !v3.SuppressAnimation && v3.Exclusions.SequenceEqual(["game"])
                && v3.FirstRunCompleted && v3.RunAsAdministrator);
            Check("Version 3: layout values become English",
                l3.WindowsTaskbar == ZoneLayout.TaskbarAutoHide && l3.Zones.Count == 2 && Near(l3.Zones[1].X, 0.5)
                && l3.Zones[0].Taskbar == FreeZone.TaskbarBottom && l3.Zones[1].Taskbar == FreeZone.TaskbarTop,
                string.Join(" | ", l3.Zones.Select(z => $"{z.X},{z.Width},{z.Taskbar}")) + " " + l3.WindowsTaskbar);
        }

        // Version 1 settings
        var v1 = SettingsStore.Parse("{ \"kolommen\": [4, 2], \"toetsenbord\": false, \"eersteStartAfgerond\": true }");
        Check("Version 1 with [4, 2] becomes 2/3 + 1/3", v1.Version == AppSettings.CurrentVersion && v1.ActiveLayout == "2/3 + 1/3" && v1.Layouts.Count == 3, $"{v1.ActiveLayout}, {v1.Layouts.Count}");
        Check("Version 1: keyboard off stays off", !v1.Keyboard.Arrows && !v1.Keyboard.Vertical && !v1.Keyboard.SwitchLayouts);
        Check("Version 1: first run stays completed", v1.FirstRunCompleted);
        var v1own = SettingsStore.Parse("{ \"kolommen\": [1, 1, 1] }");
        Check("Version 1 with its own columns becomes \"My layout\"",
            v1own.ActiveLayout == "My layout" && v1own.GetActiveLayout().ZoneCount == 3 && v1own.Layouts.Count == 4);
        Check("Version 1 with a column of 0 still gives a valid layout",
            SettingsStore.TryParse("{ \"kolommen\": [0, 1] }", out var v1zero, out string? ez) && v1zero.GetActiveLayout().ZoneCount == 1, ez ?? "");

        // Version 2: a tree of splits
        const string v2json = """
            { "versie": 2, "actieveIndeling": "Werk", "taakbalken": { "hoogte": 40 },
              "indelingen": [ { "naam": "Werk", "windowsTaakbalk": "verbergen",
                "vakken": { "splitsing": "kolommen", "delen": [ { "deel": 2 },
                  { "deel": 1, "splitsing": "rijen", "delen": [ { "taakbalk": "onder" }, {} ] } ] } } ] }
            """;
        Check("Version 2 is read", SettingsStore.TryParse(v2json, out var v2, out string? ev2), ev2 ?? "");
        if (v2 is not null)
        {
            var zones = v2.GetActiveLayout().Zones;
            Check("Version 2: the tree becomes three free zones",
                zones.Count == 3 && Near(zones[0].Width, 2 / 3.0) && Near(zones[1].X, 2 / 3.0) && Near(zones[1].Height, 0.5)
                && Near(zones[2].Y, 0.5) && zones[1].Taskbar == FreeZone.TaskbarBottom && zones[2].Taskbar is null,
                string.Join(" | ", zones.Select(z => $"{z.X},{z.Y},{z.Width},{z.Height},{z.Taskbar}")));
            Check("Version 2: Windows taskbar and version", v2.GetActiveLayout().WindowsTaskbar == ZoneLayout.TaskbarHidden && v2.Version == AppSettings.CurrentVersion);
            Check("Version 2: existing taskbars get the Windows 11 style (48 px, no titles)",
                v2.Taskbars.IsWindows11 && v2.Taskbars.Height == 48 && !v2.Taskbars.ShowTitles, $"{v2.Taskbars.Style} {v2.Taskbars.Height}");
            Check("Version 2: own taskbar choices stay",
                SettingsStore.TryParse("{ \"versie\": 2, \"taakbalken\": { \"hoogte\": 36, \"titels\": true, \"klok\": false } }", out var v2bar, out _)
                && !v2bar.Taskbars.Clock && v2bar.Taskbars.Height == 48);
            Check("Version 2: same pixels as before",
                Geometry.Compute(work, v2.GetActiveLayout()).Zones.Select(z => z.Full).SequenceEqual(
                    [new RECT(0, 0, 1707, 1392), new RECT(1707, 0, 2560, 696), new RECT(1707, 696, 2560, 1392)]),
                string.Join(", ", Geometry.Compute(work, v2.GetActiveLayout()).Zones.Select(z => z.Full)));
        }

        // Screen choice
        var big32 = new MonitorDescriptor(new IntPtr(1), @"\\.\DISPLAY4", new RECT(0, 0, 2560, 1440), new RECT(0, 0, 2560, 1392), true);
        var laptop = new MonitorDescriptor(new IntPtr(2), @"\\.\DISPLAY1", new RECT(-1920, 0, 0, 1080), new RECT(-1920, 0, 0, 1020), false);
        var all = new List<MonitorDescriptor> { laptop, big32 };
        var choice = new MonitorChoice { Device = @"\\.\DISPLAY4", Width = 2560, Height = 1440 };
        Eq("Screen choice by name and resolution", Monitors.Select(all, choice)?.Handle, big32.Handle);
        var renamed = new List<MonitorDescriptor> { laptop, big32 with { DeviceName = @"\\.\DISPLAY7" } };
        Eq("Screen choice after a new device name (same resolution)", Monitors.Select(renamed, choice)?.Handle, big32.Handle);
        Eq("Big screen disconnected: split nothing", Monitors.Select([laptop], choice), null);
        Eq("Without a choice: the largest screen", Monitors.Select(all, null)?.Handle, big32.Handle);
        Eq("Neighbour left of the 32 inch", Monitors.Neighbour(all, big32, -1)?.Handle, laptop.Handle);
        Eq("No neighbour on the right", Monitors.Neighbour(all, big32, +1), null);

        StoreTest();

        Console.WriteLine();
        Console.WriteLine($"{passed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.001;

    static ZoneLayout Template(string key) =>
        LayoutTemplates.All.First(t => t.Key == key).Create(Text.Get(key));

    static void LayoutTests(RECT work)
    {
        // Free zones to pixels
        var grid = Geometry.Compute(work, Template("Template.Grid"));
        Check("Grid 2 × 2: zones touch and fill the screen",
            grid.Zones.Select(z => z.Full).SequenceEqual([new RECT(0, 0, 1280, 696), new RECT(1280, 0, 2560, 696),
                new RECT(0, 696, 1280, 1392), new RECT(1280, 696, 2560, 1392)]),
            string.Join(", ", grid.Zones.Select(z => z.Full)));
        Check("Grid 2 × 2: borders are merged into two continuous lines",
            grid.Splits.Count == 2 && grid.Splits.Any(s => s.Vertical && s.Position == 1280 && s.Start == 0 && s.End == 1392)
            && grid.Splits.Any(s => !s.Vertical && s.Position == 696 && s.Start == 0 && s.End == 2560),
            string.Join(", ", grid.Splits));
        var big = Geometry.Compute(work, Template("Template.BigTwo"));
        Check("Big + two stacked: a long line and a short line on the right",
            big.Splits.Count == 2 && big.Splits.Any(s => s.Vertical && s.Start == 0 && s.End == 1392)
            && big.Splits.Any(s => !s.Vertical && s.Start == big.Zones[1].Full.Left && s.End == 2560),
            string.Join(", ", big.Splits));
        var loose = Geometry.Compute(work, [FreeZone.Of(0.1, 0.1, 0.3, 0.3), FreeZone.Of(0.6, 0.5, 0.4, 0.5)]);
        Check("Separate zones with empty space: own place, no divider",
            loose.Zones[0].Full == new RECT(256, 139, 1024, 557) && loose.Zones[1].Full == new RECT(1536, 696, 2560, 1392) && loose.Splits.Count == 0,
            string.Join(", ", loose.Zones.Select(z => z.Full)));

        // Neighbouring zones
        var rects = grid.WindowRects;
        Eq("Grid: right of top-left is top-right", Geometry.Neighbour(rects, 0, 1, 0, new POINT(600, 300)), 1);
        Eq("Grid: below top-left is bottom-left", Geometry.Neighbour(rects, 0, 0, 1, new POINT(600, 300)), 2);
        Eq("Grid: left of top-left is nothing", Geometry.Neighbour(rects, 0, -1, 0, new POINT(600, 300)), -1);
        var stacked = big.WindowRects;
        Eq("Big + stacked: right goes to the zone at the same height (bottom)", Geometry.Neighbour(stacked, 0, 1, 0, new POINT(800, 1200)), 2);
        Eq("Big + stacked: right goes to the zone at the same height (top)", Geometry.Neighbour(stacked, 0, 1, 0, new POINT(800, 200)), 1);
        Eq("Big + stacked: left from the bottom goes to the big zone", Geometry.Neighbour(stacked, 2, -1, 0, new POINT(2000, 1200)), 0);

        // Templates
        foreach (var (key, create) in LayoutTemplates.All)
        {
            var layout = create(Text.Get(key));
            Check($"Template \"{Text.Get(key)}\" is valid and covers the screen",
                LayoutEditing.Validate(layout).Count == 0 && LayoutEditing.Overlaps(layout.Zones).Count == 0 && LayoutEditing.EmptyShare(layout.Zones) == 0);
        }
        Eq("Unique name", LayoutEditing.UniqueName(LayoutTemplates.Defaults(), "50/50"), "50/50 (2)");
        Eq("Unique name, case doesn't matter", LayoutEditing.UniqueName([ZoneLayout.Create("Work", [FreeZone.Of(0, 0, 1, 1)])], "work"), "work (2)");
    }

    static void EditingTests()
    {
        const double aspect = 2560 / 1440.0;

        // New layout: one zone, plus button
        var layout = ZoneLayout.Create("New", [FreeZone.Of(0, 0, 1, 1)]);
        var added = LayoutEditing.Add(layout, layout.Zones[0], aspect);
        Check("Plus on a full screen: the zone is split side by side (wide screen)",
            layout.Zones.Count == 2 && Near(layout.Zones[0].Width, 0.5) && Near(added.X, 0.5) && Near(added.Width, 0.5) && Near(added.Height, 1));
        LayoutEditing.Add(layout, layout.Zones[1], aspect);
        Check("Plus on a narrow zone: split stacked",
            layout.Zones.Count == 3 && Near(layout.Zones[1].Height, 0.5) && Near(layout.Zones[2].Y, 0.5) && Near(layout.Zones[2].X, 0.5),
            string.Join(" | ", layout.Zones.Select(z => $"{z.X},{z.Y},{z.Width},{z.Height}")));
        Check("After splitting: no overlap and the screen is filled", LayoutEditing.Overlaps(layout.Zones).Count == 0 && LayoutEditing.EmptyShare(layout.Zones) == 0);

        var gap = ZoneLayout.Create("Empty", [FreeZone.Of(0, 0, 0.5, 1)]);
        var filled = LayoutEditing.Add(gap, null, aspect);
        Check("Plus with empty space: the new zone fills the empty part",
            gap.Zones.Count == 2 && Near(filled.X, 0.5) && Near(filled.Y, 0) && Near(filled.Width, 0.5) && Near(filled.Height, 1) && Near(gap.Zones[0].Width, 0.5));
        var corner = ZoneLayout.Create("Corner", [FreeZone.Of(0, 0, 1, 0.5), FreeZone.Of(0, 0.5, 0.5, 0.5)]);
        var hole = LayoutEditing.LargestEmpty(corner.Zones, 12);
        Check("The largest empty part is the bottom-right corner", hole is { } h && Near(h.X, 0.5) && Near(h.Y, 0.5) && Near(h.Width, 0.5) && Near(h.Height, 0.5));
        Check("Full screen: no empty part", LayoutEditing.LargestEmpty([FreeZone.Of(0, 0, 1, 1)], 12) is null);

        // Splitting with a taskbar: the new zone gets the same taskbar
        var withBar = ZoneLayout.Create("Bar", [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarBottom)]);
        var half = LayoutEditing.Split(withBar, withBar.Zones[0], sideBySide: false);
        Check("Splitting stacked: new zone below with the same taskbar",
            Near(half.Y, 0.5) && half.Taskbar == FreeZone.TaskbarBottom && withBar.Zones.IndexOf(half) == 1);

        // Removing: a neighbour takes over the space
        var three = ZoneLayout.Create("Three", LayoutTemplates.Columns(1, 1, 1));
        var next = LayoutEditing.Remove(three, three.Zones[1]);
        Check("Middle column removed: the left column gets wider",
            three.Zones.Count == 2 && next == three.Zones[0] && Near(three.Zones[0].Right, 2 / 3.0) && LayoutEditing.EmptyShare(three.Zones) == 0,
            string.Join(" | ", three.Zones.Select(z => $"{z.X},{z.Width}")));
        var bigTwo = Template("Template.BigTwo");
        LayoutEditing.Remove(bigTwo, bigTwo.Zones[1]);
        Check("Top-right removed: bottom-right grows upwards",
            bigTwo.Zones.Count == 2 && Near(bigTwo.Zones[1].Y, 0) && Near(bigTwo.Zones[1].Height, 1));
        var lone = ZoneLayout.Create("Loose", [FreeZone.Of(0, 0, 0.3, 0.3), FreeZone.Of(0.5, 0.5, 0.3, 0.3)]);
        LayoutEditing.Remove(lone, lone.Zones[0]);
        Check("Loose zone removed without a neighbour: the other zone stays the same", lone.Zones.Count == 1 && Near(lone.Zones[0].X, 0.5) && Near(lone.Zones[0].Width, 0.3));
        Check("The last zone can't be removed", LayoutEditing.Remove(lone, lone.Zones[0]) is null && lone.Zones.Count == 1);

        // Overlap and empty space
        Check("Overlapping zones are found",
            LayoutEditing.Overlaps([FreeZone.Of(0, 0, 0.6, 1), FreeZone.Of(0.5, 0, 0.5, 1)]).SequenceEqual([(1, 2)]));
        Check("Adjacent zones don't overlap", LayoutEditing.Overlaps(LayoutTemplates.Columns(1, 1)).Count == 0);
        Eq("Half the screen empty", LayoutEditing.EmptyShare([FreeZone.Of(0, 0, 0.5, 1)]), 0.5);

        // Snapping
        Eq("Snapping to 1/2", LayoutEditing.Snap(0.49, LayoutEditing.NiceFractions, 0.02), 0.5);
        Eq("Too far away: no snapping", LayoutEditing.Snap(0.45, LayoutEditing.NiceFractions, 0.02), 0.45);
        Eq("The nearest anchor wins", LayoutEditing.Snap(0.335, [0.3, 1 / 3.0, 0.35], 0.05), 1 / 3.0);

        // Validation
        Check("40 zones are allowed", LayoutEditing.Validate(ZoneLayout.Create("many", LayoutTemplates.Grid(5, 8))).Count == 0);
        Check("More than 40 zones is rejected", LayoutEditing.Validate(ZoneLayout.Create("many", LayoutTemplates.Grid(5, 9))).Count > 0);
        Check("A zone that is too small is rejected", LayoutEditing.Validate(ZoneLayout.Create("small", [FreeZone.Of(0, 0, 0.01, 1)])).Count > 0);
        Check("A zone outside the screen is rejected (layout)", LayoutEditing.Validate(ZoneLayout.Create("out", [FreeZone.Of(-0.2, 0, 0.5, 1)])).Count > 0);
        Check("Overlap is allowed (only a warning in the editor)",
            LayoutEditing.Validate(ZoneLayout.Create("over", [FreeZone.Of(0, 0, 0.6, 1), FreeZone.Of(0.5, 0, 0.5, 1)])).Count == 0);
    }

    static void GapAndTaskbarTests(RECT work)
    {
        var p = Geometry.Partition(0, 1000, [1, 1], 10);
        Eq("Dividing with a 10 px gap", (p[0], p[1]), ((0, 495), (505, 1000)));
        var gapped = Geometry.Compute(work, LayoutTemplates.Columns(1, 1), gap: 8, margin: 12);
        Check("Gap and margin",
            gapped.Zones[0].Full == new RECT(12, 12, 1276, 1380) && gapped.Zones[1].Full == new RECT(1284, 12, 2548, 1380),
            string.Join(", ", gapped.Zones.Select(z => z.Full)));
        Eq("Divider centred in the gap", Geometry.DividerRects(gapped.Splits, 2)[0], new RECT(1279, 12, 1281, 1380));

        var full = new RECT(0, 0, 2560, 1440);
        var layout = Template("Template.TopTwo");
        Eq("Template with zone taskbars hides the Windows taskbar", layout.WindowsTaskbar, ZoneLayout.TaskbarHidden);
        var res = Geometry.Compute(full, layout, taskbarHeight: 40);
        Check("The top zone has no taskbar of its own", res.Zones[0].Taskbar is null && res.Zones[0].Window == new RECT(0, 0, 2560, 720));
        Check("Bottom zones: a 40 px taskbar at the bottom",
            res.Zones[1].Taskbar == new RECT(0, 1400, 1280, 1440) && res.Zones[1].Window == new RECT(0, 720, 1280, 1400)
            && res.Zones[2].Taskbar == new RECT(1280, 1400, 2560, 1440),
            string.Join(", ", res.Zones.Select(z => $"{z.Window}/{z.Taskbar}")));
        var topBar = Geometry.Compute(full, [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarTop)], taskbarHeight: 48).Zones[0];
        Check("Taskbar at the top (48 px, Windows 11)", topBar.Taskbar == new RECT(0, 0, 2560, 48) && topBar.Window == new RECT(0, 48, 2560, 1440) && topBar.TaskbarPosition == FreeZone.TaskbarTop);
        var tiny = Geometry.Compute(new RECT(0, 0, 400, 60), [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarBottom)], taskbarHeight: 40).Zones[0];
        Eq("A taskbar takes at most half of a small zone", tiny.Taskbar!.Value.Height, 30);
    }

    static void TextTests()
    {
        Text.SetLanguage("en");
        Eq("English: text in English", Text.Get("Layout.Mine"), "My layout");
        Text.SetLanguage("nl");
        Eq("Dutch: text in Dutch", Text.Get("Layout.Mine"), "Mijn indeling");
        Eq("Unknown key: the key itself", Text.Get("Does.Not.Exist"), "Does.Not.Exist");

        // Every key the app uses must exist.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Panewise"))) dir = dir.Parent;
        if (dir is null) { Text.SetLanguage("en"); Check("Source code found for the text check", false); return; }
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(dir.FullName, "src"), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            string code = string.Join('\n', File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//")));
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, @"\{l:Tr\s+([\w.]+)\}|Text\.(?:Get|Format)\(""([\w.]+)""[,)]|\bT\(""([\w.]+)""[,)]"))
                keys.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
        }
        var missing = keys.Where(k => !Text.Has(k)).ToList();
        Text.SetLanguage("en");
        Check($"All {keys.Count} texts in use exist in Dutch and English", missing.Count == 0 && keys.Count > 100, string.Join(", ", missing));
    }

    static void StoreTest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "panewise-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using var store = new SettingsStore(dir);
            var s = store.Load(out string? err);
            Check("No file: default settings and first run", err is null && !s.FirstRunCompleted);
            s.FirstRunCompleted = true;
            s.ActiveLayout = "2/3 + 1/3";
            store.Save(s);
            using (var second = new SettingsStore(dir))
                Check("Saved settings are read again", second.Load(out _).ActiveLayout == "2/3 + 1/3");

            string oldDir = Path.Combine(dir, "old");
            Directory.CreateDirectory(oldDir);
            const string dutch = "{ // my settings\n \"versie\": 3, \"tussenruimte\": 7, \"taal\": \"en\" }";
            File.WriteAllText(Path.Combine(oldDir, "settings.json"), dutch);
            using (var old = new SettingsStore(oldDir))
            {
                var o = old.Load(out string? oldErr);
                string now = File.ReadAllText(Path.Combine(oldDir, "settings.json"));
                Check("An older file is rewritten once with English names", oldErr is null && o.Gap == 7
                    && now.Contains("\"gap\": 7") && !SettingsStore.IsOldFormat(now), now);
                Check("The original older file is kept as a backup",
                    File.ReadAllText(Path.Combine(oldDir, SettingsStore.BackupName)) == dutch);
            }

            store.Watch();
            string? error = null;
            AppSettings? changed = null;
            store.Error += m => error = m;
            store.Changed += c => changed = c;

            File.WriteAllText(store.FilePath, "{ \"version\": 4, \"thickness\": 2 }");
            Wait(() => error is not null);
            Check("An error in the file: a message, and the previous settings stay", error is not null && store.Current.ActiveLayout == "2/3 + 1/3", error ?? "no message");

            File.WriteAllText(store.FilePath, "{ \"version\": 4, \"activeLayout\": \"1/3 + 2/3\", \"firstRunCompleted\": true }");
            Wait(() => changed is not null);
            Check("A change in the file is picked up right away", changed?.ActiveLayout == "1/3 + 2/3");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static void Wait(Func<bool> condition)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && sw.ElapsedMilliseconds < 4000) Thread.Sleep(50);
    }
}
