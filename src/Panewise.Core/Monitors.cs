using System.Runtime.InteropServices;

namespace Panewise.Core;

public sealed record MonitorDescriptor(IntPtr Handle, string DeviceName, RECT Bounds, RECT Work, bool IsPrimary)
{
    public string Label => $"{Bounds.Width} × {Bounds.Height}{(IsPrimary ? ", hoofdscherm" : "")}";
}

public static class Monitors
{
    public static List<MonitorDescriptor> GetAll()
    {
        var list = new List<MonitorDescriptor>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, d) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(h, ref mi))
                list.Add(new MonitorDescriptor(h, mi.szDevice, mi.rcMonitor, mi.rcWork, (mi.dwFlags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static MonitorDescriptor? Find(IntPtr handle) => GetAll().FirstOrDefault(m => m.Handle == handle);

    public static MonitorDescriptor? Largest(IReadOnlyList<MonitorDescriptor> all) =>
        all.OrderByDescending(m => (long)m.Bounds.Width * m.Bounds.Height).ThenByDescending(m => m.IsPrimary).FirstOrDefault();

    /// <summary>
    /// Picks the screen to split. First by device name and resolution; if Windows changed the name
    /// (for example after unplugging and reconnecting), by resolution. Without a choice: the largest screen.
    /// </summary>
    public static MonitorDescriptor? Select(IReadOnlyList<MonitorDescriptor> all, MonitorChoice? choice)
    {
        if (choice is null || string.IsNullOrEmpty(choice.Device)) return Largest(all);
        bool SameSize(MonitorDescriptor m) => choice.Width <= 0 || (m.Bounds.Width == choice.Width && m.Bounds.Height == choice.Height);
        return all.FirstOrDefault(m => m.DeviceName == choice.Device && SameSize(m))
            ?? (choice.Width > 0 ? all.Where(SameSize).OrderByDescending(m => m.IsPrimary).FirstOrDefault() : null);
    }

    /// <summary>The neighbouring screen to the left (-1) or right (+1) of a screen, or null.</summary>
    public static MonitorDescriptor? Neighbour(IReadOnlyList<MonitorDescriptor> all, MonitorDescriptor from, int direction)
    {
        var candidates = all.Where(m => m.Handle != from.Handle &&
            (direction < 0 ? m.Bounds.Center.X < from.Bounds.Left : m.Bounds.Center.X > from.Bounds.Right));
        return direction < 0
            ? candidates.OrderByDescending(m => m.Bounds.Right).FirstOrDefault()
            : candidates.OrderBy(m => m.Bounds.Left).FirstOrDefault();
    }
}
