namespace Panewise.Core;

/// <summary>
/// Controls the Windows taskbar on the split screen: normal, auto-hide or fully hidden.
/// Everything that is changed is put back on exit. A small file remembers the original state,
/// so it also comes back on the next start after a crash.
/// </summary>
public sealed class ShellTaskbar
{
    const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    const int ABS_AUTOHIDE = 1;

    readonly string markerFile;
    string mode = ZoneLayout.TaskbarNormal;
    IntPtr hidden = IntPtr.Zero;

    public ShellTaskbar(string dataDirectory)
    {
        markerFile = Path.Combine(dataDirectory, "taskbar-original.txt");
        // Before 0.2 the file had a Dutch name and Dutch values ("automatisch", "normaal", "zichtbaarMaken").
        string oldMarker = Path.Combine(dataDirectory, "taakbalk-oorspronkelijk.txt");
        try { if (File.Exists(oldMarker) && !File.Exists(markerFile)) File.Move(oldMarker, markerFile); }
        catch (IOException) { }
    }

    const string OriginalAutoHide = "autoHide", OriginalNormal = "normal", OriginalShow = "show";

    public string Mode => mode;

    /// <summary>The taskbar on a monitor: the main monitor has Shell_TrayWnd, other monitors Shell_SecondaryTrayWnd.</summary>
    public static IntPtr FindOn(IntPtr monitor)
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            IntPtr h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                if (Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST) == monitor) return h;
        }
        return IntPtr.Zero;
    }

    public void Apply(string newMode, IntPtr monitor)
    {
        if (newMode == mode && (newMode != ZoneLayout.TaskbarHidden || hidden == FindOn(monitor))) return;
        Restore();
        mode = newMode;
        if (newMode == ZoneLayout.TaskbarAutoHide)
        {
            bool wasAutoHide = (GetState() & ABS_AUTOHIDE) != 0;
            if (!File.Exists(markerFile)) WriteMarker(wasAutoHide ? OriginalAutoHide : OriginalNormal);
            SetState(GetState() | ABS_AUTOHIDE);
            Log.Write("Windows taskbar: auto-hide.");
        }
        else if (newMode == ZoneLayout.TaskbarHidden)
        {
            hidden = FindOn(monitor);
            if (hidden != IntPtr.Zero)
            {
                if (!File.Exists(markerFile)) WriteMarker(OriginalShow);
                Native.ShowWindow(hidden, Native.SW_HIDE);
                Log.Write("Windows taskbar on the split screen hidden.");
            }
        }
    }

    /// <summary>Windows showed the taskbar again while it should be hidden.</summary>
    public void KeepHidden(IntPtr taskbar)
    {
        if (mode == ZoneLayout.TaskbarHidden && taskbar == hidden) Native.ShowWindow(hidden, Native.SW_HIDE);
    }

    /// <summary>Puts everything back as it was: taskbars visible and the original auto-hide state.</summary>
    public void Restore()
    {
        if (hidden != IntPtr.Zero)
        {
            Native.ShowWindow(hidden, Native.SW_SHOWNA);
            hidden = IntPtr.Zero;
        }
        if (File.Exists(markerFile))
        {
            string original = OriginalNormal;
            try { original = File.ReadAllText(markerFile).Trim(); } catch (IOException) { }
            int state = GetState();
            if (original is OriginalAutoHide or "automatisch") SetState(state | ABS_AUTOHIDE);
            else if (original is OriginalNormal or "normaal") SetState(state & ~ABS_AUTOHIDE);
            ShowAll();
            try { File.Delete(markerFile); } catch (IOException) { }
            Log.Write("Windows taskbar restored.");
        }
        mode = ZoneLayout.TaskbarNormal;
    }

    static void ShowAll()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            IntPtr h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                if (!Native.IsWindowVisible(h)) Native.ShowWindow(h, Native.SW_SHOWNA);
        }
    }

    void WriteMarker(string value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(markerFile)!);
            File.WriteAllText(markerFile, value);
        }
        catch (IOException) { }
    }

    static int GetState()
    {
        var data = new Native.APPBARDATA { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.APPBARDATA>() };
        return (int)Native.SHAppBarMessage(ABM_GETSTATE, ref data);
    }

    static void SetState(int state)
    {
        var data = new Native.APPBARDATA
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.APPBARDATA>(),
            hWnd = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null),
            lParam = new IntPtr(state),
        };
        Native.SHAppBarMessage(ABM_SETSTATE, ref data);
    }
}
