namespace Panewise.Core;

/// <summary>A window as it should appear on a taskbar.</summary>
public sealed record TaskWindow(IntPtr Handle, string Title, int Zone, bool IsForeground, bool IsMinimized, uint ProcessId);

/// <summary>
/// Finds the windows Windows would also put on the taskbar, and works out which virtual monitor they are in.
/// Minimized windows count where they will come back.
/// </summary>
public static class WindowCatalog
{
    public static List<TaskWindow> Snapshot(IntPtr monitor, IReadOnlyList<RECT> zones)
    {
        var list = new List<TaskWindow>();
        if (zones.Count == 0) return list;
        IntPtr fg = Native.GetForegroundWindow();
        IntPtr fgRoot = fg == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(fg, Native.GA_ROOTOWNER);

        Native.EnumWindows((h, _) =>
        {
            if (!IsTaskbarWindow(h)) return true;
            uint pid = Native.ProcessId(h);
            if (Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST) != monitor) return true;
            bool minimized = Native.IsIconic(h);
            RECT r = minimized ? RestoredRect(h, monitor) : Native.Frame(h);
            int zone = Geometry.ZoneIndexAt(zones, r.Center);
            list.Add(new TaskWindow(h, Native.WindowText(h), zone, h == fg || h == fgRoot, minimized, pid));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Roughly the same rules as the Windows taskbar.</summary>
    public static bool IsTaskbarWindow(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.IsCloaked(h)) return false;
        if (Native.GetWindowTextLength(h) == 0) return false;
        long ex = Native.ExStyle(h);
        if ((ex & Native.WS_EX_APPWINDOW) == 0)
        {
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0 || (ex & Native.WS_EX_NOACTIVATE) != 0) return false;
            if (Native.GetWindow(h, 4) != IntPtr.Zero) return false; // GW_OWNER: dialogs belong to their owner
        }
        return Native.ClassName(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    static RECT RestoredRect(IntPtr h, IntPtr monitor)
    {
        var wp = new Native.WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(h, ref wp);
        var mi = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
        Native.GetMonitorInfo(monitor, ref mi);
        return wp.rcNormalPosition.Offset(mi.rcWork.Left - mi.rcMonitor.Left, mi.rcWork.Top - mi.rcMonitor.Top);
    }

    /// <summary>Brings a window to the front, or minimizes it if it is already in front (like the Windows taskbar).</summary>
    public static void ActivateOrMinimize(IntPtr h, bool isForeground)
    {
        if (isForeground && !Native.IsIconic(h))
        {
            Native.ShowWindow(h, Native.SW_MINIMIZE);
            return;
        }
        if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
        if (!Native.SetForegroundWindow(h))
        {
            Input.SendDummyKey();
            Native.SetForegroundWindow(h);
        }
    }

    public static void Close(IntPtr h) => Native.PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
}
