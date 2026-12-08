using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Panewise.Core;

namespace Panewise;

/// <summary>Een knop op de taakbalk: een app met zijn vensters, of (met titels) één venster.</summary>
sealed class BarItem
{
    public required string Key { get; init; }
    public required AppIdentity Identity { get; init; }
    public PinnedApp? Pin { get; init; }
    public List<TaskWindow> Windows { get; } = [];
    public bool Running => Windows.Count > 0;
    public bool Active => Windows.Any(w => w.IsForeground);
    public string Name => Windows.Count == 1 ? Windows[0].Title : Shell.AppName(Identity, Pin, Windows.FirstOrDefault()?.Title);
}

/// <summary>Wat de systeempictogrammen laten zien; één keer opgehaald voor alle taakbalken.</summary>
sealed record StatusInfo(SystemStatus.NetworkKind Network, (float Level, bool Muted)? Volume, (int Percent, bool Charging)? Battery);

/// <summary>
/// De inhoud van een eigen taakbalk. In de stijl "Windows 11" zoals de echte taakbalk: startknop, zoeken,
/// taakweergave, vastgemaakte apps en vensters gegroepeerd per app, systeempictogrammen, klok en de knop voor het
/// bureaublad. In de stijl "Compact" een smalle balk met titels. Alle onderdelen zijn los aan of uit te zetten.
/// Wordt ook gebruikt als voorbeeld in het instellingenvenster.
/// </summary>
sealed class TaskbarView : Border
{
    readonly bool preview;
    TaskbarSettings settings = new();
    string position = FreeZone.TaskbarBottom;
    int barHeight = 48;
    bool light;

    readonly BarPanel panel = new();
    readonly StackPanel cluster = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
    readonly StackPanel apps = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel tray = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
    readonly Button startButton, searchButton, taskViewButton, statusButton, clockButton, desktopButton;
    readonly TextBlock networkIcon, volumeIcon, batteryIcon, clockTime, clockDate, searchGlyph;
    Border? searchBox;
    readonly Rectangle desktopLine;
    readonly Dictionary<string, Button> buttons = new();
    readonly List<BarItem> items = [];
    List<TaskWindow> windows = [];
    List<IntPtr>? minimizedForDesktop;

    // Kleuren (per thema)
    Brush text = Brushes.Black, pillBrush = Brushes.Gray, activeBrush = Brushes.Transparent, activeBorder = Brushes.Transparent, accent = Brushes.DodgerBlue;
    public Color Tint { get; private set; }

    // Voorbeeld bij aanwijzen
    ThumbnailPopup? popup;
    readonly DispatcherTimer showTimer = new() { Interval = TimeSpan.FromMilliseconds(420) };
    readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    Button? hovered;

    public TaskbarView(bool preview = false)
    {
        this.preview = preview;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        startButton = BarButton(Text.Get("Bar.Start"));
        startButton.Click += (_, _) => Input.SendKey(0x5B);
        searchButton = BarButton(Text.Get("Bar.Search"));
        searchGlyph = Glyph("", 16);
        searchButton.Content = searchGlyph;
        searchButton.MouseEnter += (_, _) => SearchBoxHover(true);
        searchButton.MouseLeave += (_, _) => SearchBoxHover(false);
        searchButton.Click += (_, _) => Input.SendCombo(0x5B, 0x53);
        taskViewButton = BarButton(Text.Get("Bar.TaskView"));
        taskViewButton.Content = Glyph("", 16);
        taskViewButton.Click += (_, _) => Input.SendCombo(0x5B, 0x09);

        cluster.Children.Add(startButton);
        cluster.Children.Add(searchButton);
        cluster.Children.Add(taskViewButton);
        cluster.Children.Add(apps);

        networkIcon = Glyph("", 15);
        volumeIcon = Glyph("", 15);
        batteryIcon = Glyph("", 15);
        var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var i in new[] { networkIcon, volumeIcon, batteryIcon })
        {
            i.Margin = new Thickness(5, 0, 5, 0);
            icons.Children.Add(i);
        }
        statusButton = BarButton(Text.Get("Bar.QuickSettings"));
        statusButton.Content = icons;
        statusButton.Padding = new Thickness(6, 0, 6, 0);
        statusButton.Click += (_, _) => Input.SendCombo(0x5B, 0x41);

        clockTime = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, FontSize = 12 };
        clockDate = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, FontSize = 12 };
        var clockPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        clockPanel.Children.Add(clockTime);
        clockPanel.Children.Add(clockDate);
        clockButton = BarButton(Text.Get("Bar.Clock"));
        clockButton.Content = clockPanel;
        clockButton.Padding = new Thickness(8, 0, 8, 0);
        clockButton.Click += (_, _) => Input.SendCombo(0x5B, 0x4E);

        desktopLine = new Rectangle { Width = 1, Margin = new Thickness(0, 12, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
        desktopButton = new Button
        {
            Template = SliverTemplate(),
            Width = 12,
            Focusable = false,
            Background = Brushes.Transparent,
            ToolTip = Text.Get("Bar.ShowDesktop"),
            Content = desktopLine,
        };
        System.Windows.Automation.AutomationProperties.SetName(desktopButton, Text.Get("Bar.ShowDesktop"));
        desktopButton.MouseEnter += (_, _) => desktopLine.Opacity = 1;
        desktopButton.MouseLeave += (_, _) => desktopLine.Opacity = 0;
        desktopButton.Click += (_, _) => ToggleDesktop();

        tray.Children.Add(statusButton);
        tray.Children.Add(clockButton);
        tray.Children.Add(desktopButton);

        panel.Children.Add(cluster);
        panel.Children.Add(tray);
        Child = panel;

        if (preview) IsHitTestVisible = false;
        else
        {
            var menu = new ContextMenu();
            var taskManager = new MenuItem { Header = Text.Get("Bar.TaskManager") };
            taskManager.Click += (_, _) => Start("taskmgr.exe");
            var barSettings = new MenuItem { Header = Text.Get("Bar.Settings") };
            barSettings.Click += (_, _) => ((App)Application.Current).ShowSettings("PageTaskbars");
            menu.Items.Add(taskManager);
            menu.Items.Add(barSettings);
            ContextMenu = menu;

            showTimer.Tick += (_, _) => { showTimer.Stop(); if (hovered is not null) ShowPreview(hovered, fromClick: false); };
            hideTimer.Tick += (_, _) => { hideTimer.Stop(); popup?.Dismiss(); };
        }
        Apply(settings, position, barHeight);
    }

    // ---------------------------------------------------------------- instellingen en thema

    public void Apply(TaskbarSettings s, string pos, int height)
    {
        settings = s;
        position = pos;
        barHeight = Math.Max(24, height);
        bool win11 = s.IsWindows11;
        light = SystemStatus.TaskbarIsLight();

        startButton.Content = win11 ? WindowsLogo(Math.Min(18, barHeight * 0.4)) : MonoLogo();
        startButton.Visibility = Show(s.StartButton);
        searchButton.Visibility = Show(s.Search);
        bool box = win11 && s.SearchBox && s.Search;
        taskViewButton.Visibility = Show(s.TaskView);
        statusButton.Visibility = Show(s.SystemIcons);
        clockButton.Visibility = Show(s.Clock);
        clockDate.Visibility = Show(s.Date && barHeight >= 36);
        desktopButton.Visibility = Show(s.ShowDesktop);
        panel.Centered = s.Alignment == TaskbarSettings.AlignCenter;
        cluster.Margin = new Thickness(panel.Centered ? 0 : 6, 0, 0, 0);

        double buttonHeight = Math.Max(22, barHeight - 8);
        foreach (var b in new[] { startButton, searchButton, taskViewButton, statusButton, clockButton })
        {
            b.Height = buttonHeight;
            if (b != statusButton && b != clockButton) b.Width = IconWidth;
        }
        searchBox = box ? SearchBox(buttonHeight) : null;
        ApplySearchMode();

        // Kleuren zoals de taakbalk van Windows 11.
        if (win11)
        {
            Tint = light ? Color.FromArgb(0xDE, 0xEE, 0xEE, 0xEE) : Color.FromArgb(0xDE, 0x1C, 0x1C, 0x1C);
            text = Freeze(new SolidColorBrush(light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White));
            pillBrush = Freeze(new SolidColorBrush(light ? Color.FromRgb(0x86, 0x86, 0x86) : Color.FromRgb(0x9D, 0x9D, 0x9D)));
            activeBrush = Freeze(new SolidColorBrush(light ? Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)));
            activeBorder = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)));
            Resources["BarHover"] = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)));
            Resources["BarPressed"] = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)));
        }
        else
        {
            Tint = light ? Color.FromRgb(0xEE, 0xEE, 0xEE) : Color.FromRgb(0x1C, 0x1C, 0x1C);
            text = Freeze(new SolidColorBrush(light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Color.FromRgb(0xF2, 0xF2, 0xF2)));
            pillBrush = Freeze(new SolidColorBrush(light ? Color.FromRgb(0x80, 0x80, 0x80) : Color.FromRgb(0x9A, 0x9A, 0x9A)));
            activeBrush = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));
            activeBorder = Brushes.Transparent;
            Resources["BarHover"] = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x0C, 0, 0, 0) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)));
            Resources["BarPressed"] = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x08, 0, 0, 0) : Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF)));
        }
        accent = Freeze(new SolidColorBrush(SystemStatus.Accent(light)));
        BorderBrush = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x1A, 0, 0, 0) : Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)));
        BorderThickness = position == FreeZone.TaskbarTop ? new Thickness(0, 0, 0, 1) : new Thickness(0, 1, 0, 0);
        TextElement.SetForeground(this, text);
        foreach (var t in new[] { networkIcon, volumeIcon, batteryIcon, clockTime, clockDate }) t.Foreground = text;
        foreach (var g in new[] { searchButton.Content, taskViewButton.Content }.OfType<TextBlock>()) g.Foreground = text;
        if (!win11 && startButton.Content is Panel mono) foreach (var r in mono.Children.OfType<Rectangle>()) r.Fill = text;
        desktopLine.Fill = pillBrush;
        clockButton.FontFamily = clockTime.FontFamily = clockDate.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        if (preview) Background = new SolidColorBrush(Color.FromRgb(Tint.R, Tint.G, Tint.B));

        RebuildButtons();
    }

    /// <summary>Zoekvak of vergrootglas. Is de balk te smal voor het vak, dan het vergrootglas, net als Windows 11.</summary>
    void ApplySearchMode()
    {
        bool box = searchBox is not null && !searchCollapsed;
        searchButton.Template = box ? SliverTemplate() : ButtonTemplate();
        searchButton.Content = box ? searchBox : searchGlyph;
        searchButton.Width = box ? double.NaN : IconWidth;
        searchButton.Margin = box ? new Thickness(4, 0, 4, 0) : new Thickness(1, 0, 1, 0);
    }

    bool searchCollapsed;

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (searchBox is null || double.IsInfinity(constraint.Width)) return size;
        double natural = cluster.Margin.Left + cluster.Children.Cast<UIElement>().Sum(c => c.DesiredSize.Width);
        double extra = searchBox.Width + 8 - (IconWidth + 2);
        double needed = natural + (searchCollapsed ? extra : 0) + panel.Children[1].DesiredSize.Width + 16;
        bool collapse = needed > constraint.Width;
        if (collapse != searchCollapsed)
        {
            searchCollapsed = collapse;
            ApplySearchMode();
            size = base.MeasureOverride(constraint);
        }
        return size;
    }

    /// <summary>Het zoekvak van Windows 11: een afgerond vak met vergrootglas en "Zoeken".</summary>
    Border SearchBox(double buttonHeight)
    {
        double height = Math.Round(Math.Min(36, buttonHeight - 6));
        var icon = Glyph("", 15);
        icon.Foreground = text;
        icon.Margin = new Thickness(0, 0, 10, 0);
        var label = new TextBlock
        {
            Text = Text.Get("Bar.Search"),
            FontSize = 14,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Freeze(new SolidColorBrush(light ? Color.FromRgb(0x5F, 0x5F, 0x5F) : Color.FromRgb(0xC8, 0xC8, 0xC8))),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(label);
        searchBox = new Border
        {
            Height = height,
            Width = Math.Round(height * 6.8),
            CornerRadius = new CornerRadius(height / 2),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        SearchBoxHover(false);
        return searchBox;
    }

    void SearchBoxHover(bool over)
    {
        if (searchBox is null) return;
        searchBox.Background = Freeze(new SolidColorBrush(light
            ? (over ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xF2, 0xFD, 0xFD, 0xFD))
            : (over ? Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))));
        searchBox.BorderBrush = Freeze(new SolidColorBrush(light ? Color.FromArgb(0x24, 0, 0, 0) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
    }

    double IconWidth => settings.IsWindows11 ? Math.Max(32, barHeight - 4) : Math.Max(32, barHeight);

    static Visibility Show(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    // ---------------------------------------------------------------- vensters en apps

    /// <summary>Zet de knoppen gelijk aan deze vensters (al in vaste volgorde).</summary>
    public void SetWindows(List<TaskWindow> list)
    {
        windows = list;
        if (minimizedForDesktop is not null && list.Any(w => !w.IsMinimized)) minimizedForDesktop = null;
        RebuildButtons();
        if (popup?.IsVisible == true && popup.Key is { } key)
        {
            var item = items.FirstOrDefault(i => i.Key == key);
            if (item is null || item.Windows.Count == 0) popup.Dismiss();
            else if (!item.Windows.Select(w => w.Handle).SequenceEqual(popup.Handles) && buttons.TryGetValue(key, out var b)) ShowPreview(b, popup.FromClick);
        }
    }

    void RebuildButtons()
    {
        items.Clear();
        items.AddRange(BuildItems());
        var wanted = items.Select(i => i.Key).ToHashSet();
        foreach (var gone in buttons.Keys.Where(k => !wanted.Contains(k)).ToList())
        {
            apps.Children.Remove(buttons[gone]);
            buttons.Remove(gone);
        }
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!buttons.TryGetValue(item.Key, out var b))
            {
                b = AppButton(item.Key);
                buttons[item.Key] = b;
            }
            int at = apps.Children.IndexOf(b);
            if (at != i)
            {
                if (at >= 0) apps.Children.RemoveAt(at);
                apps.Children.Insert(Math.Min(i, apps.Children.Count), b);
            }
            Fill(b, item);
        }
    }

    IEnumerable<BarItem> BuildItems()
    {
        IReadOnlyList<PinnedApp> pins = settings.PinnedApps ? Shell.PinnedApps() : [];
        var groups = new List<(AppIdentity Identity, List<TaskWindow> Windows)>();
        foreach (var w in windows)
        {
            var id = Shell.IdentityOf(w.Handle);
            if (id.Key.Length == 0) id = id with { Key = "hwnd:" + w.Handle };
            var g = groups.FirstOrDefault(x => x.Identity.Key == id.Key);
            if (g.Windows is null) groups.Add((id, [w]));
            else g.Windows.Add(w);
        }
        bool perWindow = settings.ShowTitles;
        foreach (var pin in pins)
        {
            var g = pin.Identity.Key.Length == 0 ? default : groups.FirstOrDefault(x => x.Identity.Key == pin.Identity.Key);
            if (g.Windows is not null) groups.Remove(g);
            if (g.Windows is null || !perWindow)
            {
                var item = new BarItem { Key = "pin:" + pin.LinkPath, Identity = g.Identity ?? pin.Identity, Pin = pin };
                if (g.Windows is not null) item.Windows.AddRange(g.Windows);
                yield return item;
            }
            else
            {
                foreach (var w in g.Windows)
                {
                    var item = new BarItem { Key = "win:" + w.Handle, Identity = g.Identity, Pin = pin };
                    item.Windows.Add(w);
                    yield return item;
                }
            }
        }
        foreach (var (identity, list) in groups)
        {
            if (perWindow)
                foreach (var w in list)
                {
                    var item = new BarItem { Key = "win:" + w.Handle, Identity = identity };
                    item.Windows.Add(w);
                    yield return item;
                }
            else
            {
                var item = new BarItem { Key = "app:" + identity.Key, Identity = identity };
                item.Windows.AddRange(list);
                yield return item;
            }
        }
    }

    Button AppButton(string key)
    {
        var b = BarButton("");
        b.Tag = key;
        if (preview) return b;
        b.Click += (_, _) => { if (Item(b) is { } item) Activate(item, b); };
        b.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle || Item(b) is not { } item) return;
            Shell.LaunchNew(item.Identity, item.Pin);
            e.Handled = true;
        };
        b.MouseEnter += (_, _) =>
        {
            hideTimer.Stop();
            hovered = b;
            if (popup?.IsVisible == true) ShowPreview(b, fromClick: false);
            else showTimer.Start();
        };
        b.MouseLeave += (_, _) =>
        {
            showTimer.Stop();
            if (hovered == b) hovered = null;
            if (popup?.IsVisible == true && popup.FromClick == false) hideTimer.Start();
        };
        b.ContextMenuOpening += (_, e) =>
        {
            if (Item(b) is not { } item) { e.Handled = true; return; }
            popup?.Dismiss();
            b.ContextMenu = AppMenu(item);
        };
        b.ContextMenu = new ContextMenu();
        return b;
    }

    BarItem? Item(Button b) => items.FirstOrDefault(i => i.Key == (string)b.Tag);

    void Fill(Button b, BarItem item)
    {
        bool titles = settings.ShowTitles && item.Running;
        var icon = new Image
        {
            Source = Shell.AppImage(item.Identity, item.Pin, item.Windows.FirstOrDefault()?.Handle ?? IntPtr.Zero),
            Width = barHeight >= 40 ? 24 : 20,
            Height = barHeight >= 40 ? 24 : 20,
            VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);

        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = titles ? HorizontalAlignment.Left : HorizontalAlignment.Center };
        content.Children.Add(icon);
        if (titles)
        {
            content.Children.Add(new TextBlock
            {
                Text = item.Name,
                MaxWidth = settings.IsWindows11 ? 150 : 170,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(8, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = text,
                FontSize = 12,
            });
        }
        var pill = new Rectangle
        {
            Height = 3,
            Width = item.Active ? (titles ? 22 : 16) : 6,
            RadiusX = 1.5,
            RadiusY = 1.5,
            Fill = item.Active ? accent : pillBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = position == FreeZone.TaskbarTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            Margin = new Thickness(0, 1, 0, 1),
            Visibility = item.Running ? Visibility.Visible : Visibility.Collapsed,
        };
        var grid = new Grid();
        grid.Children.Add(content);
        grid.Children.Add(pill);
        b.Content = grid;
        b.Height = Math.Max(22, barHeight - 8);
        b.Width = titles ? double.NaN : IconWidth;
        b.Padding = titles ? new Thickness(10, 0, 10, 0) : new Thickness(0);
        b.Background = item.Active ? activeBrush : Brushes.Transparent;
        b.BorderBrush = item.Active ? activeBorder : Brushes.Transparent;
        b.Opacity = item.Running && item.Windows.All(w => w.IsMinimized) && !settings.IsWindows11 ? 0.75 : 1;
        string name = item.Name;
        b.ToolTip = settings.Previews || preview ? null : name;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
    }

    void Activate(BarItem item, Button b)
    {
        if (item.Windows.Count == 0)
        {
            if (item.Pin is not null) Shell.Launch(item.Pin);
            return;
        }
        if (item.Windows.Count == 1)
        {
            popup?.Dismiss();
            WindowCatalog.ActivateOrMinimize(item.Windows[0].Handle, item.Windows[0].IsForeground);
            return;
        }
        // Meerdere vensters: kiezen uit de lijst met voorbeelden, net als in Windows.
        if (popup?.IsVisible == true && popup.Key == item.Key && popup.FromClick) popup.Dismiss();
        else ShowPreview(b, fromClick: true);
    }

    ContextMenu AppMenu(BarItem item)
    {
        var menu = new ContextMenu();
        if (Shell.CanLaunch(item.Identity, item.Pin))
        {
            var open = new MenuItem { Header = Shell.AppName(item.Identity, item.Pin, item.Windows.FirstOrDefault()?.Title) };
            if (Shell.AppImage(item.Identity, item.Pin, IntPtr.Zero) is { } image) open.Icon = new Image { Source = image, Width = 16, Height = 16 };
            open.Click += (_, _) => Shell.LaunchNew(item.Identity, item.Pin);
            menu.Items.Add(open);
        }
        if (item.Windows.Count > 0)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            var close = new MenuItem { Header = Text.Get(item.Windows.Count == 1 ? "Bar.CloseWindow" : "Bar.CloseAll") };
            close.Click += (_, _) => { foreach (var w in item.Windows) WindowCatalog.Close(w.Handle); };
            menu.Items.Add(close);
        }
        return menu;
    }

    void ShowPreview(Button b, bool fromClick)
    {
        if (preview || Item(b) is not { } item) return;
        popup ??= CreatePopup();
        bool above = position != FreeZone.TaskbarTop;
        // Een vastgemaakte app zonder vensters: alleen de naam, zoals de tooltip van Windows.
        if (item.Windows.Count == 0) { if (!fromClick) popup.OpenName(item, b, above, light); return; }
        popup.Open(item, b, above, settings.Previews, light, fromClick);
    }

    ThumbnailPopup CreatePopup()
    {
        var p = new ThumbnailPopup();
        p.MouseEnter += (_, _) => hideTimer.Stop();
        p.MouseLeave += (_, _) => { if (!p.FromClick) hideTimer.Start(); };
        p.Chosen += h => { WindowCatalog.ActivateOrMinimize(h, false); p.Dismiss(); };
        p.CloseRequested += h => WindowCatalog.Close(h);
        return p;
    }

    public void ClosePopup() => popup?.Dismiss();

    public void Shutdown()
    {
        showTimer.Stop();
        hideTimer.Stop();
        popup?.Dispose();
        popup = null;
    }

    /// <summary>Bureaublad tonen: alle vensters in dit virtuele scherm minimaliseren; nog een keer klikken zet ze terug.</summary>
    void ToggleDesktop()
    {
        if (minimizedForDesktop is { Count: > 0 } list)
        {
            foreach (var h in list.AsEnumerable().Reverse())
                if (Native.IsWindow(h) && Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
            minimizedForDesktop = null;
            return;
        }
        var open = windows.Where(w => !w.IsMinimized).Select(w => w.Handle).ToList();
        foreach (var h in open) Native.ShowWindow(h, 6); // SW_MINIMIZE
        minimizedForDesktop = open;
    }

    // ---------------------------------------------------------------- klok en systeempictogrammen

    public void UpdateClock(DateTime now)
    {
        var culture = CultureInfo.CurrentCulture;
        string timePattern = culture.DateTimeFormat.ShortTimePattern.Replace(":ss", "");
        clockTime.Text = now.ToString(timePattern, culture);
        clockDate.Text = now.ToString(culture.DateTimeFormat.ShortDatePattern, culture);
        clockButton.ToolTip = now.ToString(culture.DateTimeFormat.LongDatePattern, culture);
    }

    public void UpdateStatus(StatusInfo status)
    {
        networkIcon.Text = SystemStatus.NetworkGlyph(status.Network);
        volumeIcon.Text = SystemStatus.VolumeGlyph(status.Volume);
        batteryIcon.Visibility = status.Battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (status.Battery is { } bat) batteryIcon.Text = SystemStatus.BatteryGlyph(bat.Percent, bat.Charging);

        var lines = new List<string>
        {
            status.Network switch
            {
                SystemStatus.NetworkKind.Wireless => Text.Get("Bar.Wifi"),
                SystemStatus.NetworkKind.Wired => Text.Get("Bar.Ethernet"),
                _ => Text.Get("Bar.NoNetwork"),
            },
            status.Volume is { } v ? Text.Format(v.Muted ? "Bar.Muted" : "Bar.Volume", (int)Math.Round(v.Level * 100)) : Text.Get("Bar.NoSound"),
        };
        if (status.Battery is { } b) lines.Add(Text.Format(b.Charging ? "Bar.BatteryCharging" : "Bar.Battery", b.Percent));
        statusButton.ToolTip = string.Join("\n", lines);
    }

    // ---------------------------------------------------------------- onderdelen

    static void Start(string file)
    {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
        catch { }
    }

    TextBlock Glyph(string glyph, double size) => new()
    {
        Text = glyph,
        FontFamily = SystemStatus.IconFont,
        FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    Button BarButton(string name)
    {
        var b = new Button
        {
            Template = ButtonTemplate(),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 1, 0),
            ToolTip = name.Length > 0 ? name : null,
        };
        if (name.Length > 0) System.Windows.Automation.AutomationProperties.SetName(b, name);
        ToolTipService.SetInitialShowDelay(b, 500);
        ToolTipService.SetPlacement(b, position == FreeZone.TaskbarTop ? PlacementMode.Bottom : PlacementMode.Top);
        return b;
    }

    /// <summary>Het logo van Windows 11: vier blauwe vlakken met een zacht verloop.</summary>
    static FrameworkElement WindowsLogo(double size)
    {
        size = Math.Round(size);
        var brush = new LinearGradientBrush(Color.FromRgb(0x3C, 0xC3, 0xFF), Color.FromRgb(0x00, 0x6C, 0xD9), new Point(0, 0), new Point(1, 1))
        {
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };
        var canvas = new Canvas { Width = size, Height = size };
        double gap = Math.Max(1.5, size / 16), half = Math.Round((size - gap) / 2);
        gap = size - 2 * half;
        foreach (var (x, y) in new[] { (0.0, 0.0), (half + gap, 0.0), (0.0, half + gap), (half + gap, half + gap) })
        {
            var r = new Rectangle { Width = half, Height = half, RadiusX = 0.8, RadiusY = 0.8 };
            // Eén verloop over het hele logo, zoals het echte logo.
            var piece = brush.Clone();
            piece.MappingMode = BrushMappingMode.Absolute;
            piece.StartPoint = new Point(-x, -y);
            piece.EndPoint = new Point(size - x, size - y);
            r.Fill = piece;
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            canvas.Children.Add(r);
        }
        return canvas;
    }

    static FrameworkElement MonoLogo()
    {
        var grid = new UniformGrid { Rows = 2, Columns = 2, Width = 16, Height = 16 };
        for (int i = 0; i < 4; i++) grid.Children.Add(new Rectangle { RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(1), Fill = Brushes.White });
        return grid;
    }

    static ControlTemplate? buttonTemplate, sliverTemplate;

    /// <summary>Platte knop zoals op de Windows 11-taakbalk: afgeronde achtergrond bij aanwijzen.</summary>
    static ControlTemplate ButtonTemplate()
    {
        if (buttonTemplate is not null) return buttonTemplate;
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetBinding(Border.BackgroundProperty, Bind("Background"));
        border.SetBinding(Border.BorderBrushProperty, Bind("BorderBrush"));
        border.SetBinding(Border.BorderThicknessProperty, Bind("BorderThickness"));
        border.SetBinding(Border.PaddingProperty, Bind("Padding"));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BarHover"), "Bg"));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BarPressed"), "Bg"));
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85, "Bg"));
        template.Triggers.Add(pressed);
        buttonTemplate = template;
        return template;
    }

    static ControlTemplate SliverTemplate()
    {
        if (sliverTemplate is not null) return sliverTemplate;
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        border.AppendChild(presenter);
        template.VisualTree = border;
        sliverTemplate = template;
        return template;
    }

    static System.Windows.Data.Binding Bind(string path) =>
        new(path) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent };
}

/// <summary>
/// Legt de taakbalk uit: rechts het systeemgedeelte, de rest in het midden van de hele balk (zoals Windows 11) of
/// links. Past het midden niet meer, dan schuift het naar links.
/// </summary>
sealed class BarPanel : Panel
{
    bool centered = true;
    public bool Centered { get => centered; set { centered = value; InvalidateArrange(); } }

    protected override Size MeasureOverride(Size available)
    {
        if (Children.Count < 2) return default;
        var tray = Children[1];
        tray.Measure(new Size(double.PositiveInfinity, available.Height));
        Children[0].Measure(new Size(Math.Max(0, available.Width - tray.DesiredSize.Width), available.Height));
        double h = double.IsInfinity(available.Height) ? Math.Max(Children[0].DesiredSize.Height, tray.DesiredSize.Height) : available.Height;
        double w = double.IsInfinity(available.Width) ? Children[0].DesiredSize.Width + tray.DesiredSize.Width : available.Width;
        return new Size(w, h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Children.Count < 2) return final;
        var main = Children[0];
        var tray = Children[1];
        double trayWidth = tray.DesiredSize.Width;
        tray.Arrange(new Rect(final.Width - trayWidth, 0, trayWidth, final.Height));
        double room = Math.Max(0, final.Width - trayWidth);
        double width = Math.Min(main.DesiredSize.Width, room);
        double left = 0;
        if (centered)
        {
            left = (final.Width - width) / 2;
            if (left + width > room) left = Math.Max(0, room - width);
        }
        main.Arrange(new Rect(left, 0, width, final.Height));
        return final;
    }
}
