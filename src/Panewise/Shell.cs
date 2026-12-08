using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Panewise.Core;

namespace Panewise;

/// <summary>Een app op de taakbalk: een vastgemaakte snelkoppeling en/of de vensters die erbij horen.</summary>
sealed record AppIdentity(string Key, string? AppId, string? ExePath)
{
    public static string KeyOf(string? appId, string? exePath) =>
        !string.IsNullOrEmpty(appId) ? "id:" + appId.ToLowerInvariant()
        : !string.IsNullOrEmpty(exePath) ? "exe:" + exePath.ToLowerInvariant()
        : "";
}

/// <summary>Een vastgemaakte app van de Windows-taakbalk.</summary>
sealed record PinnedApp(string LinkPath, string Name, AppIdentity Identity);

/// <summary>
/// Hulpfuncties rond de Windows-shell: welke app bij een venster hoort (zodat vensters gegroepeerd worden zoals op de
/// Windows-taakbalk), iconen in hoge kwaliteit, de vastgemaakte apps en apps starten.
/// </summary>
static class Shell
{
    static readonly Dictionary<IntPtr, (uint Pid, AppIdentity Identity)> identities = new();
    static readonly Dictionary<string, ImageSource?> images = new(StringComparer.OrdinalIgnoreCase);
    static List<PinnedApp>? pinned;
    static DateTime pinnedRead;

    // ---------------------------------------------------------------- welke app

    public static AppIdentity IdentityOf(IntPtr hwnd)
    {
        uint pid = Native.ProcessId(hwnd);
        if (identities.TryGetValue(hwnd, out var cached) && cached.Pid == pid) return cached.Identity;
        string? appId = WindowAppId(hwnd) ?? ProcessAppId(pid);
        string? exe = ExePath(pid);
        var identity = new AppIdentity(AppIdentity.KeyOf(appId, exe), appId, exe);
        identities[hwnd] = (pid, identity);
        return identity;
    }

    public static void Prune(ICollection<IntPtr> alive)
    {
        foreach (var h in identities.Keys.Where(h => !alive.Contains(h)).ToList()) identities.Remove(h);
    }

    static string? WindowAppId(IntPtr hwnd)
    {
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store is null) return null;
            try { return ReadString(store, AppUserModelId); }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { return null; }
    }

    /// <summary>Het app-ID van een verpakte app (Microsoft Store), als het venster er zelf geen heeft.</summary>
    static string? ProcessAppId(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            int size = 512;
            var sb = new StringBuilder(size);
            return GetApplicationUserModelId(h, ref size, sb) == 0 && sb.Length > 0 ? sb.ToString() : null;
        }
        catch { return null; }
        finally { CloseHandle(h); }
    }

    public static string? ExePath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>De naam van een app zoals Windows hem toont: van de snelkoppeling of uit het programma.</summary>
    public static string AppName(AppIdentity identity, PinnedApp? pin, string? fallback)
    {
        if (pin is not null) return pin.Name;
        if (identity.ExePath is { } exe && !exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!names.TryGetValue(exe, out var name))
            {
                try { name = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { }
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exe);
                names[exe] = name!;
            }
            return name!;
        }
        return fallback ?? identity.AppId ?? "";
    }

    // ---------------------------------------------------------------- vastgemaakte apps

    /// <summary>De apps die op de Windows-taakbalk zijn vastgemaakt, in dezelfde volgorde.</summary>
    public static IReadOnlyList<PinnedApp> PinnedApps()
    {
        if (pinned is not null && DateTime.UtcNow - pinnedRead < TimeSpan.FromSeconds(30)) return pinned;
        pinnedRead = DateTime.UtcNow;
        var list = new List<PinnedApp>();
        try
        {
            var names = FavoriteNames();
            if (names is null)
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                names = Directory.Exists(folder)
                    ? Directory.GetFiles(folder, "*.lnk").OrderBy(File.GetCreationTimeUtc).Select(f => (f, Path.GetFileNameWithoutExtension(f))).ToList()
                    : [];
            }
            foreach (var (parsing, display) in names)
            {
                if (parsing.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(parsing)) continue;
                    var (appId, target) = LinkInfo(parsing);
                    string? exe = target is not null && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? target : null;
                    if (appId is null && target is not null && target.Contains('!') && !File.Exists(target)) appId = target;
                    list.Add(new PinnedApp(parsing, Path.GetFileNameWithoutExtension(parsing), new AppIdentity(AppIdentity.KeyOf(appId, exe), appId, exe)));
                }
                else if (parsing.Contains('!') && !parsing.Contains('\\'))
                {
                    // Een app uit de Microsoft Store (of een andere verpakte app): vastgemaakt met zijn app-ID.
                    list.Add(new PinnedApp(@"shell:AppsFolder\" + parsing, display, new AppIdentity(AppIdentity.KeyOf(parsing, null), parsing, null)));
                }
                else if (parsing.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(parsing))
                {
                    list.Add(new PinnedApp(parsing, display, new AppIdentity(AppIdentity.KeyOf(null, parsing), null, parsing)));
                }
            }
        }
        catch (Exception ex) { Log.Write("Vastgemaakte apps niet gelezen: " + ex.GetType().Name); }
        pinned = list;
        return list;
    }

    /// <summary>
    /// De vastgemaakte apps in de volgorde van de Windows-taakbalk. Verkenner bewaart ze in het register (Taskband,
    /// "Favorites"): een versiebyte, dan per app de lengte (4 bytes), een shell-ID-lijst en een scheidingsbyte, tot 0xFF.
    /// Daaruit komt per app de snelkoppeling of, voor apps uit de Store, het app-ID. Null als het niet te lezen is.
    /// </summary>
    static List<(string Parsing, string Display)>? FavoriteNames()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
        if (key?.GetValue("Favorites") is not byte[] data || data.Length < 6) return null;
        var list = new List<(string, string)>();
        int pos = 1;
        while (pos + 4 <= data.Length && data[pos] != 0xFF)
        {
            int length = BitConverter.ToInt32(data, pos);
            if (length < 2 || pos + 4 + length > data.Length) return list.Count > 0 ? list : null;
            IntPtr pidl = Marshal.AllocCoTaskMem(length + 2);
            try
            {
                Marshal.Copy(data, pos + 4, pidl, length);
                Marshal.WriteInt16(pidl, length, 0);
                string? parsing = NameOf(pidl, SIGDN_DESKTOPABSOLUTEPARSING);
                if (!string.IsNullOrEmpty(parsing)) list.Add((parsing, NameOf(pidl, SIGDN_NORMALDISPLAY) ?? parsing));
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
            pos += 4 + length + 1;
        }
        return list;
    }

    const uint SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;

    static string? NameOf(IntPtr pidl, uint kind)
    {
        if (SHGetNameFromIDList(pidl, kind, out IntPtr name) != 0 || name == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(name); }
        finally { Marshal.FreeCoTaskMem(name); }
    }

    static (string? AppId, string? Target) LinkInfo(string path)
    {
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref iid, out var store) != 0 || store is null) return (null, null);
            try { return (ReadString(store, AppUserModelId), ReadString(store, LinkTarget)); }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { return (null, null); }
    }

    // ---------------------------------------------------------------- starten

    public static void Launch(PinnedApp app) => Start(app.LinkPath);

    /// <summary>Een nieuw exemplaar van een app, zoals middelklik op de Windows-taakbalk.</summary>
    public static void LaunchNew(AppIdentity identity, PinnedApp? pin)
    {
        if (pin is not null) Start(pin.LinkPath);
        else if (identity.ExePath is { } exe && !exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) Start(exe);
        else if (identity.AppId is { } id) Start(@"shell:AppsFolder\" + id);
    }

    public static bool CanLaunch(AppIdentity identity, PinnedApp? pin) => pin is not null || identity.ExePath is not null || identity.AppId is not null;

    static void Start(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("Starten mislukt: " + ex.GetType().Name); }
    }

    // ---------------------------------------------------------------- iconen

    /// <summary>Icoon van een app in hoge kwaliteit (voor 24 punten op een scherm met schaal tot 200%).</summary>
    public static ImageSource? AppImage(AppIdentity identity, PinnedApp? pin, IntPtr window)
    {
        string cacheKey = pin?.LinkPath ?? identity.Key;
        if (cacheKey.Length > 0 && images.TryGetValue(cacheKey, out var cached)) return cached;
        ImageSource? image = null;
        if (pin is not null) image = ShellImage(pin.LinkPath, 48);
        if (image is null && identity.AppId is { } id && (identity.ExePath is null || identity.ExePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)))
            image = ShellImage(@"shell:AppsFolder\" + id, 48);
        if (image is null && identity.ExePath is { } exe) image = ShellImage(exe, 48);
        if (image is null && identity.AppId is { } id2) image = ShellImage(@"shell:AppsFolder\" + id2, 48);
        if (image is null && window != IntPtr.Zero) image = WindowIcon(window);
        if (cacheKey.Length > 0 && image is not null) images[cacheKey] = image;
        return image;
    }

    public static ImageSource? ShellImage(string parsingName, int size)
    {
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory) != 0 || factory is null) return null;
            try
            {
                if (factory.GetImage(new SIZE { cx = size, cy = size }, 0x4 /* SIIGBF_ICONONLY */, out IntPtr bitmap) != 0 || bitmap == IntPtr.Zero) return null;
                try { return FromDib(bitmap); }
                finally { DeleteObject(bitmap); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch { return null; }
    }

    /// <summary>Zet een 32-bits bitmap met alfakanaal om, zonder de zwarte randen van CreateBitmapSourceFromHBitmap.</summary>
    static BitmapSource? FromDib(IntPtr hbitmap)
    {
        var dib = new DIBSECTION();
        int got = GetObject(hbitmap, Marshal.SizeOf<DIBSECTION>(), ref dib);
        if (got != Marshal.SizeOf<DIBSECTION>() || dib.dsBm.bmBitsPixel != 32 || dib.dsBm.bmBits == IntPtr.Zero)
        {
            var fallback = Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            fallback.Freeze();
            return fallback;
        }
        int width = dib.dsBm.bmWidth, height = dib.dsBm.bmHeight, stride = dib.dsBm.bmWidthBytes;
        var pixels = new byte[stride * height];
        Marshal.Copy(dib.dsBm.bmBits, pixels, 0, pixels.Length);
        if (dib.dsBmih.biHeight > 0)
        {
            // Van onder naar boven opgeslagen: rijen omdraaien.
            var flipped = new byte[pixels.Length];
            for (int y = 0; y < height; y++) Buffer.BlockCopy(pixels, y * stride, flipped, (height - 1 - y) * stride, stride);
            pixels = flipped;
        }
        bool anyAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { anyAlpha = true; break; }
        var source = BitmapSource.Create(width, height, 96, 96, anyAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, stride);
        source.Freeze();
        return source;
    }

    public static ImageSource? WindowIcon(IntPtr h)
    {
        IntPtr icon = IntPtr.Zero;
        foreach (int type in new[] { 1, 2, 0 }) // ICON_BIG, ICON_SMALL2, ICON_SMALL
        {
            if (Native.SendMessageTimeout(h, 0x007F, new IntPtr(type), IntPtr.Zero, 2, 60, out icon) != IntPtr.Zero && icon != IntPtr.Zero) break;
            icon = IntPtr.Zero;
        }
        if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, -14);
        if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, -34);
        if (icon == IntPtr.Zero) return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- interop

    static PROPERTYKEY AppUserModelId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    static PROPERTYKEY LinkTarget = new(new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);

    static string? ReadString(IPropertyStore store, PROPERTYKEY key)
    {
        if (store.GetValue(ref key, out var value) != 0) return null;
        try
        {
            if (value.vt == 31 && value.p != IntPtr.Zero) // VT_LPWSTR
            {
                string s = Marshal.PtrToStringUni(value.p) ?? "";
                return s.Length == 0 ? null : s;
            }
            return null;
        }
        finally { PropVariantClear(ref value); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPERTYKEY(Guid fmtid, uint pid)
    {
        public Guid fmtid = fmtid;
        public uint pid = pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT
    {
        public ushort vt;
        ushort r1, r2, r3;
        public IntPtr p;
        IntPtr p2;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        [PreserveSig] int Commit();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant; }

    [StructLayout(LayoutKind.Sequential)]
    struct DIBSECTION { public BITMAP dsBm; public BITMAPINFOHEADER dsBmih; public uint b1, b2, b3; public IntPtr dshSection; public uint dsOffset; }

    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindCtx, int flags, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bindCtx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdn, out IntPtr name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder appId);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT value);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr obj, int size, ref DIBSECTION dib);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
}
