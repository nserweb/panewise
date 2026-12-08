using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Panewise.Core;

namespace Panewise;

/// <summary>
/// Install and uninstall without a separate installer: the published Panewise-Setup-….exe is the app itself.
/// Started under a name containing "setup" (or with --install), it shows the installer window; it copies itself to
/// %LocalAppData%\Programs\Panewise, creates shortcuts and registers with Windows under Apps (for this user
/// only, so without administrator rights). Uninstalling goes through Windows Settings › Apps (--uninstall).
/// </summary>
static class Installer
{
    public const string Publisher = "nserweb";
    public const string Website = "https://nserweb.github.io/panewise/";
    public const string Repository = "https://github.com/nserweb/panewise";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Panewise";

    public static string DisplayVersion =>
        typeof(Installer).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "?";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Panewise");

    public static string InstalledExe => Path.Combine(InstallDir, "Panewise.exe");

    static string StartMenuLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Panewise.lnk");

    static string DesktopLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Panewise.lnk");

    /// <summary>Started as the installer: with --install, or with "setup" in the file name.</summary>
    public static bool IsSetup(string[] args)
    {
        if (args.Contains("--install")) return true;
        string name = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
        return name.Contains("setup", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(Path.GetFullPath(Environment.ProcessPath ?? ""), InstalledExe, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The installed version, or null if Panewise isn't installed.</summary>
    public static string? InstalledVersion()
    {
        if (!File.Exists(InstalledExe)) return null;
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        return key?.GetValue("DisplayVersion") as string ?? "?";
    }

    public static bool HasDesktopLink => File.Exists(DesktopLink);

    // ---------------------------------------------------------------- install

    /// <summary>Installs or updates. Returns whether a running Panewise was stopped for it.</summary>
    public static bool Install(bool autostart, bool desktopShortcut)
    {
        string source = Environment.ProcessPath ?? throw new InvalidOperationException("ProcessPath");
        bool wasRunning = StopRunning();
        Directory.CreateDirectory(InstallDir);
        CopyWithRetry(source, InstalledExe);

        CreateShortcut(StartMenuLink, InstalledExe);
        if (desktopShortcut) CreateShortcut(DesktopLink, InstalledExe);
        else TryDelete(DesktopLink);

        RemoveLegacy();
        if (autostart)
        {
            // If Panewise already ran with administrator rights through a scheduled task, keep that.
            if (!Autostart.TaskEnabled) Autostart.Set(true, elevated: false, exePath: InstalledExe);
        }
        else Autostart.Set(false, elevated: false);

        Register(new FileInfo(InstalledExe).Length);
        Log.Write($"Panewise {DisplayVersion} installed.");
        return wasRunning;
    }

    /// <summary>
    /// Installs without a window (--install --silent, as package managers such as winget do). An update keeps the
    /// choices of the existing installation and restarts Panewise if it was running; a new installation starts with
    /// Windows and gets no desktop shortcut. Returns the exit code.
    /// </summary>
    public static int InstallSilently()
    {
        try
        {
            bool existing = InstalledVersion() is not null;
            bool autostart = !existing || Autostart.IsEnabled;
            bool desktop = existing && HasDesktopLink;
            if (Install(autostart, desktop)) LaunchInstalled();
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("Silent install failed: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    /// <summary>Starts the installed app (as a normal user).</summary>
    public static void LaunchInstalled()
    {
        try { Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir }); }
        catch (Exception ex) { Log.Write("Starting after install failed: " + ex.GetType().Name); }
    }

    static void Register(long size)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "Panewise");
        key.SetValue("DisplayVersion", DisplayVersion);
        key.SetValue("Publisher", Publisher);
        key.SetValue("DisplayIcon", $"\"{InstalledExe}\",0");
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{InstalledExe}\" --uninstall --quiet");
        key.SetValue("URLInfoAbout", Website);
        key.SetValue("HelpLink", Repository);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    /// <summary>Leftovers of the version that was still called "Monitor Optimizer".</summary>
    static void RemoveLegacy()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            run?.DeleteValue("MonitorOptimizer", throwOnMissingValue: false);
        }
        catch { }
    }

    static void CopyWithRetry(string source, string target)
    {
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Copy(source, target, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 20) { Thread.Sleep(250); }
            catch (UnauthorizedAccessException) when (attempt < 20) { Thread.Sleep(250); }
        }
    }

    static void CreateShortcut(string path, string target)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic link = shell.CreateShortcut(path);
            link.TargetPath = target;
            link.WorkingDirectory = Path.GetDirectoryName(target);
            link.IconLocation = target + ",0";
            link.Description = Text.Get("Install.Tagline");
            link.Save();
        }
        catch (Exception ex) { Log.Write("Creating shortcut failed: " + ex.GetType().Name); }
    }

    /// <summary>
    /// Asks a running Panewise (or the older Monitor Optimizer) to stop cleanly, so the Windows taskbar is
    /// restored and the file is released. Throws a message if that fails. Returns whether anything was running.
    /// </summary>
    static bool StopRunning()
    {
        int self = Environment.ProcessId;
        bool Running() => Process.GetProcessesByName("Panewise").Concat(Process.GetProcessesByName("MonitorOptimizer")).Any(p => p.Id != self);
        if (!Running()) return false;
        NamedObjects.Signal(App.ExitEventName);
        // Versions before 0.2, including the one still called "Monitor Optimizer".
        NamedObjects.Signal(@"Local\panewise-afsluiten");
        NamedObjects.Signal(@"Local\monitoroptimizer-afsluiten");
        var sw = Stopwatch.StartNew();
        while (Running() && sw.ElapsedMilliseconds < 10000) Thread.Sleep(200);
        if (Running()) throw new InvalidOperationException(Text.Get("Install.StillRunning"));
        return true;
    }

    // ---------------------------------------------------------------- uninstall

    public static void Uninstall(bool quiet)
    {
        string title = Text.Get("Uninstall.Title");
        if (!quiet && MessageBox.Show(Text.Get("Uninstall.Confirm"), title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        bool removeSettings = !quiet
            && MessageBox.Show(Text.Get("Uninstall.Settings"), title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        try { StopRunning(); }
        catch (InvalidOperationException ex)
        {
            if (!quiet) MessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try { Autostart.Set(false, elevated: false); } catch { }
        RemoveLegacy();
        TryDelete(StartMenuLink);
        TryDelete(DesktopLink);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch { }
        if (removeSettings)
        {
            TryDeleteDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Panewise"));
            TryDeleteDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Panewise"));
        }

        if (!quiet) MessageBox.Show(Text.Get("Uninstall.Done"), title, MessageBoxButton.OK, MessageBoxImage.Information);

        // The folder with this program can only go once it has exited: a hidden command prompt does that a moment later.
        string dir = InstallDir;
        if (Directory.Exists(dir))
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{dir}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath(),
                });
            }
            catch { }
        }
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
