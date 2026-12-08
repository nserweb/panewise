using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Microsoft.Win32;
using Panewise.Core;

namespace Panewise;

/// <summary>Netwerk, volume en batterij voor de systeempictogrammen op de eigen taakbalk.</summary>
static class SystemStatus
{
    /// <summary>Lettertype met de pictogrammen van Windows 11; op Windows 10 het oudere MDL2-lettertype.</summary>
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public enum NetworkKind { None, Wired, Wireless }

    public static NetworkKind Network()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                    && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                    && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                    && n.GetIPProperties().GatewayAddresses.Count > 0)
                .ToList();
            if (up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)) return NetworkKind.Wireless;
            return up.Count > 0 ? NetworkKind.Wired : NetworkKind.None;
        }
        catch { return NetworkKind.None; }
    }

    /// <summary>Volume van 0 tot 1 en of het geluid uit staat; null als er geen geluidsapparaat is.</summary>
    public static (float Level, bool Muted)? Volume()
    {
        object? enumerator = null;
        IMMDevice? device = null;
        object? endpoint = null;
        try
        {
            enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!);
            if (((IMMDeviceEnumerator)enumerator!).GetDefaultAudioEndpoint(0, 1, out device) != 0 || device is null) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out endpoint) != 0 || endpoint is null) return null;
            var volume = (IAudioEndpointVolume)endpoint;
            volume.GetMasterVolumeLevelScalar(out float level);
            volume.GetMute(out bool muted);
            return (level, muted);
        }
        catch { return null; }
        finally
        {
            if (endpoint is not null) Marshal.ReleaseComObject(endpoint);
            if (device is not null) Marshal.ReleaseComObject(device);
            if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>Batterij in procenten en of hij oplaadt; null zonder batterij.</summary>
    public static (int Percent, bool Charging)? Battery()
    {
        var status = System.Windows.Forms.SystemInformation.PowerStatus;
        if (status.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
            || status.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.Unknown) return null;
        int percent = (int)Math.Round(Math.Clamp(status.BatteryLifePercent, 0, 1) * 100);
        return (percent, status.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
    }

    public static string NetworkGlyph(NetworkKind kind) => kind switch
    {
        NetworkKind.Wireless => "",
        NetworkKind.Wired => "",
        _ => "",
    };

    public static string VolumeGlyph((float Level, bool Muted)? v) => v switch
    {
        null => "",
        { Muted: true } => "",
        { Level: < 0.01f } => "",
        { Level: < 0.34f } => "",
        { Level: < 0.67f } => "",
        _ => "",
    };

    public static string BatteryGlyph(int percent, bool charging)
    {
        int step = Math.Clamp((int)Math.Round(percent / 10.0), 0, 10);
        if (charging) return step == 10 ? "" : ((char)(0xE85A + step)).ToString();
        return step == 10 ? "" : ((char)(0xE850 + step)).ToString();
    }

    // ---------------------------------------------------------------- thema en accentkleur

    /// <summary>De taakbalk volgt "Windows-modus" (licht of donker), niet de app-modus.</summary>
    public static bool TaskbarIsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch { return false; }
    }

    /// <summary>Accentkleur zoals de taakbalk hem gebruikt: donkerder in licht thema, lichter in donker thema.</summary>
    public static Color Accent(bool light)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (key?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
            {
                int i = light ? 4 : 1; // Dark1 of Light2
                return Color.FromRgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
            }
        }
        catch { }
        return light ? Color.FromRgb(0x00, 0x5F, 0xB8) : Color.FromRgb(0x4C, 0xC2, 0xFF);
    }

    // ---------------------------------------------------------------- doorschijnend

    /// <summary>Acrylic achtergrond (wazig, doorschijnend) zoals de taakbalk; false als het niet lukt.</summary>
    public static bool SetAcrylic(IntPtr hwnd, Color tint, bool enabled)
    {
        var accent = new AccentPolicy
        {
            AccentState = enabled ? 4 : 0, // ACCENT_ENABLE_ACRYLICBLURBEHIND
            GradientColor = (uint)(tint.A << 24 | tint.B << 16 | tint.G << 8 | tint.R),
        };
        int size = Marshal.SizeOf<AccentPolicy>();
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// <summary>Afgeronde hoeken van Windows 11 voor een eigen venster (zoals het voorbeeldvenster).</summary>
    public static void RoundCorners(IntPtr hwnd)
    {
        int round = 2;
        Native.DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AccentPolicy { public int AccentState, AccentFlags; public uint GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object endpoint);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float level, ref Guid context);
        int SetMasterVolumeLevelScalar(float level, ref Guid context);
        int GetMasterVolumeLevel(out float level);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        int GetChannelVolumeLevel(uint channel, out float level);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
