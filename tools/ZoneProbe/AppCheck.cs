using Panewise.Core;

namespace ZoneProbe;

/// <summary>Checks that a running Panewise shows its divider lines in the right place.</summary>
static class AppCheck
{
    public static int Run()
    {
        var lines = new List<(IntPtr Handle, RECT Rect, bool Visible, long ExStyle)>();
        Native.EnumWindows((h, _) =>
        {
            if (Native.ClassName(h) == "PanewiseDivider")
                lines.Add((h, Native.WindowRect(h), Native.IsWindowVisible(h), Native.ExStyle(h)));
            return true;
        }, IntPtr.Zero);

        var target = Monitors.Largest(Monitors.GetAll());
        Console.WriteLine($"Largest screen: {target?.DeviceName} {target?.Bounds}, work area {target?.Work}");
        Console.WriteLine($"Divider lines found: {lines.Count}");
        foreach (var l in lines)
        {
            bool clickThrough = (l.ExStyle & 0x20) != 0 && (l.ExStyle & 0x80000) != 0;
            bool topmost = (l.ExStyle & 0x8) != 0;
            bool noActivate = (l.ExStyle & 0x08000000) != 0;
            Console.WriteLine($"- {l.Rect}, visible={l.Visible}, click-through={clickThrough}, topmost={topmost}, never focused={noActivate}");
        }
        return 0;
    }
}
