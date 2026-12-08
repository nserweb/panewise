using Panewise.Core;

namespace ZoneProbe;

/// <summary>Controleert of een draaiende Panewise de scheidingslijnen op de juiste plek toont.</summary>
static class AppCheck
{
    public static int Run()
    {
        var lines = new List<(IntPtr Handle, RECT Rect, bool Visible, long ExStyle)>();
        Native.EnumWindows((h, _) =>
        {
            if (Native.ClassName(h) == "PanewiseScheidingslijn")
                lines.Add((h, Native.WindowRect(h), Native.IsWindowVisible(h), Native.ExStyle(h)));
            return true;
        }, IntPtr.Zero);

        var target = Monitors.Largest(Monitors.GetAll());
        Console.WriteLine($"Grootste scherm: {target?.DeviceName} {target?.Bounds}, werkgebied {target?.Work}");
        Console.WriteLine($"Scheidingslijnen gevonden: {lines.Count}");
        foreach (var l in lines)
        {
            bool clickThrough = (l.ExStyle & 0x20) != 0 && (l.ExStyle & 0x80000) != 0;
            bool topmost = (l.ExStyle & 0x8) != 0;
            bool noActivate = (l.ExStyle & 0x08000000) != 0;
            Console.WriteLine($"- {l.Rect}, zichtbaar={l.Visible}, klikken gaan erdoorheen={clickThrough}, altijd bovenop={topmost}, krijgt geen focus={noActivate}");
        }
        return 0;
    }
}
