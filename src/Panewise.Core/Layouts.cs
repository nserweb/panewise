using System.Text.Json.Serialization;

namespace Panewise.Core;

/// <summary>
/// One virtual monitor in a layout: a free rectangle as a fraction of the screen (0 to 1),
/// optionally with its own taskbar.
/// </summary>
public sealed class FreeZone
{
    public const string TaskbarBottom = "bottom", TaskbarTop = "top";

    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("width")] public double Width { get; set; } = 1;
    [JsonPropertyName("height")] public double Height { get; set; } = 1;
    /// <summary>"bottom", "top" or null (no taskbar of its own).</summary>
    [JsonPropertyName("taskbar"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Taskbar { get; set; }

    [JsonIgnore] public double Right => X + Width;
    [JsonIgnore] public double Bottom => Y + Height;

    public static FreeZone Of(double x, double y, double width, double height, string? taskbar = null) =>
        new() { X = Round(x), Y = Round(y), Width = Round(width), Height = Round(height), Taskbar = taskbar };

    public FreeZone Clone() => new() { X = X, Y = Y, Width = Width, Height = Height, Taskbar = Taskbar };

    /// <summary>Sets the edges; width and height follow from them.</summary>
    public void SetEdges(double left, double top, double right, double bottom)
    {
        X = Round(left); Y = Round(top);
        Width = Round(right - X); Height = Round(bottom - Y);
    }

    public static double Round(double v) => Math.Round(v, 4);
}

/// <summary>A named layout: its zones and what the Windows taskbar does.</summary>
public sealed class ZoneLayout
{
    public const string TaskbarNormal = "normal", TaskbarAutoHide = "autoHide", TaskbarHidden = "hidden";

    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("zones")] public List<FreeZone> Zones { get; set; } = [FreeZone.Of(0, 0, 0.5, 1), FreeZone.Of(0.5, 0, 0.5, 1)];
    /// <summary>What the Windows taskbar on the split screen does while this layout is active.</summary>
    [JsonPropertyName("windowsTaskbar")] public string WindowsTaskbar { get; set; } = TaskbarNormal;

    [JsonIgnore] public int ZoneCount => Zones.Count;
    [JsonIgnore] public bool UsesFullScreen => WindowsTaskbar != TaskbarNormal;

    public ZoneLayout Clone() => new() { Name = Name, Zones = Zones.Select(z => z.Clone()).ToList(), WindowsTaskbar = WindowsTaskbar };

    public static ZoneLayout Create(string name, IEnumerable<FreeZone> zones, string windowsTaskbar = TaskbarNormal) =>
        new() { Name = name, Zones = zones.ToList(), WindowsTaskbar = windowsTaskbar };
}

public static class LayoutTemplates
{
    /// <summary>Columns side by side by ratio, for example (2, 1) for 2/3 + 1/3.</summary>
    public static List<FreeZone> Columns(params double[] weights)
    {
        double total = weights.Sum(), x = 0;
        var list = new List<FreeZone>();
        for (int i = 0; i < weights.Length; i++)
        {
            double right = i == weights.Length - 1 ? 1 : FreeZone.Round(x + weights[i] / total);
            list.Add(FreeZone.Of(x, 0, right - x, 1));
            x = right;
        }
        return list;
    }

    /// <summary>A grid of rows and columns with equal zones.</summary>
    public static List<FreeZone> Grid(int rows, int columns)
    {
        var list = new List<FreeZone>();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
                list.Add(Cell(c / (double)columns, r / (double)rows, (c + 1) / (double)columns, (r + 1) / (double)rows));
        return list;
    }

    static FreeZone Cell(double left, double top, double right, double bottom)
    {
        var z = new FreeZone();
        z.SetEdges(left, top, right, bottom);
        return z;
    }

    public static List<ZoneLayout> Defaults() =>
    [
        ZoneLayout.Create("50/50", Columns(1, 1)),
        ZoneLayout.Create("2/3 + 1/3", Columns(2, 1)),
        ZoneLayout.Create("1/3 + 2/3", Columns(1, 2)),
    ];

    /// <summary>Templates for a new layout. The key is the text key in the translations.</summary>
    public static readonly (string Key, Func<string, ZoneLayout> Create)[] All =
    [
        ("Template.One", n => ZoneLayout.Create(n, [FreeZone.Of(0, 0, 1, 1)])),
        ("Template.Half", n => ZoneLayout.Create(n, Columns(1, 1))),
        ("Template.TwoThirds", n => ZoneLayout.Create(n, Columns(2, 1))),
        ("Template.Three", n => ZoneLayout.Create(n, Columns(1, 1, 1))),
        ("Template.BigTwo", n => ZoneLayout.Create(n, [Cell(0, 0, 2 / 3.0, 1), Cell(2 / 3.0, 0, 1, 0.5), Cell(2 / 3.0, 0.5, 1, 1)])),
        ("Template.Grid", n => ZoneLayout.Create(n, Grid(2, 2))),
        ("Template.TopTwo", n => ZoneLayout.Create(n,
            [Cell(0, 0, 1, 0.5), Cell(0, 0.5, 0.5, 1).WithTaskbar(FreeZone.TaskbarBottom), Cell(0.5, 0.5, 1, 1).WithTaskbar(FreeZone.TaskbarBottom)],
            ZoneLayout.TaskbarHidden)),
    ];

    static FreeZone WithTaskbar(this FreeZone z, string taskbar) { z.Taskbar = taskbar; return z; }
}

/// <summary>Operations for the layout editor. Pure maths (in fractions of the screen), so it can be tested.</summary>
public static class LayoutEditing
{
    public const int MaxZones = 40;
    /// <summary>Smallest zone: 4% of the width or height.</summary>
    public const double MinSize = 0.04;
    /// <summary>Edges that differ by less than this count as the same edge.</summary>
    public const double Same = 0.0015;

    /// <summary>
    /// A new virtual monitor. If part of the screen is empty, it goes there; otherwise the selected
    /// (or largest) zone is split in two along its long side.
    /// </summary>
    public static FreeZone Add(ZoneLayout layout, FreeZone? selected, double aspect)
    {
        var empty = LargestEmpty(layout.Zones, 12);
        if (empty is { } e && e.Width * e.Height >= 0.04)
        {
            var zone = FreeZone.Of(e.X, e.Y, e.Width, e.Height);
            layout.Zones.Add(zone);
            return zone;
        }
        var target = selected ?? layout.Zones.OrderByDescending(z => z.Width * z.Height).First();
        bool sideBySide = target.Width * aspect >= target.Height;
        return Split(layout, target, sideBySide);
    }

    /// <summary>Splits a zone in two: side by side (true) or stacked. Returns the new zone.</summary>
    public static FreeZone Split(ZoneLayout layout, FreeZone zone, bool sideBySide)
    {
        FreeZone added;
        if (sideBySide)
        {
            double mid = FreeZone.Round(zone.X + zone.Width / 2);
            added = FreeZone.Of(mid, zone.Y, zone.Right - mid, zone.Height, zone.Taskbar);
            zone.SetEdges(zone.X, zone.Y, mid, zone.Bottom);
        }
        else
        {
            double mid = FreeZone.Round(zone.Y + zone.Height / 2);
            added = FreeZone.Of(zone.X, mid, zone.Width, zone.Bottom - mid, zone.Taskbar);
            zone.SetEdges(zone.X, zone.Y, zone.Right, mid);
        }
        layout.Zones.Insert(layout.Zones.IndexOf(zone) + 1, added);
        return added;
    }

    /// <summary>
    /// Removes a zone. A neighbour that shares exactly the same whole side takes over the space.
    /// Returns the zone to select afterwards.
    /// </summary>
    public static FreeZone? Remove(ZoneLayout layout, FreeZone zone)
    {
        if (layout.Zones.Count <= 1) return null;
        int index = layout.Zones.IndexOf(zone);
        layout.Zones.Remove(zone);
        foreach (var n in layout.Zones)
        {
            bool sameRows = Near(n.Y, zone.Y) && Near(n.Bottom, zone.Bottom);
            bool sameColumns = Near(n.X, zone.X) && Near(n.Right, zone.Right);
            if (sameRows && Near(n.Right, zone.X)) { n.SetEdges(n.X, n.Y, zone.Right, n.Bottom); return n; }
            if (sameRows && Near(n.X, zone.Right)) { n.SetEdges(zone.X, n.Y, n.Right, n.Bottom); return n; }
            if (sameColumns && Near(n.Bottom, zone.Y)) { n.SetEdges(n.X, n.Y, n.Right, zone.Bottom); return n; }
            if (sameColumns && Near(n.Y, zone.Bottom)) { n.SetEdges(n.X, zone.Y, n.Right, n.Bottom); return n; }
        }
        return layout.Zones[Math.Clamp(index - 1, 0, layout.Zones.Count - 1)];
    }

    /// <summary>Pairs of zones that overlap (numbered from 1).</summary>
    public static List<(int A, int B)> Overlaps(IReadOnlyList<FreeZone> zones)
    {
        var list = new List<(int, int)>();
        for (int i = 0; i < zones.Count; i++)
            for (int j = i + 1; j < zones.Count; j++)
            {
                var a = zones[i]; var b = zones[j];
                double w = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
                double h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
                if (w > Same && h > Same) list.Add((i + 1, j + 1));
            }
        return list;
    }

    /// <summary>The fraction of the screen that no zone covers.</summary>
    public static double EmptyShare(IReadOnlyList<FreeZone> zones, int resolution = 100)
    {
        int empty = 0;
        for (int i = 0; i < resolution; i++)
            for (int j = 0; j < resolution; j++)
            {
                double x = (i + 0.5) / resolution, y = (j + 0.5) / resolution;
                if (!zones.Any(z => x >= z.X && x < z.Right && y >= z.Y && y < z.Bottom)) empty++;
            }
        return empty / (double)(resolution * resolution);
    }

    /// <summary>Largest empty rectangle on a grid (for a new zone). Null if everything is covered.</summary>
    public static FreeZone? LargestEmpty(IReadOnlyList<FreeZone> zones, int resolution)
    {
        var xs = Edges(zones.SelectMany(z => new[] { z.X, z.Right }), resolution);
        var ys = Edges(zones.SelectMany(z => new[] { z.Y, z.Bottom }), resolution);
        FreeZone? best = null;
        double bestArea = 0;
        for (int a = 0; a < xs.Count; a++)
            for (int b = a + 1; b < xs.Count; b++)
                for (int c = 0; c < ys.Count; c++)
                    for (int d = c + 1; d < ys.Count; d++)
                    {
                        double area = (xs[b] - xs[a]) * (ys[d] - ys[c]);
                        if (area <= bestArea + 1e-9) continue;
                        bool free = !zones.Any(z =>
                            Math.Min(z.Right, xs[b]) - Math.Max(z.X, xs[a]) > Same && Math.Min(z.Bottom, ys[d]) - Math.Max(z.Y, ys[c]) > Same);
                        if (!free) continue;
                        bestArea = area;
                        best = FreeZone.Of(xs[a], ys[c], xs[b] - xs[a], ys[d] - ys[c]);
                    }
        return best;
    }

    static List<double> Edges(IEnumerable<double> zoneEdges, int resolution)
    {
        var set = new SortedSet<double>(Enumerable.Range(0, resolution + 1).Select(i => FreeZone.Round(i / (double)resolution)));
        foreach (var e in zoneEdges) set.Add(FreeZone.Round(Math.Clamp(e, 0, 1)));
        return set.ToList();
    }

    /// <summary>
    /// Snaps a value to the nearest anchor (edge of another zone, screen edge or a neat ratio)
    /// if that is within the threshold.
    /// </summary>
    public static double Snap(double value, IEnumerable<double> anchors, double threshold)
    {
        double best = value, distance = threshold;
        foreach (double a in anchors)
        {
            double d = Math.Abs(a - value);
            if (d <= distance) { distance = d; best = a; }
        }
        return best;
    }

    /// <summary>Neat ratios to snap to.</summary>
    public static readonly double[] NiceFractions =
        [0, 1, 1 / 2.0, 1 / 3.0, 2 / 3.0, 1 / 4.0, 3 / 4.0, 1 / 5.0, 2 / 5.0, 3 / 5.0, 4 / 5.0, 1 / 6.0, 5 / 6.0];

    static bool Near(double a, double b) => Math.Abs(a - b) <= Same;

    /// <summary>Problems with a layout, in plain language. Empty if everything is fine.</summary>
    public static List<string> Validate(ZoneLayout layout)
    {
        var errors = new List<string>();
        string name = string.IsNullOrWhiteSpace(layout.Name) ? "?" : layout.Name;
        if (layout.Zones is null || layout.Zones.Count == 0) { errors.Add(Text.Format("Error.NoZones", name)); return errors; }
        if (layout.WindowsTaskbar is not (ZoneLayout.TaskbarNormal or ZoneLayout.TaskbarAutoHide or ZoneLayout.TaskbarHidden))
            errors.Add(Text.Format("Error.WindowsTaskbar", name));
        if (layout.Zones.Count > MaxZones) errors.Add(Text.Format("Error.TooManyZones", name, layout.Zones.Count, MaxZones));
        foreach (var z in layout.Zones)
        {
            if (z is null) { errors.Add(Text.Format("Error.NoZones", name)); continue; }
            bool inside = z.X >= -Same && z.Y >= -Same && z.Right <= 1 + Same && z.Bottom <= 1 + Same;
            if (!inside || !(z.Width >= MinSize - Same) || !(z.Height >= MinSize - Same) || double.IsNaN(z.X + z.Y + z.Width + z.Height))
            {
                errors.Add(Text.Format("Error.ZoneOutside", name));
                break;
            }
            if (z.Taskbar is not (null or FreeZone.TaskbarBottom or FreeZone.TaskbarTop))
            {
                errors.Add(Text.Format("Error.ZoneTaskbar", name));
                break;
            }
        }
        return errors;
    }

    /// <summary>A name that doesn't exist yet, for example "Workspace (2)".</summary>
    public static string UniqueName(IEnumerable<ZoneLayout> layouts, string wanted)
    {
        var names = new HashSet<string>(layouts.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(wanted)) return wanted;
        for (int i = 2; ; i++)
            if (!names.Contains($"{wanted} ({i})")) return $"{wanted} ({i})";
    }
}
