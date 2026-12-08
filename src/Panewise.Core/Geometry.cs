namespace Panewise.Core;

/// <summary>One virtual monitor: the whole zone, the part for windows and optionally its own taskbar.</summary>
public sealed record ZoneInfo(RECT Full, RECT Window, RECT? Taskbar, string? TaskbarPosition, FreeZone Zone);

/// <summary>A border between adjacent zones, for the divider. Vertical: Position is x, Start/End are y.</summary>
public sealed record SplitLine(bool Vertical, int Position, int Start, int End);

public sealed record LayoutResult(IReadOnlyList<ZoneInfo> Zones, IReadOnlyList<SplitLine> Splits)
{
    public static readonly LayoutResult Empty = new([], []);
    public IReadOnlyList<RECT> WindowRects => Zones.Select(z => z.Window).ToList();
}

/// <summary>Pure maths, separate from Windows, so it can be tested.</summary>
public static class Geometry
{
    /// <summary>Divides an area by a layout, with space between the zones and along the edge.</summary>
    public static LayoutResult Compute(RECT area, ZoneLayout layout, int gap = 0, int margin = 0, int taskbarHeight = 40) =>
        Compute(area, layout.Zones, gap, margin, taskbarHeight);

    public static LayoutResult Compute(RECT area, IReadOnlyList<FreeZone> zones, int gap = 0, int margin = 0, int taskbarHeight = 40)
    {
        var inner = new RECT(area.Left + margin, area.Top + margin, area.Right - margin, area.Bottom - margin);
        if (inner.Width < 10 || inner.Height < 10) inner = area;
        gap = Math.Max(0, gap);
        int barHeight = Math.Max(16, taskbarHeight);
        int X(double f) => inner.Left + (int)Math.Round(Math.Clamp(f, 0, 1) * inner.Width);
        int Y(double f) => inner.Top + (int)Math.Round(Math.Clamp(f, 0, 1) * inner.Height);
        int before = gap - gap / 2, after = gap / 2; // space after an edge on the left/top, before an edge on the right/bottom

        var result = new List<ZoneInfo>();
        foreach (var z in zones)
        {
            int l = X(z.X), t = Y(z.Y), r = X(z.Right), b = Y(z.Bottom);
            if (l > inner.Left) l += before;
            if (t > inner.Top) t += before;
            if (r < inner.Right) r -= after;
            if (b < inner.Bottom) b -= after;
            if (r - l < 20) r = l + 20;
            if (b - t < 20) b = t + 20;
            var full = new RECT(l, t, r, b);
            RECT window = full;
            RECT? bar = null;
            int h = Math.Min(barHeight, full.Height / 2);
            if (z.Taskbar == FreeZone.TaskbarBottom)
            {
                bar = new RECT(l, b - h, r, b);
                window = new RECT(l, t, r, b - h);
            }
            else if (z.Taskbar == FreeZone.TaskbarTop)
            {
                bar = new RECT(l, t, r, t + h);
                window = new RECT(l, t + h, r, b);
            }
            result.Add(new ZoneInfo(full, window, bar, bar is null ? null : z.Taskbar, z));
        }
        return new LayoutResult(result, Splits(zones, X, Y));
    }

    /// <summary>Border lines where two zones touch, merged into continuous lines.</summary>
    static List<SplitLine> Splits(IReadOnlyList<FreeZone> zones, Func<double, int> X, Func<double, int> Y)
    {
        var segments = new List<SplitLine>();
        for (int i = 0; i < zones.Count; i++)
            for (int j = 0; j < zones.Count; j++)
            {
                if (i == j) continue;
                var a = zones[i]; var b = zones[j];
                if (Math.Abs(a.Right - b.X) <= LayoutEditing.Same && a.Right < 1 - LayoutEditing.Same)
                {
                    double s = Math.Max(a.Y, b.Y), e = Math.Min(a.Bottom, b.Bottom);
                    if (e - s > LayoutEditing.Same) segments.Add(new SplitLine(true, X(b.X), Y(s), Y(e)));
                }
                if (Math.Abs(a.Bottom - b.Y) <= LayoutEditing.Same && a.Bottom < 1 - LayoutEditing.Same)
                {
                    double s = Math.Max(a.X, b.X), e = Math.Min(a.Right, b.Right);
                    if (e - s > LayoutEditing.Same) segments.Add(new SplitLine(false, Y(b.Y), X(s), X(e)));
                }
            }
        var merged = new List<SplitLine>();
        foreach (var group in segments.GroupBy(x => (x.Vertical, x.Position)))
        {
            SplitLine? current = null;
            foreach (var seg in group.OrderBy(x => x.Start))
            {
                if (current is not null && seg.Start <= current.End) current = current with { End = Math.Max(current.End, seg.End) };
                else
                {
                    if (current is not null) merged.Add(current);
                    current = seg;
                }
            }
            if (current is not null) merged.Add(current);
        }
        return merged;
    }

    /// <summary>Divides a length by weights, with gaps, without rounding holes.</summary>
    public static List<(int Start, int End)> Partition(int start, int length, IReadOnlyList<double> weights, int gap)
    {
        int n = weights.Count;
        int available = Math.Max(n, length - gap * (n - 1));
        double total = weights.Sum();
        var result = new List<(int, int)>(n);
        double acc = 0;
        int s = start;
        for (int i = 0; i < n; i++)
        {
            acc += weights[i];
            int e = i == n - 1 ? start + length : start + (int)Math.Round(available * acc / total) + i * gap;
            result.Add((s, e));
            s = e + gap;
        }
        return result;
    }

    /// <summary>Columns by weights (a simple layout, among others for tests).</summary>
    public static List<RECT> ComputeZones(RECT work, IReadOnlyList<double> weights) =>
        Compute(work, LayoutTemplates.Columns(weights.ToArray())).WindowRects.ToList();

    /// <summary>The zone that contains a point; outside all zones, the nearest one.</summary>
    public static int ZoneIndexAt(IReadOnlyList<RECT> zones, POINT p)
    {
        if (zones.Count == 0) return -1;
        for (int i = 0; i < zones.Count; i++)
            if (zones[i].Contains(p)) return i;
        int best = 0;
        long bestDistance = long.MaxValue;
        for (int i = 0; i < zones.Count; i++)
        {
            long dx = Math.Max(0, Math.Max(zones[i].Left - p.X, p.X - (zones[i].Right - 1)));
            long dy = Math.Max(0, Math.Max(zones[i].Top - p.Y, p.Y - (zones[i].Bottom - 1)));
            long d = dx * dx + dy * dy;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    /// <summary>
    /// The neighbouring zone in a direction (dx -1/1 or dy -1/1), like a monitor next to it. -1 if there is none.
    /// With several candidates, the nearest zone at the same height (or width) as the reference point wins.
    /// </summary>
    public static int Neighbour(IReadOnlyList<RECT> zones, int from, int dx, int dy, POINT reference)
    {
        if (from < 0 || from >= zones.Count) return -1;
        var f = zones[from];
        const int tolerance = 4;
        int best = -1;
        (long distance, long miss, long overlap) bestScore = (long.MaxValue, long.MaxValue, 0);
        for (int i = 0; i < zones.Count; i++)
        {
            if (i == from) continue;
            var z = zones[i];
            long distance, overlap, miss;
            if (dx != 0)
            {
                bool side = dx < 0 ? z.Right <= f.Left + tolerance : z.Left >= f.Right - tolerance;
                if (!side) continue;
                overlap = Math.Min(z.Bottom, f.Bottom) - Math.Max(z.Top, f.Top);
                distance = dx < 0 ? f.Left - z.Right : z.Left - f.Right;
                miss = reference.Y < z.Top ? z.Top - reference.Y : reference.Y >= z.Bottom ? reference.Y - z.Bottom + 1 : 0;
            }
            else
            {
                bool side = dy < 0 ? z.Bottom <= f.Top + tolerance : z.Top >= f.Bottom - tolerance;
                if (!side) continue;
                overlap = Math.Min(z.Right, f.Right) - Math.Max(z.Left, f.Left);
                distance = dy < 0 ? f.Top - z.Bottom : z.Top - f.Bottom;
                miss = reference.X < z.Left ? z.Left - reference.X : reference.X >= z.Right ? reference.X - z.Right + 1 : 0;
            }
            if (overlap <= 0) continue;
            var score = (Math.Max(0, distance) / 8, miss, -overlap);
            if (best < 0 || score.CompareTo(bestScore) < 0) { best = i; bestScore = score; }
        }
        return best;
    }

    /// <summary>
    /// Position after dragging a zone-maximized window away: its old size, with the mouse
    /// at the same relative place across the width and always above the window.
    /// </summary>
    public static RECT DragRestoreRect(RECT now, POINT cursor, int savedWidth, int savedHeight, int margin = 40)
    {
        double rel = (cursor.X - now.Left) / (double)Math.Max(1, now.Width);
        int left = cursor.X - (int)Math.Round(rel * savedWidth);
        left = Math.Max(Math.Min(left, cursor.X - margin), cursor.X - savedWidth + margin);
        return new RECT(left, now.Top, left + savedWidth, now.Top + savedHeight);
    }

    /// <summary>Moves a window from one area to another, keeping its relative position.</summary>
    public static RECT MoveBetween(RECT window, RECT from, RECT to)
    {
        int w = Math.Min(window.Width, to.Width), h = Math.Min(window.Height, to.Height);
        double fx = from.Width > window.Width ? (window.Left - from.Left) / (double)(from.Width - window.Width) : 0.5;
        double fy = from.Height > window.Height ? (window.Top - from.Top) / (double)(from.Height - window.Height) : 0.5;
        fx = Math.Clamp(fx, 0, 1);
        fy = Math.Clamp(fy, 0, 1);
        int left = to.Left + (int)Math.Round(fx * (to.Width - w));
        int top = to.Top + (int)Math.Round(fy * (to.Height - h));
        return new RECT(left, top, left + w, top + h);
    }

    /// <summary>Centres a window horizontally in an area; its vertical position stays the same where possible.</summary>
    public static RECT CenterInArea(RECT window, RECT area)
    {
        int w = Math.Min(window.Width, area.Width), h = Math.Min(window.Height, area.Height);
        int left = area.Left + (area.Width - w) / 2;
        int top = Math.Clamp(window.Top, area.Top, area.Bottom - h);
        return new RECT(left, top, left + w, top + h);
    }

    /// <summary>Rectangles for the divider lines, centred on each border between two zones.</summary>
    public static List<RECT> DividerRects(IReadOnlyList<SplitLine> splits, int thickness)
    {
        var list = new List<RECT>();
        int t = Math.Max(1, thickness);
        foreach (var s in splits)
        {
            int p = s.Position - t / 2;
            list.Add(s.Vertical ? new RECT(p, s.Start, p + t, s.End) : new RECT(s.Start, p, s.End, p + t));
        }
        return list;
    }

    /// <summary>Reads a colour as #RRGGBB.</summary>
    public static bool TryParseColor(string? text, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (text is null || text.Length != 7 || text[0] != '#') return false;
        if (!uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint v)) return false;
        r = (byte)(v >> 16); g = (byte)(v >> 8); b = (byte)v;
        return true;
    }
}
