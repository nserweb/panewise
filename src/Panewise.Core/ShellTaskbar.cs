namespace Panewise.Core;

/// <summary>
/// Regelt de Windows-taakbalk op het verdeelde scherm: normaal, automatisch verbergen of helemaal verbergen.
/// Alles wat wordt aangepast, wordt bij afsluiten teruggezet. Een klein bestand onthoudt de oorspronkelijke stand,
/// zodat die ook na een crash bij de volgende start terugkomt.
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
        markerFile = Path.Combine(dataDirectory, "taakbalk-oorspronkelijk.txt");
    }

    public string Mode => mode;

    /// <summary>De taakbalk op een scherm: het hoofdscherm heeft Shell_TrayWnd, andere schermen Shell_SecondaryTrayWnd.</summary>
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
            if (!File.Exists(markerFile)) WriteMarker(wasAutoHide ? "automatisch" : "normaal");
            SetState(GetState() | ABS_AUTOHIDE);
            Log.Write("Windows-taakbalk: automatisch verbergen.");
        }
        else if (newMode == ZoneLayout.TaskbarHidden)
        {
            hidden = FindOn(monitor);
            if (hidden != IntPtr.Zero)
            {
                if (!File.Exists(markerFile)) WriteMarker("zichtbaarMaken");
                Native.ShowWindow(hidden, Native.SW_HIDE);
                Log.Write("Windows-taakbalk op het verdeelde scherm verborgen.");
            }
        }
    }

    /// <summary>Windows maakte de taakbalk weer zichtbaar terwijl hij verborgen hoort te zijn.</summary>
    public void KeepHidden(IntPtr taskbar)
    {
        if (mode == ZoneLayout.TaskbarHidden && taskbar == hidden) Native.ShowWindow(hidden, Native.SW_HIDE);
    }

    /// <summary>Zet alles terug zoals het was: taakbalken zichtbaar en de oorspronkelijke stand van automatisch verbergen.</summary>
    public void Restore()
    {
        if (hidden != IntPtr.Zero)
        {
            Native.ShowWindow(hidden, Native.SW_SHOWNA);
            hidden = IntPtr.Zero;
        }
        if (File.Exists(markerFile))
        {
            string original = "normaal";
            try { original = File.ReadAllText(markerFile).Trim(); } catch (IOException) { }
            int state = GetState();
            if (original == "automatisch") SetState(state | ABS_AUTOHIDE);
            else if (original == "normaal") SetState(state & ~ABS_AUTOHIDE);
            ShowAll();
            try { File.Delete(markerFile); } catch (IOException) { }
            Log.Write("Windows-taakbalk teruggezet.");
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
