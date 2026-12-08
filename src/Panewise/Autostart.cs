using System;
using System.Diagnostics;
using Microsoft.Win32;
using Panewise.Core;

namespace Panewise;

/// <summary>
/// Starting with Windows, only when the user asks for it. Normally through the current user's Run key.
/// With administrator rights through a scheduled task at sign-in ("highest privileges"), so Windows doesn't ask
/// for permission at every sign-in.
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

    /// <summary>On or off. With elevated: true it becomes a scheduled task (only works with administrator rights).</summary>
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
            // A task with highest privileges can only be removed with administrator rights.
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
