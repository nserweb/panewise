using Panewise.Core;

namespace ZoneProbe;

static class SelfTest
{
    static int passed, failed;

    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) passed++; else failed++;
        Console.WriteLine($"{(ok ? "OK      " : "MISLUKT ")} {name}{(ok || detail == "" ? "" : "  → " + detail)}");
    }

    static void Eq<T>(string name, T actual, T expected) =>
        Check(name, EqualityComparer<T>.Default.Equals(actual, expected), $"verwacht {expected}, kreeg {actual}");

    public static int Run()
    {
        Text.SetLanguage("nl");
        var work = new RECT(0, 0, 2560, 1392);

        // Zones
        var z = Geometry.ComputeZones(work, [1, 1]);
        Eq("50/50: twee zones", z.Count, 2);
        Eq("50/50: zone 1", z[0], new RECT(0, 0, 1280, 1392));
        Eq("50/50: zone 2", z[1], new RECT(1280, 0, 2560, 1392));
        var z21 = Geometry.ComputeZones(work, [2, 1]);
        Eq("2/3 + 1/3: breedtes", (z21[0].Width, z21[1].Width), (1707, 853));
        var z3 = Geometry.ComputeZones(work, [1, 1, 1]);
        Check("3 kolommen: sluiten aan en vullen het scherm",
            z3[0].Left == 0 && z3[0].Right == z3[1].Left && z3[1].Right == z3[2].Left && z3[2].Right == 2560,
            string.Join(", ", z3));
        var offset = Geometry.ComputeZones(new RECT(-1920, 0, 0, 1020), [1, 1]);
        Eq("Zones op scherm links van het hoofdscherm", offset[1], new RECT(-960, 0, 0, 1020));


        Eq("Zone bij x=1279", Geometry.ZoneIndexAt(z, new POINT(1279, 10)), 0);
        Eq("Zone bij x=1280", Geometry.ZoneIndexAt(z, new POINT(1280, 10)), 1);
        Eq("Zone links van het scherm", Geometry.ZoneIndexAt(z, new POINT(-5, 10)), 0);
        Eq("Zone rechts van het scherm", Geometry.ZoneIndexAt(z, new POINT(3000, 10)), 1);

        // Wegslepen
        Eq("Wegslepen: muis in het midden blijft in het midden",
            Geometry.DragRestoreRect(z[1], new POINT(1920, 20), 900, 650), new RECT(1470, 0, 2370, 650));
        var edge = Geometry.DragRestoreRect(z[1], new POINT(2550, 20), 900, 650);
        Check("Wegslepen: muis aan de rand blijft boven het venster", edge.Left == 1690 && edge.Right == 2590, edge.ToString());

        // Verplaatsen
        Eq("Verplaatsen naar zone 2 behoudt relatieve positie",
            Geometry.MoveBetween(new RECT(120, 100, 1020, 750), z[0], z[1]), new RECT(1400, 100, 2300, 750));
        var big = Geometry.MoveBetween(new RECT(0, 0, 1700, 1392), z21[0], z21[1]);
        Check("Verplaatsen: te breed venster wordt passend gemaakt", big.Width == 853 && big.Left == 1707, big.ToString());
        Eq("Centreren in zone", Geometry.CenterInArea(new RECT(1000, 200, 1800, 800), z[0]), new RECT(240, 200, 1040, 800));

        // Scheidingslijn
        var lines = Geometry.DividerRects(Geometry.Compute(work, LayoutTemplates.Columns(1, 1)).Splits, 2);
        Check("Scheidingslijn: één lijn van 2 px op de grens", lines.Count == 1 && lines[0].Equals(new RECT(1279, 0, 1281, 1392)), string.Join(", ", lines));
        Eq("Drie kolommen: twee lijnen", Geometry.DividerRects(Geometry.Compute(work, LayoutTemplates.Columns(1, 1, 1)).Splits, 2).Count, 2);
        Check("Kleur #5A5A5A wordt gelezen", Geometry.TryParseColor("#5A5A5A", out byte r, out byte g, out byte b) && r == 0x5A && g == 0x5A && b == 0x5A);
        Check("Ongeldige kleur wordt geweigerd", !Geometry.TryParseColor("grijs", out _, out _, out _));

        LayoutTests(work);
        EditingTests();
        GapAndTaskbarTests(work);
        TextTests();

        // Instellingen
        var defaults = new AppSettings();
        Check("Standaardinstellingen zijn geldig", defaults.Validate().Count == 0, string.Join(" ", defaults.Validate()));
        Eq("Standaard: drie indelingen", defaults.Layouts.Count, 3);
        Eq("Standaard: taakbalk in Windows 11-stijl", defaults.Taskbars.Style, TaskbarSettings.StyleWindows11);
        var round = SettingsStore.Parse(SettingsStore.Serialize(defaults));
        Check("Instellingen: opslaan en teruglezen",
            round.Layouts.Count == 3 && Math.Abs(round.Layouts[1].Zones[0].Width - 2 / 3.0) < 0.001 && round.Divider.Color == defaults.Divider.Color
            && round.Version == 3 && round.Language == AppSettings.LanguageAuto && round.Taskbars.Style == TaskbarSettings.StyleWindows11);
        Check("Instellingen met commentaar en komma aan het eind",
            SettingsStore.TryParse("{ // mijn instellingen\n \"versie\": 3, \"tussenruimte\": 8, }", out var c1, out _) && c1.Gap == 8);
        Check("Tikfout in naam geeft duidelijke melding",
            !SettingsStore.TryParse("{ \"versie\": 3, \"tussenruimt\": 8 }", out _, out string? e1) && e1!.Contains("onbekende instelling"), e1 ?? "");
        Check("Vak zonder breedte wordt geweigerd",
            !SettingsStore.TryParse("{ \"versie\": 3, \"indelingen\": [{ \"naam\": \"x\", \"vakken\": [{ \"x\": 0, \"y\": 0, \"breedte\": 0, \"hoogte\": 1 }] }] }", out _, out string? e0), e0 ?? "");
        Check("Vak buiten het scherm wordt geweigerd",
            !SettingsStore.TryParse("{ \"versie\": 3, \"indelingen\": [{ \"naam\": \"x\", \"vakken\": [{ \"x\": 0.8, \"y\": 0, \"breedte\": 0.5, \"hoogte\": 1 }] }] }", out _, out _));
        Check("Onbekende taakbalkpositie wordt geweigerd",
            !SettingsStore.TryParse("{ \"versie\": 3, \"indelingen\": [{ \"naam\": \"x\", \"vakken\": [{ \"x\": 0, \"y\": 0, \"breedte\": 1, \"hoogte\": 1, \"taakbalk\": \"links\" }] }] }", out _, out _));
        Check("Indeling zonder vakken wordt geweigerd",
            !SettingsStore.TryParse("{ \"versie\": 3, \"indelingen\": [{ \"naam\": \"x\", \"vakken\": [] }] }", out _, out _));
        Check("Twee indelingen met dezelfde naam worden geweigerd",
            !SettingsStore.TryParse("{ \"versie\": 3, \"indelingen\": [{ \"naam\": \"A\" }, { \"naam\": \"a\" }] }", out _, out _));
        Check("Onbekende taal wordt geweigerd", !SettingsStore.TryParse("{ \"versie\": 3, \"taal\": \"fr\" }", out _, out _));
        Check("Taal Engels wordt gelezen", SettingsStore.TryParse("{ \"versie\": 3, \"taal\": \"en\" }", out var en, out _) && en.Language == "en");
        Check("Lijn van 30 px wordt geweigerd", !SettingsStore.TryParse("{ \"scheidingslijn\": { \"dikte\": 30 } }", out _, out _));
        Check("Taakbalk van 100 px wordt geweigerd", !SettingsStore.TryParse("{ \"versie\": 3, \"taakbalken\": { \"hoogte\": 100 } }", out _, out _));
        Check("Kapotte JSON wordt geweigerd met regelnummer",
            !SettingsStore.TryParse("{\n\"tussenruimte\": [1, 1\n}", out _, out string? e2) && e2!.Contains("regel"), e2 ?? "");
        var compact = TaskbarSettings.Preset(TaskbarSettings.StyleCompact);
        Check("Compacte stijl: titels, links, zonder Windows 11-onderdelen",
            !compact.IsWindows11 && compact.ShowTitles && compact.Alignment == TaskbarSettings.AlignLeft && !compact.Search && !compact.PinnedApps);
        Check("Windows 11-stijl: alles zoals Windows",
            TaskbarSettings.Preset(TaskbarSettings.StyleWindows11) is { IsWindows11: true, StartButton: true, Search: true, Clock: true, Alignment: TaskbarSettings.AlignCenter, Height: 48 });

        // Oude instellingen (versie 1)
        var v1 = SettingsStore.Parse("{ \"kolommen\": [4, 2], \"toetsenbord\": false, \"eersteStartAfgerond\": true }");
        Check("Versie 1 met [4, 2] wordt 2/3 + 1/3", v1.Version == 3 && v1.ActiveLayout == "2/3 + 1/3" && v1.Layouts.Count == 3, $"{v1.ActiveLayout}, {v1.Layouts.Count}");
        Check("Versie 1: toetsenbord uit blijft uit", !v1.Keyboard.Arrows && !v1.Keyboard.Vertical && !v1.Keyboard.SwitchLayouts);
        Check("Versie 1: eerste start blijft afgerond", v1.FirstRunCompleted);
        var v1own = SettingsStore.Parse("{ \"kolommen\": [1, 1, 1] }");
        Check("Versie 1 met eigen kolommen wordt \"Mijn indeling\"",
            v1own.ActiveLayout == "Mijn indeling" && v1own.GetActiveLayout().ZoneCount == 3 && v1own.Layouts.Count == 4);
        Check("Versie 1 met kolom van 0 geeft toch een geldige indeling",
            SettingsStore.TryParse("{ \"kolommen\": [0, 1] }", out var v1zero, out string? ez) && v1zero.GetActiveLayout().ZoneCount == 1, ez ?? "");

        // Versie 2: boom van splitsingen
        const string v2json = """
            { "versie": 2, "actieveIndeling": "Werk", "taakbalken": { "hoogte": 40 },
              "indelingen": [ { "naam": "Werk", "windowsTaakbalk": "verbergen",
                "vakken": { "splitsing": "kolommen", "delen": [ { "deel": 2 },
                  { "deel": 1, "splitsing": "rijen", "delen": [ { "taakbalk": "onder" }, {} ] } ] } } ] }
            """;
        Check("Versie 2 wordt gelezen", SettingsStore.TryParse(v2json, out var v2, out string? ev2), ev2 ?? "");
        if (v2 is not null)
        {
            var zones = v2.GetActiveLayout().Zones;
            Check("Versie 2: boom wordt drie vrije vakken",
                zones.Count == 3 && Near(zones[0].Width, 2 / 3.0) && Near(zones[1].X, 2 / 3.0) && Near(zones[1].Height, 0.5)
                && Near(zones[2].Y, 0.5) && zones[1].Taskbar == FreeZone.TaskbarBottom && zones[2].Taskbar is null,
                string.Join(" | ", zones.Select(z => $"{z.X},{z.Y},{z.Width},{z.Height},{z.Taskbar}")));
            Check("Versie 2: Windows-taakbalk en versie", v2.GetActiveLayout().WindowsTaskbar == ZoneLayout.TaskbarHidden && v2.Version == 3);
            Check("Versie 2: bestaande taakbalken krijgen de Windows 11-stijl (48 px, zonder titels)",
                v2.Taskbars.IsWindows11 && v2.Taskbars.Height == 48 && !v2.Taskbars.ShowTitles, $"{v2.Taskbars.Style} {v2.Taskbars.Height}");
            Check("Versie 2: eigen keuzes voor de taakbalk blijven",
                SettingsStore.TryParse("{ \"versie\": 2, \"taakbalken\": { \"hoogte\": 36, \"titels\": true, \"klok\": false } }", out var v2bar, out _)
                && !v2bar.Taskbars.Clock && v2bar.Taskbars.Height == 48);
            Check("Versie 2: zelfde pixels als vroeger",
                Geometry.Compute(work, v2.GetActiveLayout()).Zones.Select(z => z.Full).SequenceEqual(
                    [new RECT(0, 0, 1707, 1392), new RECT(1707, 0, 2560, 696), new RECT(1707, 696, 2560, 1392)]),
                string.Join(", ", Geometry.Compute(work, v2.GetActiveLayout()).Zones.Select(z => z.Full)));
        }

        // Schermkeuze
        var big32 = new MonitorDescriptor(new IntPtr(1), @"\\.\DISPLAY4", new RECT(0, 0, 2560, 1440), new RECT(0, 0, 2560, 1392), true);
        var laptop = new MonitorDescriptor(new IntPtr(2), @"\\.\DISPLAY1", new RECT(-1920, 0, 0, 1080), new RECT(-1920, 0, 0, 1020), false);
        var all = new List<MonitorDescriptor> { laptop, big32 };
        var choice = new MonitorChoice { Device = @"\\.\DISPLAY4", Width = 2560, Height = 1440 };
        Eq("Schermkeuze op naam en resolutie", Monitors.Select(all, choice)?.Handle, big32.Handle);
        var renamed = new List<MonitorDescriptor> { laptop, big32 with { DeviceName = @"\\.\DISPLAY7" } };
        Eq("Schermkeuze na nieuwe apparaatnaam (zelfde resolutie)", Monitors.Select(renamed, choice)?.Handle, big32.Handle);
        Eq("Groot scherm losgekoppeld: niets verdelen", Monitors.Select([laptop], choice), null);
        Eq("Zonder keuze: grootste scherm", Monitors.Select(all, null)?.Handle, big32.Handle);
        Eq("Buurscherm links van de 32 inch", Monitors.Neighbour(all, big32, -1)?.Handle, laptop.Handle);
        Eq("Geen buurscherm rechts", Monitors.Neighbour(all, big32, +1), null);

        StoreTest();

        Console.WriteLine();
        Console.WriteLine($"{passed} geslaagd, {failed} mislukt.");
        return failed == 0 ? 0 : 1;
    }

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.001;

    static ZoneLayout Template(string key) =>
        LayoutTemplates.All.First(t => t.Key == key).Create(Text.Get(key));

    static void LayoutTests(RECT work)
    {
        // Vrije vakken naar pixels
        var grid = Geometry.Compute(work, Template("Template.Grid"));
        Check("Raster 2 × 2: vakken sluiten aan en vullen het scherm",
            grid.Zones.Select(z => z.Full).SequenceEqual([new RECT(0, 0, 1280, 696), new RECT(1280, 0, 2560, 696),
                new RECT(0, 696, 1280, 1392), new RECT(1280, 696, 2560, 1392)]),
            string.Join(", ", grid.Zones.Select(z => z.Full)));
        Check("Raster 2 × 2: grenzen worden samengevoegd tot twee doorlopende lijnen",
            grid.Splits.Count == 2 && grid.Splits.Any(s => s.Vertical && s.Position == 1280 && s.Start == 0 && s.End == 1392)
            && grid.Splits.Any(s => !s.Vertical && s.Position == 696 && s.Start == 0 && s.End == 2560),
            string.Join(", ", grid.Splits));
        var big = Geometry.Compute(work, Template("Template.BigTwo"));
        Check("Groot + twee gestapeld: lange lijn en korte lijn rechts",
            big.Splits.Count == 2 && big.Splits.Any(s => s.Vertical && s.Start == 0 && s.End == 1392)
            && big.Splits.Any(s => !s.Vertical && s.Start == big.Zones[1].Full.Left && s.End == 2560),
            string.Join(", ", big.Splits));
        var loose = Geometry.Compute(work, [FreeZone.Of(0.1, 0.1, 0.3, 0.3), FreeZone.Of(0.6, 0.5, 0.4, 0.5)]);
        Check("Losse vakken met lege ruimte: eigen plek, geen scheidingslijn",
            loose.Zones[0].Full == new RECT(256, 139, 1024, 557) && loose.Zones[1].Full == new RECT(1536, 696, 2560, 1392) && loose.Splits.Count == 0,
            string.Join(", ", loose.Zones.Select(z => z.Full)));

        // Buurvakken
        var rects = grid.WindowRects;
        Eq("Raster: rechts van linksboven is rechtsboven", Geometry.Neighbour(rects, 0, 1, 0, new POINT(600, 300)), 1);
        Eq("Raster: onder linksboven is linksonder", Geometry.Neighbour(rects, 0, 0, 1, new POINT(600, 300)), 2);
        Eq("Raster: links van linksboven is niets", Geometry.Neighbour(rects, 0, -1, 0, new POINT(600, 300)), -1);
        var stacked = big.WindowRects;
        Eq("Groot + gestapeld: rechts naar het vak op dezelfde hoogte (onder)", Geometry.Neighbour(stacked, 0, 1, 0, new POINT(800, 1200)), 2);
        Eq("Groot + gestapeld: rechts naar het vak op dezelfde hoogte (boven)", Geometry.Neighbour(stacked, 0, 1, 0, new POINT(800, 200)), 1);
        Eq("Groot + gestapeld: links vanuit onder gaat naar het grote vak", Geometry.Neighbour(stacked, 2, -1, 0, new POINT(2000, 1200)), 0);

        // Sjablonen
        foreach (var (key, create) in LayoutTemplates.All)
        {
            var layout = create(Text.Get(key));
            Check($"Sjabloon \"{Text.Get(key)}\" is geldig en dekt het scherm",
                LayoutEditing.Validate(layout).Count == 0 && LayoutEditing.Overlaps(layout.Zones).Count == 0 && LayoutEditing.EmptyShare(layout.Zones) == 0);
        }
        Eq("Unieke naam", LayoutEditing.UniqueName(LayoutTemplates.Defaults(), "50/50"), "50/50 (2)");
        Eq("Unieke naam, hoofdletters tellen niet", LayoutEditing.UniqueName([ZoneLayout.Create("Werk", [FreeZone.Of(0, 0, 1, 1)])], "werk"), "werk (2)");
    }

    static void EditingTests()
    {
        const double aspect = 2560 / 1440.0;

        // Nieuwe indeling: één vak, plus-knop
        var layout = ZoneLayout.Create("Nieuw", [FreeZone.Of(0, 0, 1, 1)]);
        var added = LayoutEditing.Add(layout, layout.Zones[0], aspect);
        Check("Plus op een vol scherm: het vak wordt naast elkaar gedeeld (breed scherm)",
            layout.Zones.Count == 2 && Near(layout.Zones[0].Width, 0.5) && Near(added.X, 0.5) && Near(added.Width, 0.5) && Near(added.Height, 1));
        LayoutEditing.Add(layout, layout.Zones[1], aspect);
        Check("Plus op een smal vak: onder elkaar gedeeld",
            layout.Zones.Count == 3 && Near(layout.Zones[1].Height, 0.5) && Near(layout.Zones[2].Y, 0.5) && Near(layout.Zones[2].X, 0.5),
            string.Join(" | ", layout.Zones.Select(z => $"{z.X},{z.Y},{z.Width},{z.Height}")));
        Check("Na delen: geen overlap en het scherm is gevuld", LayoutEditing.Overlaps(layout.Zones).Count == 0 && LayoutEditing.EmptyShare(layout.Zones) == 0);

        var gap = ZoneLayout.Create("Leeg", [FreeZone.Of(0, 0, 0.5, 1)]);
        var filled = LayoutEditing.Add(gap, null, aspect);
        Check("Plus met lege ruimte: het nieuwe vak vult het lege stuk",
            gap.Zones.Count == 2 && Near(filled.X, 0.5) && Near(filled.Y, 0) && Near(filled.Width, 0.5) && Near(filled.Height, 1) && Near(gap.Zones[0].Width, 0.5));
        var corner = ZoneLayout.Create("Hoek", [FreeZone.Of(0, 0, 1, 0.5), FreeZone.Of(0, 0.5, 0.5, 0.5)]);
        var hole = LayoutEditing.LargestEmpty(corner.Zones, 12);
        Check("Grootste lege stuk is de hoek rechtsonder", hole is { } h && Near(h.X, 0.5) && Near(h.Y, 0.5) && Near(h.Width, 0.5) && Near(h.Height, 0.5));
        Check("Vol scherm: geen leeg stuk", LayoutEditing.LargestEmpty([FreeZone.Of(0, 0, 1, 1)], 12) is null);

        // Delen met taakbalk: het nieuwe vak krijgt dezelfde taakbalk
        var withBar = ZoneLayout.Create("Balk", [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarBottom)]);
        var half = LayoutEditing.Split(withBar, withBar.Zones[0], sideBySide: false);
        Check("Delen onder elkaar: nieuw vak eronder met dezelfde taakbalk",
            Near(half.Y, 0.5) && half.Taskbar == FreeZone.TaskbarBottom && withBar.Zones.IndexOf(half) == 1);

        // Verwijderen: buurvak neemt de ruimte over
        var three = ZoneLayout.Create("Drie", LayoutTemplates.Columns(1, 1, 1));
        var next = LayoutEditing.Remove(three, three.Zones[1]);
        Check("Middelste kolom weg: linker kolom wordt breder",
            three.Zones.Count == 2 && next == three.Zones[0] && Near(three.Zones[0].Right, 2 / 3.0) && LayoutEditing.EmptyShare(three.Zones) == 0,
            string.Join(" | ", three.Zones.Select(z => $"{z.X},{z.Width}")));
        var bigTwo = Template("Template.BigTwo");
        LayoutEditing.Remove(bigTwo, bigTwo.Zones[1]);
        Check("Rechtsboven weg: rechtsonder groeit naar boven",
            bigTwo.Zones.Count == 2 && Near(bigTwo.Zones[1].Y, 0) && Near(bigTwo.Zones[1].Height, 1));
        var lone = ZoneLayout.Create("Los", [FreeZone.Of(0, 0, 0.3, 0.3), FreeZone.Of(0.5, 0.5, 0.3, 0.3)]);
        LayoutEditing.Remove(lone, lone.Zones[0]);
        Check("Los vak weg zonder buur: ander vak blijft gelijk", lone.Zones.Count == 1 && Near(lone.Zones[0].X, 0.5) && Near(lone.Zones[0].Width, 0.3));
        Check("Laatste vak kan niet weg", LayoutEditing.Remove(lone, lone.Zones[0]) is null && lone.Zones.Count == 1);

        // Overlap en lege ruimte
        Check("Overlappende vakken worden gevonden",
            LayoutEditing.Overlaps([FreeZone.Of(0, 0, 0.6, 1), FreeZone.Of(0.5, 0, 0.5, 1)]).SequenceEqual([(1, 2)]));
        Check("Aangrenzende vakken overlappen niet", LayoutEditing.Overlaps(LayoutTemplates.Columns(1, 1)).Count == 0);
        Eq("Half scherm leeg", LayoutEditing.EmptyShare([FreeZone.Of(0, 0, 0.5, 1)]), 0.5);

        // Vastklikken
        Eq("Vastklikken op 1/2", LayoutEditing.Snap(0.49, LayoutEditing.NiceFractions, 0.02), 0.5);
        Eq("Te ver weg: niet vastklikken", LayoutEditing.Snap(0.45, LayoutEditing.NiceFractions, 0.02), 0.45);
        Eq("Dichtstbijzijnde houvast wint", LayoutEditing.Snap(0.335, [0.3, 1 / 3.0, 0.35], 0.05), 1 / 3.0);

        // Controle
        Check("40 vakken mag", LayoutEditing.Validate(ZoneLayout.Create("veel", LayoutTemplates.Grid(5, 8))).Count == 0);
        Check("Meer dan 40 vakken wordt geweigerd", LayoutEditing.Validate(ZoneLayout.Create("veel", LayoutTemplates.Grid(5, 9))).Count > 0);
        Check("Te klein vak wordt geweigerd", LayoutEditing.Validate(ZoneLayout.Create("klein", [FreeZone.Of(0, 0, 0.01, 1)])).Count > 0);
        Check("Vak buiten het scherm wordt geweigerd", LayoutEditing.Validate(ZoneLayout.Create("uit", [FreeZone.Of(-0.2, 0, 0.5, 1)])).Count > 0);
        Check("Overlap is toegestaan (alleen een waarschuwing in de editor)",
            LayoutEditing.Validate(ZoneLayout.Create("over", [FreeZone.Of(0, 0, 0.6, 1), FreeZone.Of(0.5, 0, 0.5, 1)])).Count == 0);
    }

    static void GapAndTaskbarTests(RECT work)
    {
        var p = Geometry.Partition(0, 1000, [1, 1], 10);
        Eq("Verdelen met 10 px tussenruimte", (p[0], p[1]), ((0, 495), (505, 1000)));
        var gapped = Geometry.Compute(work, LayoutTemplates.Columns(1, 1), gap: 8, margin: 12);
        Check("Tussen- en randruimte",
            gapped.Zones[0].Full == new RECT(12, 12, 1276, 1380) && gapped.Zones[1].Full == new RECT(1284, 12, 2548, 1380),
            string.Join(", ", gapped.Zones.Select(z => z.Full)));
        Eq("Scheidingslijn midden in de tussenruimte", Geometry.DividerRects(gapped.Splits, 2)[0], new RECT(1279, 12, 1281, 1380));

        var full = new RECT(0, 0, 2560, 1440);
        var layout = Template("Template.TopTwo");
        Eq("Sjabloon met eigen taakbalken verbergt de Windows-taakbalk", layout.WindowsTaskbar, ZoneLayout.TaskbarHidden);
        var res = Geometry.Compute(full, layout, taskbarHeight: 40);
        Check("Bovenste vak heeft geen eigen taakbalk", res.Zones[0].Taskbar is null && res.Zones[0].Window == new RECT(0, 0, 2560, 720));
        Check("Onderste vakken: eigen taakbalk van 40 px onderin",
            res.Zones[1].Taskbar == new RECT(0, 1400, 1280, 1440) && res.Zones[1].Window == new RECT(0, 720, 1280, 1400)
            && res.Zones[2].Taskbar == new RECT(1280, 1400, 2560, 1440),
            string.Join(", ", res.Zones.Select(z => $"{z.Window}/{z.Taskbar}")));
        var topBar = Geometry.Compute(full, [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarTop)], taskbarHeight: 48).Zones[0];
        Check("Taakbalk bovenin (48 px, Windows 11)", topBar.Taskbar == new RECT(0, 0, 2560, 48) && topBar.Window == new RECT(0, 48, 2560, 1440) && topBar.TaskbarPosition == "boven");
        var tiny = Geometry.Compute(new RECT(0, 0, 400, 60), [FreeZone.Of(0, 0, 1, 1, FreeZone.TaskbarBottom)], taskbarHeight: 40).Zones[0];
        Eq("Taakbalk neemt hooguit de helft van een klein vak", tiny.Taskbar!.Value.Height, 30);
    }

    static void TextTests()
    {
        Text.SetLanguage("en");
        Eq("Engels: tekst in het Engels", Text.Get("Layout.Mine"), "My layout");
        Text.SetLanguage("nl");
        Eq("Nederlands: tekst in het Nederlands", Text.Get("Layout.Mine"), "Mijn indeling");
        Eq("Onbekende sleutel: de sleutel zelf", Text.Get("Bestaat.Niet"), "Bestaat.Niet");

        // Alle sleutels die de app gebruikt, moeten bestaan.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Panewise"))) dir = dir.Parent;
        if (dir is null) { Check("Broncode gevonden voor tekstcontrole", false); return; }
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
        Check($"Alle {keys.Count} gebruikte teksten bestaan in Nederlands en Engels", missing.Count == 0 && keys.Count > 100, string.Join(", ", missing));
    }

    static void StoreTest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "panewise-zelftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using var store = new SettingsStore(dir);
            var s = store.Load(out string? err);
            Check("Geen bestand: standaardinstellingen en eerste start", err is null && !s.FirstRunCompleted);
            s.FirstRunCompleted = true;
            s.ActiveLayout = "2/3 + 1/3";
            store.Save(s);
            using (var second = new SettingsStore(dir))
                Check("Opgeslagen instellingen worden weer gelezen", second.Load(out _).ActiveLayout == "2/3 + 1/3");

            store.Watch();
            string? error = null;
            AppSettings? changed = null;
            store.Error += m => error = m;
            store.Changed += c => changed = c;

            File.WriteAllText(store.FilePath, "{ \"versie\": 3, \"dikte\": 2 }");
            Wait(() => error is not null);
            Check("Fout in bestand: melding en vorige instellingen blijven", error is not null && store.Current.ActiveLayout == "2/3 + 1/3", error ?? "geen melding");

            File.WriteAllText(store.FilePath, "{ \"versie\": 3, \"actieveIndeling\": \"1/3 + 2/3\", \"eersteStartAfgerond\": true }");
            Wait(() => changed is not null);
            Check("Wijziging in bestand wordt direct opgepikt", changed?.ActiveLayout == "1/3 + 2/3");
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
