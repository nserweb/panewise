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
    const string MutexName = @"Local\panewise-een-exemplaar";
    const string OpenSettingsEventName = @"Local\panewise-instellingen-openen";
    const string ExitEventName = @"Local\panewise-afsluiten";
    /// <summary>Bestaat zolang een exemplaar zichzelf opnieuw start (met of zonder beheerdersrechten); het nieuwe wacht dan.</summary>
    const string RestartEventName = @"Local\panewise-herstart";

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

    /// <summary>Instellingen zijn gewijzigd. De bron is het venster dat ze wijzigde, of null (bestand, menu, sneltoets).</summary>
    public event Action<AppSettings, object?>? SettingsChanged;
    /// <summary>Status gewijzigd (actief, gepauzeerd, ander scherm).</summary>
    public event Action? StateChanged;

    public string StatusLine => paused ? Text.Get("Status.Paused")
        : currentLayout.Active ? Text.Format("Status.Active", Settings.GetActiveLayout().Name, currentLayout.Monitor!.Bounds.Width, currentLayout.Monitor.Bounds.Height)
        : Text.Format("Status.Inactive", currentLayout.Status);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Installeren en verwijderen (Panewise-Setup-….exe, of Windows-instellingen › Apps).
        if (e.Args.Contains("--uninstall"))
        {
            Installer.Uninstall(quiet: e.Args.Contains("--quiet"));
            Shutdown();
            return;
        }
        if (Installer.IsSetup(e.Args))
        {
            var setup = new InstallerWindow();
            setup.Closed += (_, _) => Shutdown();
            setup.Show();
            return;
        }

        string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Panewise");
        bool exitRequest = e.Args.Contains("--afsluiten");
        // --instellingenmap <map>: voor testen met aparte instellingen, zonder de echte te raken.
        int dirArg = Array.IndexOf(e.Args, "--instellingenmap");
        settingsDirArg = dirArg >= 0 && dirArg + 1 < e.Args.Length ? e.Args[dirArg + 1] : null;

        singleInstance = NamedObjects.Mutex(MutexName, out ownsMutex);
        if (exitRequest)
        {
            // --afsluiten: een draaiend exemplaar netjes laten stoppen (taakbalk wordt hersteld).
            // Draait er niets (bijvoorbeeld na een crash), dan zelf de Windows-taakbalk terugzetten.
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
            // Het vorige exemplaar start ons opnieuw (bijvoorbeeld met beheerdersrechten): wachten tot het weg is.
            try { ownsMutex = singleInstance.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { ownsMutex = true; }
        }
        if (!ownsMutex)
        {
            // Draait al: vraag het andere exemplaar om de instellingen te openen.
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
        Log.Write($"Panewise {typeof(App).Assembly.GetName().Version} gestart{(Native.IsElevated ? " met beheerdersrechten" : "")}.");

        // Taakbalk eerst herstellen, voor het geval de vorige keer niet netjes werd afgesloten.
        shellTaskbar = new ShellTaskbar(dataDir);
        shellTaskbar.Restore();

        DispatcherUnhandledException += (_, args) => { Log.Write("Onverwachte fout: " + args.Exception); args.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Write("Onverwachte fout: " + args.ExceptionObject);
            try { shellTaskbar?.Restore(); } catch { }
        };

        System.Windows.Forms.Application.EnableVisualStyles();

        store = new SettingsStore(settingsDirArg);
        var settings = store.Load(out string? loadError);
        Text.SetLanguage(settings.Language);

        // Beheerdersmodus: zonder rechten gestart (bijvoorbeeld bij aanmelden), dan één keer opnieuw starten met rechten.
        if (settings.RunAsAdministrator && !Native.IsElevated && !e.Args.Contains("--zonder-rechten"))
        {
            if (Relaunch(elevated: true)) { ReleaseInstance(); Shutdown(); return; }
            Log.Write("Beheerdersrechten geweigerd; verder zonder.");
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
            Log.Write("Instellingen niet gelezen: " + loadError);
            tray.ShowWarning(loadError + " " + Text.Get("App.DefaultsUsed"));
        }
        if (settings.RunAsAdministrator && Native.IsElevated && Autostart.IsEnabled && !Autostart.TaskEnabled)
        {
            // Starten met Windows omzetten naar een taak met hoogste bevoegdheden, zodat er geen vraag komt bij aanmelden.
            try { Autostart.Set(true, elevated: true); }
            catch (Exception ex) { Log.Write("Geplande taak niet gemaakt: " + ex.Message); }
        }

        store.Changed += s => Dispatcher.BeginInvoke(() => Apply(s, save: false, source: null));
        store.Error += message =>
        {
            Log.Write("Instellingen niet overgenomen: " + message);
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
            }) { IsBackground = true, Name = "Tweede start" }.Start();
        }
        exitSignal = NamedObjects.Event(ExitEventName, false, out _);
        if (exitSignal is not null)
        {
            var signal = exitSignal;
            new Thread(() =>
            {
                try { if (signal.WaitOne()) Dispatcher.BeginInvoke(ExitApp); }
                catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "Afsluiten op verzoek" }.Start();
        }

        if (settings.FirstRunCompleted) StartEngine();
        else ShowSetup(firstRun: true);
    }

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
        if (engine is not null) Log.Write("Panewise afgesloten.");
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
        // Werkgebied gewijzigd (bijvoorbeeld de taakbalk automatisch verbergen) of licht/donker thema.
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
        // Taal gewijzigd in het bestand (niet in het venster zelf): het open instellingenvenster in de nieuwe taal.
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

    /// <summary>Nieuwe instellingen opslaan en direct toepassen.</summary>
    public void UpdateSettings(AppSettings s, object? source) => Apply(s, save: true, source);

    /// <summary>Na het kiezen van een andere taal: het instellingenvenster opnieuw openen op dezelfde pagina.</summary>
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

    // ---------------------------------------------------------------- beheerdersrechten

    /// <summary>
    /// Zet de beheerdersmodus aan of uit. Windows laat apps met beheerdersrechten (zoals Taakbeheer) alleen verplaatsen
    /// door een programma met dezelfde rechten. Panewise start daarvoor opnieuw. False als het niet lukte
    /// (bijvoorbeeld als de vraag van Windows werd geweigerd).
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
            // Terug naar gewoon starten met Windows; de geplande taak kan alleen nu (met rechten) weg.
            try { Autostart.Set(true, elevated: false); } catch (Exception ex) { Log.Write("Starten met Windows niet omgezet: " + ex.Message); }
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

    /// <summary>Start een nieuw exemplaar met of zonder beheerdersrechten; dat wacht tot dit exemplaar is afgesloten.</summary>
    bool Relaunch(bool elevated)
    {
        restartMarker ??= NamedObjects.Event(RestartEventName, true, out _);
        try
        {
            string path = Environment.ProcessPath!;
            if (elevated)
            {
                string args = settingsDirArg is null ? "" : $"--instellingenmap \"{settingsDirArg}\"";
                Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = true, Verb = "runas" });
            }
            else
            {
                // Via Verkenner start een programma weer met gewone rechten.
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
            }
            Log.Write(elevated ? "Opnieuw gestart met beheerdersrechten." : "Opnieuw gestart zonder beheerdersrechten.");
            return true;
        }
        catch (Win32Exception ex)
        {
            Log.Write("Opnieuw starten mislukt: " + ex.NativeErrorCode);
            restartMarker?.Dispose();
            restartMarker = null;
            return false;
        }
    }

    // ---------------------------------------------------------------- acties vanuit menu en vensters

    public void SetActiveLayout(string name, bool flash)
    {
        var s = Settings.Clone();
        s.ActiveLayout = name;
        Apply(s, save: true, source: null);
        if (flash) FlashActiveLayout();
    }

    public void FlashActiveLayout()
    {
        // Even wachten tot de engine de nieuwe indeling heeft berekend.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { timer.Stop(); ZoneFlash.Show(currentLayout, Settings.GetActiveLayout().Name); };
        timer.Start();
    }

    /// <summary>Laat een (nog niet actieve) indeling op het echte scherm zien.</summary>
    public void PreviewLayout(ZoneLayout layout, AppSettings s)
    {
        var all = Monitors.GetAll();
        var monitor = Monitors.Select(all, s.Monitor) ?? Monitors.Largest(all);
        if (monitor is null) return;
        var result = Panewise.Core.Geometry.Compute(EngineOptions.AreaFor(monitor, layout), layout, s.Gap, s.Margin, s.Taskbars.Height);
        ZoneFlash.Show(new EngineLayout(true, "voorbeeld", monitor, result.WindowRects, result, layout), layout.Name, 2.2);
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
        Log.Write(value ? "Gepauzeerd." : "Hervat.");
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
        if (exiting) return; // afgesloten terwijl de wizard openstond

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
