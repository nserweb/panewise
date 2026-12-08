using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Panewise.Core;

namespace Panewise;

public partial class App : Application
{
    const string MutexName = @"Local\panewise-single-instance";
    const string OpenSettingsEventName = @"Local\panewise-open-settings";
    public const string ExitEventName = @"Local\panewise-exit";
    /// <summary>Exists while an instance restarts itself (with or without administrator rights); the new one then waits.</summary>
    const string RestartEventName = @"Local\panewise-restart";

    Mutex? singleInstance;
    bool ownsMutex;
    EventWaitHandle? openSettingsSignal, exitSignal, restartMarker;
    SettingsStore? store;
    WindowEngine? engine;
    TrayIcon? tray;
    DividerOverlay? divider;
    ZoneTaskbarManager? taskbars;
    ShellTaskbar? shellTaskbar;
    SetupWindow? openSetup;
    SettingsWindow? openSettings;
    DispatcherTimer? reconfigureTimer, windowsTimer;
    EngineLayout currentLayout = EngineLayout.Inactive;
    string? settingsDirArg;
    bool paused, fullscreen, engineStarted, exiting, elevatedNoticeShown;

    public AppSettings Settings => store!.Current;
    public string SettingsFilePath => store!.FilePath;
    public bool Paused => paused;
    public EngineLayout CurrentLayout => currentLayout;

    /// <summary>Settings changed. The source is the window that changed them, or null (file, menu, shortcut).</summary>
    public event Action<AppSettings, object?>? SettingsChanged;
    /// <summary>State changed (active, paused, other monitor).</summary>
    public event Action? StateChanged;

    public string StatusLine => paused ? Text.Get("Status.Paused")
        : currentLayout.Active ? Text.Format("Status.Active", Settings.GetActiveLayout().Name, currentLayout.Monitor!.Bounds.Width, currentLayout.Monitor.Bounds.Height)
        : Text.Format("Status.Inactive", currentLayout.Status);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Install and uninstall (Panewise-Setup-….exe, or Windows Settings › Apps).
        if (e.Args.Contains("--uninstall"))
        {
            Installer.Uninstall(quiet: e.Args.Contains("--quiet"));
            Shutdown();
            return;
        }
        if (Installer.IsSetup(e.Args))
        {
            if (e.Args.Contains("--silent"))
            {
                Shutdown(Installer.InstallSilently());
                return;
            }
            var setup = new InstallerWindow();
            setup.Closed += (_, _) => Shutdown();
            setup.Show();
            return;
        }

        string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Panewise");
        // The Dutch names of the options from before 0.2 still work.
        bool exitRequest = HasOption(e.Args, "--quit", "--afsluiten");
        // --settings-dir <folder>: for testing with separate settings, without touching the real ones.
        int dirArg = Math.Max(Array.IndexOf(e.Args, "--settings-dir"), Array.IndexOf(e.Args, "--instellingenmap"));
        settingsDirArg = dirArg >= 0 && dirArg + 1 < e.Args.Length ? e.Args[dirArg + 1] : null;

        singleInstance = NamedObjects.Mutex(MutexName, out ownsMutex);
        if (exitRequest)
        {
            // --quit: ask a running instance to stop cleanly (the taskbar is restored).
            // If nothing is running (for example after a crash), restore the Windows taskbar ourselves.
            using (var signal = NamedObjects.Event(ExitEventName, false, out bool listening))
            {
                if (listening) signal?.Set();
                else if (ownsMutex) new ShellTaskbar(dataDir).Restore();
            }
            ReleaseInstance();
            Shutdown();
            return;
        }
        if (!ownsMutex && NamedObjects.Exists(RestartEventName) && singleInstance is not null)
        {
            // The previous instance is restarting us (for example with administrator rights): wait until it is gone.
            try { ownsMutex = singleInstance.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { ownsMutex = true; }
        }
        if (!ownsMutex)
        {
            // Already running: ask the other instance to open its settings.
            using (var signal = NamedObjects.Event(OpenSettingsEventName, false, out bool listening))
            {
                if (listening) signal?.Set();
                else MessageBox.Show(Text.Get("App.AlreadyRunning"), "Panewise", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            ReleaseInstance();
            Shutdown();
            return;
        }

        Log.Init(Path.Combine(dataDir, "logs"), "app");
        Log.Write($"Panewise {typeof(App).Assembly.GetName().Version} started{(Native.IsElevated ? " with administrator rights" : "")}.");

        // Restore the taskbar first, in case the previous run didn't exit cleanly.
        shellTaskbar = new ShellTaskbar(dataDir);
        shellTaskbar.Restore();

        DispatcherUnhandledException += (_, args) => { Log.Write("Unexpected error: " + args.Exception); args.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Write("Unexpected error: " + args.ExceptionObject);
            try { shellTaskbar?.Restore(); } catch { }
        };

        System.Windows.Forms.Application.EnableVisualStyles();

        store = new SettingsStore(settingsDirArg);
        var settings = store.Load(out string? loadError);
        Text.SetLanguage(settings.Language);

        // Administrator mode: started without rights (for example at sign-in), so restart once with rights.
        if (settings.RunAsAdministrator && !Native.IsElevated && !HasOption(e.Args, "--no-admin", "--zonder-rechten"))
        {
            if (Relaunch(elevated: true)) { ReleaseInstance(); Shutdown(); return; }
            Log.Write("Administrator rights declined; continuing without.");
        }

        divider = new DividerOverlay();
        taskbars = new ZoneTaskbarManager();
        engine = new WindowEngine();
        engine.LayoutChanged += layout => Dispatcher.BeginInvoke(() =>
        {
            currentLayout = layout;
            UpdateOverlays();
            tray?.Refresh();
            StateChanged?.Invoke();
        });
        engine.FullscreenChanged += fs => Dispatcher.BeginInvoke(() =>
        {
            fullscreen = fs;
            UpdateOverlays();
        });
        engine.LayoutHotkey += index => Dispatcher.BeginInvoke(() =>
        {
            if (index < Settings.Layouts.Count) SetActiveLayout(Settings.Layouts[index].Name, flash: true);
        });
        engine.ShellTaskbarShown += h => Dispatcher.BeginInvoke(() => shellTaskbar?.KeepHidden(h));
        engine.ElevatedWindowSkipped += name => Dispatcher.BeginInvoke(() =>
        {
            if (elevatedNoticeShown) return;
            elevatedNoticeShown = true;
            tray?.ShowInfo(Text.Format("App.ElevatedSkipped", name));
        });

        tray = new TrayIcon(this);
        if (loadError is not null)
        {
            Log.Write("Settings not read: " + loadError);
            tray.ShowWarning(loadError + " " + Text.Get("App.DefaultsUsed"));
        }
        if (settings.RunAsAdministrator && Native.IsElevated && Autostart.IsEnabled && !Autostart.TaskEnabled)
        {
            // Switch starting with Windows to a task with highest privileges, so there is no prompt at sign-in.
            try { Autostart.Set(true, elevated: true); }
            catch (Exception ex) { Log.Write("Scheduled task not created: " + ex.Message); }
        }

        store.Changed += s => Dispatcher.BeginInvoke(() => Apply(s, save: false, source: null));
        store.Error += message =>
        {
            Log.Write("Settings not applied: " + message);
            Dispatcher.BeginInvoke(() => tray?.ShowWarning(message));
        };
        store.Watch();

        reconfigureTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        reconfigureTimer.Tick += (_, _) =>
        {
            reconfigureTimer.Stop();
            if (engineStarted) engine.Reconfigure();
        };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        windowsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        windowsTimer.Tick += (_, _) =>
        {
            if (engine.TakeWindowsChanged() && taskbars.Any) taskbars.RefreshWindows();
        };
        windowsTimer.Start();

        openSettingsSignal = NamedObjects.Event(OpenSettingsEventName, false, out _);
        if (openSettingsSignal is not null)
        {
            var signal = openSettingsSignal;
            new Thread(() =>
            {
                try { while (signal.WaitOne()) Dispatcher.BeginInvoke(() => ShowSettings()); }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "Second start" }.Start();
        }
        exitSignal = NamedObjects.Event(ExitEventName, false, out _);
        if (exitSignal is not null)
        {
            var signal = exitSignal;
            new Thread(() =>
            {
                try { if (signal.WaitOne()) Dispatcher.BeginInvoke(ExitApp); }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "Quit on request" }.Start();
        }

        if (settings.FirstRunCompleted) StartEngine();
        else ShowSetup(firstRun: true);
    }

    static bool HasOption(string[] args, params string[] names) =>
        args.Any(a => names.Contains(a, StringComparer.OrdinalIgnoreCase));

    void ReleaseInstance()
    {
        if (singleInstance is null) return;
        if (ownsMutex) { try { singleInstance.ReleaseMutex(); } catch { } }
        singleInstance.Dispose();
        singleInstance = null;
        ownsMutex = false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        exiting = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        windowsTimer?.Stop();
        engine?.Stop();
        taskbars?.Dispose();
        shellTaskbar?.Restore();
        divider?.Dispose();
        tray?.Dispose();
        store?.Dispose();
        ReleaseInstance();
        if (engine is not null) Log.Write("Panewise closed.");
        base.OnExit(e);
    }

    void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => { reconfigureTimer?.Stop(); reconfigureTimer?.Start(); });

    void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) OnDisplaySettingsChanged(sender, e);
    }

    void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Work area changed (for example taskbar auto-hide) or light/dark theme.
        if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General) OnDisplaySettingsChanged(sender, e);
    }

    void StartEngine()
    {
        if (exiting) return;
        engine!.Start(EngineOptions.From(Settings, paused));
        engineStarted = true;
    }

    void Apply(AppSettings s, bool save, object? source)
    {
        if (save) store!.Save(s);
        bool languageChanged = Text.Language != ResolveLanguage(s.Language);
        if (languageChanged)
        {
            Text.SetLanguage(s.Language);
            RebuildTray();
            taskbars?.Rebuild();
        }
        if (engineStarted) engine!.Apply(EngineOptions.From(s, paused));
        UpdateOverlays();
        tray?.Refresh();
        SettingsChanged?.Invoke(s, source);
        StateChanged?.Invoke();
        // Language changed in the file (not in the window itself): reopen the settings window in the new language.
        if (languageChanged && openSettings is { } window && !ReferenceEquals(source, window))
            Dispatcher.BeginInvoke(() => { if (openSettings == window) ReopenSettingsForLanguage(window); });
    }

    static string ResolveLanguage(string? choice)
    {
        string before = Text.Language;
        Text.SetLanguage(choice);
        string resolved = Text.Language;
        Text.SetLanguage(before);
        return resolved;
    }

    void RebuildTray()
    {
        tray?.Dispose();
        tray = new TrayIcon(this);
    }

    /// <summary>Save new settings and apply them immediately.</summary>
    public void UpdateSettings(AppSettings s, object? source) => Apply(s, save: true, source);

    /// <summary>After choosing another language: reopen the settings window on the same page.</summary>
    public void ReopenSettingsForLanguage(SettingsWindow window)
    {
        string page = window.CurrentPage;
        var bounds = new Rect(window.Left, window.Top, window.Width, window.Height);
        window.Close();
        ShowSettings(page);
        if (openSettings is not null)
        {
            openSettings.WindowStartupLocation = WindowStartupLocation.Manual;
            openSettings.Left = bounds.Left;
            openSettings.Top = bounds.Top;
            openSettings.Width = bounds.Width;
            openSettings.Height = bounds.Height;
        }
    }

    void UpdateOverlays()
    {
        var s = Settings;
        bool active = currentLayout.Active && engineStarted;
        bool hideForFullscreen = fullscreen && s.Divider.HideForFullscreen;
        var d = s.Divider;
        bool lines = d.Enabled && active && !hideForFullscreen;
        divider!.Update(lines ? Panewise.Core.Geometry.DividerRects(currentLayout.Result.Splits, d.Thickness) : [], d.Color, (byte)Math.Round(d.Opacity * 2.55));
        taskbars!.Update(currentLayout, s.Taskbars, active && !hideForFullscreen);

        if (active && currentLayout.Layout is { } layout) shellTaskbar!.Apply(layout.WindowsTaskbar, currentLayout.Monitor!.Handle);
        else shellTaskbar!.Restore();
    }

    // ---------------------------------------------------------------- administrator rights

    /// <summary>
    /// Turns administrator mode on or off. Windows only lets a program with the same rights move apps with administrator
    /// rights (such as Task Manager), so Panewise restarts. False if that failed
    /// (for example when the Windows prompt was declined).
    /// </summary>
    public bool SetRunAsAdministrator(bool enabled)
    {
        if (Settings.RunAsAdministrator == enabled && Native.IsElevated == enabled) return true;
        var s = Settings.Clone();
        s.RunAsAdministrator = enabled;
        store!.Save(s);
        bool autostart = Autostart.IsEnabled;

        if (enabled == Native.IsElevated)
        {
            Apply(s, save: false, source: null);
            return true;
        }
        if (!enabled && autostart)
        {
            // Back to a normal start with Windows; the scheduled task can only be removed now (with rights).
            try { Autostart.Set(true, elevated: false); } catch (Exception ex) { Log.Write("Start with Windows not switched: " + ex.Message); }
        }
        if (!Relaunch(enabled))
        {
            var back = Settings.Clone();
            back.RunAsAdministrator = !enabled;
            store.Save(back);
            return false;
        }
        ExitApp();
        return true;
    }

    /// <summary>Starts a new instance with or without administrator rights; it waits until this instance has exited.</summary>
    bool Relaunch(bool elevated)
    {
        restartMarker ??= NamedObjects.Event(RestartEventName, true, out _);
        try
        {
            string path = Environment.ProcessPath!;
            if (elevated)
            {
                string args = settingsDirArg is null ? "" : $"--settings-dir \"{settingsDirArg}\"";
                Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = true, Verb = "runas" });
            }
            else
            {
                // Started through Explorer, a program runs with normal rights again.
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
            }
            Log.Write(elevated ? "Restarted with administrator rights." : "Restarted without administrator rights.");
            return true;
        }
        catch (Win32Exception ex)
        {
            Log.Write("Restart failed: " + ex.NativeErrorCode);
            restartMarker?.Dispose();
            restartMarker = null;
            return false;
        }
    }

    // ---------------------------------------------------------------- actions from the menu and windows

    public void SetActiveLayout(string name, bool flash)
    {
        var s = Settings.Clone();
        s.ActiveLayout = name;
        Apply(s, save: true, source: null);
        if (flash) FlashActiveLayout();
    }

    public void FlashActiveLayout()
    {
        // Wait a moment until the engine has computed the new layout.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { timer.Stop(); ZoneFlash.Show(currentLayout, Settings.GetActiveLayout().Name); };
        timer.Start();
    }

    /// <summary>Shows a (not yet active) layout on the real screen.</summary>
    public void PreviewLayout(ZoneLayout layout, AppSettings s)
    {
        var all = Monitors.GetAll();
        var monitor = Monitors.Select(all, s.Monitor) ?? Monitors.Largest(all);
        if (monitor is null) return;
        var result = Panewise.Core.Geometry.Compute(EngineOptions.AreaFor(monitor, layout), layout, s.Gap, s.Margin, s.Taskbars.Height);
        ZoneFlash.Show(new EngineLayout(true, "preview", monitor, result.WindowRects, result, layout), layout.Name, 2.2);
    }

    public void SetDivider(bool enabled)
    {
        var s = Settings.Clone();
        s.Divider.Enabled = enabled;
        Apply(s, save: true, source: null);
    }

    public void SetPaused(bool value)
    {
        if (paused == value) return;
        paused = value;
        Log.Write(value ? "Paused." : "Resumed.");
        if (engineStarted) engine!.Apply(EngineOptions.From(Settings, paused));
        tray?.Refresh();
        StateChanged?.Invoke();
    }

    public void ShowSettings(string? page = null)
    {
        if (openSetup is not null) { openSetup.Activate(); return; }
        if (openSettings is null)
        {
            openSettings = new SettingsWindow(this);
            var window = openSettings;
            window.Closed += (_, _) => { if (openSettings == window) openSettings = null; };
            window.Show();
        }
        if (page is not null) openSettings.ShowPage(page);
        if (openSettings.WindowState == WindowState.Minimized) openSettings.WindowState = WindowState.Normal;
        openSettings.Activate();
    }

    public void ShowSetup(bool firstRun)
    {
        if (openSetup is not null)
        {
            openSetup.Activate();
            return;
        }
        var monitors = Monitors.GetAll();
        var window = new SetupWindow(monitors, Settings.Monitor, Settings.Layouts, Settings.GetActiveLayout().Name);
        if (openSettings is not null) window.Owner = openSettings;
        openSetup = window;
        try { window.ShowDialog(); }
        finally { openSetup = null; }
        if (exiting) return; // quit while the wizard was open

        var result = window.Result;
        var s = Settings.Clone();
        if (result is not null)
        {
            s.Monitor = Choice(result.Monitor);
            s.ActiveLayout = result.LayoutName;
        }
        else if (firstRun && Monitors.Largest(monitors) is { } largest)
        {
            s.Monitor = Choice(largest);
        }

        if (result is not null || firstRun)
        {
            s.FirstRunCompleted = true;
            store!.Save(s);
        }
        if (!engineStarted) StartEngine();
        Apply(Settings, save: false, source: null);
        if (firstRun && result is null) tray?.ShowInfo(Text.Get("App.FirstRunDefault"));
        if (result?.OpenSettings == true) ShowSettings("PageLayouts");
    }

    static MonitorChoice Choice(MonitorDescriptor m) =>
        new() { Device = m.DeviceName, Width = m.Bounds.Width, Height = m.Bounds.Height };

    public void OpenSettingsFile()
    {
        if (!File.Exists(store!.FilePath)) store.Save(Settings);
        try
        {
            Process.Start(new ProcessStartInfo(store.FilePath) { UseShellExecute = true });
        }
        catch (Exception)
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{store.FilePath}\"") { UseShellExecute = true });
        }
    }

    public void OpenLogFolder()
    {
        if (Log.Directory is not null)
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Log.Directory}\"") { UseShellExecute = true });
    }

    public void ToggleAutostart()
    {
        try
        {
            Autostart.Set(!Autostart.IsEnabled, elevated: Settings.RunAsAdministrator);
        }
        catch (Exception ex)
        {
            tray?.ShowWarning(Text.Format("App.AutostartFailed", ex.Message));
        }
        tray?.Refresh();
        StateChanged?.Invoke();
    }

    public void ExitApp()
    {
        exiting = true;
        Shutdown();
    }
}

public sealed record SetupResult(MonitorDescriptor Monitor, string LayoutName, bool OpenSettings);
