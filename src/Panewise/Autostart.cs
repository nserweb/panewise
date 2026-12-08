using System;
using System.Diagnostics;
using Microsoft.Win32;
using Panewise.Core;

namespace Panewise;

/// <summary>
/// Starten met Windows, alleen op verzoek van de gebruiker. Gewoon via de Run-sleutel van de huidige gebruiker.
/// Met beheerdersrechten via een geplande taak bij aanmelden ("hoogste bevoegdheden"), zodat Windows niet bij elke
/// aanmelding om toestemming vraagt.
/// </summary>
static class Autostart
{
    const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "Panewise";
    const string TaskName = "Panewise";

    static bool? taskCache;

    public static bool IsEnabled => RunKeyEnabled || TaskEnabled;

    static bool RunKeyEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static bool TaskEnabled => taskCache ??= Schtasks($"/Query /TN \"{TaskName}\"") == 0;

    /// <summary>Aan of uit. Met elevated: true wordt het een geplande taak (lukt alleen met beheerdersrechten).</summary>
    public static void Set(bool enabled, bool elevated, string? exePath = null)
    {
        exePath ??= Environment.ProcessPath;
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (enabled && elevated && Native.IsElevated)
        {
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            int result = Schtasks($"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\"\" /SC ONLOGON /RU \"{user}\" /RL HIGHEST /IT /F");
            taskCache = null;
            if (result != 0) throw new InvalidOperationException("schtasks " + result);
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }
        if (enabled) key.SetValue(ValueName, $"\"{exePath}\"");
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
        if (TaskEnabled && (Native.IsElevated || !enabled))
        {
            // Een taak met hoogste bevoegdheden kan alleen met beheerdersrechten worden verwijderd.
            Schtasks($"/Delete /TN \"{TaskName}\" /F");
            taskCache = null;
        }
    }

    static int Schtasks(string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is null) return -1;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode;
        }
        catch { return -1; }
    }
}
