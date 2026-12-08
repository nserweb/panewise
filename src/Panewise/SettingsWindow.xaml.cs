using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Panewise.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace Panewise;

/// <summary>
/// The settings window: compose layouts, build taskbars and fine-tune everything. Every change applies
/// immediately; there is no Save button. If something is wrong (for example a duplicate name), the previous version stays active.
/// </summary>
public partial class SettingsWindow : FluentWindow
{
    static readonly string[] SwatchColors = ["#5A5A5A", "#2B2B2B", "#8A8A8A", "#D0D0D0", "#FFFFFF", "#3B5BDB", "#7C3AED", "#0EA5E9", "#10B981", "#F59E0B", "#EF4444"];

    readonly App app;
    readonly LayoutEditor editor = new();
    readonly TaskbarView barPreview = new(preview: true);
    readonly DispatcherTimer commitTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<(RadioButton Button, string Style)> styleButtons = [];
    AppSettings working;
    string editing;
    bool loading;
    /// <summary>Only true after building: WPF already raises change events during InitializeComponent.</summary>
    bool built;
    DispatcherTimer? resetConfirm;

    public SettingsWindow(App app)
    {
        this.app = app;
        InitializeComponent();
        SystemThemeWatcher.Watch(this);

        working = app.Settings.Clone();
        editing = working.GetActiveLayout().Name;

        EditorHost.Children.Add(editor);
        editor.Changed += final =>
        {
            RefreshZonePanel();
            if (final) { RefreshChips(); RefreshTexts(); ScheduleCommit(100); }
        };
        editor.SelectionChanged += RefreshZonePanel;
        editor.Command += RunEditorCommand;

        BarPreviewHost.Child = barPreview;
        BuildStyleChoices();

        foreach (string hex in SwatchColors)
        {
            var swatch = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0x80, 0x80)),
                BorderThickness = new Thickness(1),
                ToolTip = hex,
                Cursor = Cursors.Hand,
                Template = RoundSwatchTemplate(),
            };
            System.Windows.Automation.AutomationProperties.SetName(swatch, Text.Format("Look.Swatch", hex));
            swatch.Click += (_, _) => DividerColor.Text = hex;
            Swatches.Children.Add(swatch);
        }

        BuildFixedKeys();
        AppPicker.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_, _) => AppHint.Visibility = string.IsNullOrEmpty(AppPicker.Text) ? Visibility.Visible : Visibility.Collapsed));
        VersionText.Text = Text.Format("General.Version", typeof(App).Assembly.GetName().Version?.ToString(3), app.SettingsFilePath);

        commitTimer.Tick += (_, _) => Commit();
        app.SettingsChanged += OnAppSettingsChanged;
        app.StateChanged += RefreshStatus;
        Closed += (_, _) =>
        {
            if (commitTimer.IsEnabled) Commit();
            app.SettingsChanged -= OnAppSettingsChanged;
            app.StateChanged -= RefreshStatus;
            barPreview.Shutdown();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Keyboard.FocusedElement is not System.Windows.Controls.TextBox) Close(); };

        built = true;
        Populate();
    }

    ZoneLayout EditingLayout =>
        working.Layouts.FirstOrDefault(l => string.Equals(l.Name, editing, StringComparison.OrdinalIgnoreCase)) ?? working.GetActiveLayout();

    public void ShowPage(string tag)
    {
        foreach (ListBoxItem item in Nav.Items)
            if ((string)item.Tag == tag) Nav.SelectedItem = item;
    }

    public string CurrentPage => (Nav.SelectedItem as ListBoxItem)?.Tag as string ?? "PageLayouts";

    // ---------------------------------------------------------------- vullen

    void Populate()
    {
        loading = true;
        try
        {
            RefreshChips();
            RefreshLayoutPanel();
            RefreshMonitors();

            DividerOn.IsChecked = working.Divider.Enabled;
            DividerThickness.Value = working.Divider.Thickness;
            DividerColor.Text = working.Divider.Color;
            DividerOpacity.Value = working.Divider.Opacity;
            HideForFullscreen.IsChecked = working.Divider.HideForFullscreen;
            ZoneGap.Value = working.Gap;
            EdgeSpace.Value = working.Margin;

            PopulateTaskbar();

            NewWindowsAtCursor.IsChecked = working.NewWindowsToCursorZone;
            DragRestore.IsChecked = working.DragRestore;
            SuppressAnimation.IsChecked = working.SuppressAnimation;

            KeysArrows.IsChecked = working.Keyboard.Arrows;
            KeysVertical.IsChecked = working.Keyboard.Vertical;
            KeysLayouts.IsChecked = working.Keyboard.SwitchLayouts;

            SelectByTag(LanguageChoice, working.Language is "nl" or "en" ? working.Language : AppSettings.LanguageAuto);

            RefreshExclusions();
            UpdateValueLabels();
            RefreshTexts();
            RefreshStatus();
        }
        finally { loading = false; }
    }

    void PopulateTaskbar()
    {
        var t = working.Taskbars;
        foreach (var (button, style) in styleButtons) button.IsChecked = style == (t.IsWindows11 ? TaskbarSettings.StyleWindows11 : TaskbarSettings.StyleCompact);
        BarStart.IsChecked = t.StartButton;
        BarSearch.IsChecked = t.Search;
        SelectByTag(BarSearchKind, t.SearchBox ? "box" : "icon");
        BarSearchKind.IsEnabled = t.Search;
        BarTaskView.IsChecked = t.TaskView;
        BarPinned.IsChecked = t.PinnedApps;
        BarTitles.IsChecked = t.ShowTitles;
        BarPreviews.IsChecked = t.Previews;
        BarSystemIcons.IsChecked = t.SystemIcons;
        BarClock.IsChecked = t.Clock;
        BarDate.IsChecked = t.Date;
        BarDesktop.IsChecked = t.ShowDesktop;
        BarTranslucent.IsChecked = t.Translucent;
        SelectByTag(BarAlignment, t.Alignment);
        TaskbarHeight.Value = t.Height;
        RefreshBarPreview();
    }

    void RefreshBarPreview()
    {
        var t = working.Taskbars;
        barPreview.Height = t.Height;
        barPreview.Apply(t, FreeZone.TaskbarBottom, t.Height);
        barPreview.UpdateClock(DateTime.Now);
        barPreview.UpdateStatus(new StatusInfo(SystemStatus.Network(), SystemStatus.Volume(), SystemStatus.Battery()));
        // Real windows as the example: the open apps on the split screen.
        var layout = app.CurrentLayout;
        if (layout.Active && layout.Monitor is not null)
            barPreview.SetWindows(WindowCatalog.Snapshot(layout.Monitor.Handle, [layout.Monitor.Bounds]).Take(6).ToList());
    }

    void RefreshStatus()
    {
        StatusText.Text = app.StatusLine;
        PausedSwitch.IsChecked = app.Paused;
        AutostartSwitch.IsChecked = Autostart.IsEnabled;
        AdminSwitch.IsChecked = working.RunAsAdministrator;
        AdminText.Text = Text.Get(Native.IsElevated ? "Windows.AdminOn" : "Windows.AdminText");
    }

    void RefreshTexts()
    {
        var names = working.Layouts.Take(9).Select((l, i) => $"{i + 1} = {l.Name}");
        LayoutKeysText.Text = Text.Format("Keys.LayoutsText", string.Join(", ", names));

        var active = working.GetActiveLayout();
        int withBar = active.Zones.Count(z => z.Taskbar is not null);
        string windowsBar = Text.Get(active.WindowsTaskbar switch
        {
            ZoneLayout.TaskbarAutoHide => "Bars.WinAutoHide",
            ZoneLayout.TaskbarHidden => "Bars.WinHidden",
            _ => "Bars.WinVisible",
        });
        TaskbarSummary.Text = Text.Format("Bars.Summary", active.Name, withBar, active.ZoneCount, windowsBar);
    }

    void UpdateValueLabels()
    {
        DividerThicknessText.Text = $"{DividerThickness.Value:0} px";
        DividerOpacityText.Text = $"{DividerOpacity.Value:0} %";
        ZoneGapText.Text = $"{ZoneGap.Value:0} px";
        EdgeSpaceText.Text = $"{EdgeSpace.Value:0} px";
        TaskbarHeightText.Text = $"{TaskbarHeight.Value:0} px";
    }

    // ---------------------------------------------------------------- layouts

    void RefreshChips()
    {
        LayoutChips.Children.Clear();
        foreach (var layout in working.Layouts)
        {
            bool isEditing = ReferenceEquals(layout, EditingLayout);
            bool isActive = string.Equals(layout.Name, working.ActiveLayout, StringComparison.OrdinalIgnoreCase);
            var content = new StackPanel { Width = 128 };
            content.Children.Add(LayoutVisuals.Preview(layout, 128, 72, isEditing));
            content.Children.Add(new TextBlock { Text = layout.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            content.Children.Add(new TextBlock
            {
                Text = isActive ? Text.Get("Layouts.InUse") : Text.Format(layout.ZoneCount == 1 ? "Layouts.OneZone" : "Layouts.Zones", layout.ZoneCount),
                FontSize = 12,
                Foreground = isActive ? LayoutVisuals.Accent : (Brush)FindResource("TextFillColorSecondaryBrush"),
            });
            var chip = new Button
            {
                Content = content,
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 10, 10),
                BorderThickness = new Thickness(isEditing ? 2 : 1),
                BorderBrush = isEditing ? LayoutVisuals.Accent : (Brush)FindResource("CardStrokeColorDefaultBrush"),
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = Text.Get(isActive ? "Layouts.InUseTip" : "Layouts.EditTip"),
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, Text.Format("Layouts.ChipName", layout.Name));
            var target = layout;
            chip.Click += (_, _) => { editing = target.Name; RefreshChips(); RefreshLayoutPanel(); };
            chip.MouseDoubleClick += (_, _) => UseLayout(target);
            LayoutChips.Children.Add(chip);
        }

        // New layout: straight to an empty screen to divide yourself.
        var add = ActionChip(SymbolRegular.Add24, Text.Get("Layout.New"), Text.Get("Layouts.NewTip"));
        add.Click += (_, _) => AddLayout(ZoneLayout.Create(Text.Get("Layout.New"), [FreeZone.Of(0, 0, 1, 1)]));
        add.IsEnabled = working.Layouts.Count < 50;
        LayoutChips.Children.Add(add);

        var fromTemplate = ActionChip(SymbolRegular.Board24, Text.Get("Layouts.FromTemplate"), Text.Get("Layouts.FromTemplateTip"));
        var menu = new ContextMenu();
        foreach (var (key, create) in LayoutTemplates.All)
        {
            var item = new System.Windows.Controls.MenuItem { Header = Text.Get(key) };
            var factory = create;
            string name = Text.Get(key);
            item.Click += (_, _) => AddLayout(factory(name));
            menu.Items.Add(item);
        }
        fromTemplate.Click += (_, _) => { menu.PlacementTarget = fromTemplate; menu.IsOpen = true; };
        fromTemplate.IsEnabled = working.Layouts.Count < 50;
        LayoutChips.Children.Add(fromTemplate);
    }

    Button ActionChip(SymbolRegular symbol, string title, string tip)
    {
        var content = new StackPanel { Width = 128, Height = 112 };
        content.Children.Add(new SymbolIcon { Symbol = symbol, FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 10) });
        content.Children.Add(new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        var b = new Button { Content = content, Padding = new Thickness(10), Margin = new Thickness(0, 0, 10, 10), VerticalAlignment = VerticalAlignment.Top, ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(b, title);
        return b;
    }

    void RefreshLayoutPanel()
    {
        var layout = EditingLayout;
        bool wasLoading = loading;
        loading = true;
        try
        {
            LayoutName.Text = layout.Name;
            bool isActive = string.Equals(layout.Name, working.ActiveLayout, StringComparison.OrdinalIgnoreCase);
            UseLayoutButton.Content = Text.Get(isActive ? "Layouts.InUse" : "Layouts.Use");
            UseLayoutButton.IsEnabled = !isActive;
            DeleteLayoutButton.IsEnabled = working.Layouts.Count > 1;
            SelectByTag(WindowsTaskbarMode, layout.WindowsTaskbar);
            editor.Load(layout, AreaFor(layout), working.Gap, working.Margin, working.Taskbars.Height);
            RefreshZonePanel();
        }
        finally { loading = wasLoading; }
    }

    void RefreshZonePanel()
    {
        bool wasLoading = loading;
        loading = true;
        try
        {
            var px = editor.SelectedPixels;
            SelectedZoneTitle.Text = editor.Selected is null ? Text.Get("Zone.Title") : Text.Format("Zone.TitleNumber", editor.SelectedNumber);
            if (!ZoneLeft.IsKeyboardFocusWithin) ZoneLeft.Text = px.Left.ToString();
            if (!ZoneTop.IsKeyboardFocusWithin) ZoneTop.Text = px.Top.ToString();
            if (!ZoneWidth.IsKeyboardFocusWithin) ZoneWidth.Text = px.Width.ToString();
            if (!ZoneHeight.IsKeyboardFocusWithin) ZoneHeight.Text = px.Height.ToString();
            SelectByTag(ZoneTaskbarChoice, editor.Selected?.Taskbar ?? "");
            AddZoneButton.IsEnabled = editor.CanAdd;
            SplitColumnsButton.IsEnabled = editor.CanSplit;
            SplitRowsButton.IsEnabled = editor.CanSplitRows;
            RemoveZoneButton.IsEnabled = editor.CanRemove;
            UndoButton.IsEnabled = editor.CanUndo;
            ProblemText.Text = editor.Problem;
            ProblemPanel.Visibility = editor.Problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { loading = wasLoading; }
    }

    RECT AreaFor(ZoneLayout layout)
    {
        var all = Monitors.GetAll();
        var m = Monitors.Select(all, working.Monitor) ?? Monitors.Largest(all);
        return m is null ? new RECT(0, 0, 2560, 1440) : EngineOptions.AreaFor(m, layout);
    }

    static void SelectByTag(ComboBox box, string tag)
    {
        foreach (ComboBoxItem item in box.Items)
            if ((string)item.Tag == tag) { box.SelectedItem = item; return; }
    }

    void AddLayout(ZoneLayout layout)
    {
        layout.Name = LayoutEditing.UniqueName(working.Layouts, layout.Name);
        working.Layouts.Add(layout);
        editing = layout.Name;
        RefreshChips();
        RefreshLayoutPanel();
        RefreshTexts();
        ScheduleCommit(0);
        LayoutName.Focus();
        LayoutName.SelectAll();
    }

    void UseLayout(ZoneLayout layout)
    {
        working.ActiveLayout = layout.Name;
        editing = layout.Name;
        RefreshChips();
        RefreshLayoutPanel();
        RefreshTexts();
        if (Commit()) app.FlashActiveLayout();
    }

    void UseLayout_Click(object sender, RoutedEventArgs e) => UseLayout(EditingLayout);

    void DuplicateLayout_Click(object sender, RoutedEventArgs e)
    {
        var copy = EditingLayout.Clone();
        copy.Name = Text.Format("Layouts.CopyName", EditingLayout.Name);
        AddLayout(copy);
    }

    void DeleteLayout_Click(object sender, RoutedEventArgs e)
    {
        if (working.Layouts.Count <= 1) return;
        var layout = EditingLayout;
        int index = working.Layouts.IndexOf(layout);
        working.Layouts.Remove(layout);
        if (string.Equals(working.ActiveLayout, layout.Name, StringComparison.OrdinalIgnoreCase))
            working.ActiveLayout = working.Layouts[0].Name;
        editing = working.Layouts[Math.Min(index, working.Layouts.Count - 1)].Name;
        RefreshChips();
        RefreshLayoutPanel();
        RefreshTexts();
        ScheduleCommit(0);
    }

    void LayoutName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { RenameLayout(); editor.Focus(); e.Handled = true; }
        if (e.Key == Key.Escape) { LayoutName.Text = EditingLayout.Name; e.Handled = true; }
    }

    void LayoutName_Commit(object sender, KeyboardFocusChangedEventArgs e) => RenameLayout();

    void RenameLayout()
    {
        if (loading) return;
        var layout = EditingLayout;
        string name = LayoutName.Text.Trim();
        if (name == layout.Name) return;
        if (name.Length == 0 || name.Length > 40)
        {
            ShowError(Text.Get("Layouts.NameLength"));
            LayoutName.Text = layout.Name;
            return;
        }
        if (working.Layouts.Any(l => !ReferenceEquals(l, layout) && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowError(Text.Format("Layouts.NameTaken", name));
            LayoutName.Text = layout.Name;
            return;
        }
        if (string.Equals(working.ActiveLayout, layout.Name, StringComparison.OrdinalIgnoreCase)) working.ActiveLayout = name;
        layout.Name = name;
        editing = name;
        RefreshChips();
        RefreshTexts();
        ScheduleCommit(0);
    }

    void RunEditorCommand(string command)
    {
        switch (command)
        {
            case "toevoegen": editor.AddZone(); break;
            case "split-side": editor.SplitSelected(true); break;
            case "split-stacked": editor.SplitSelected(false); break;
            case "verwijderen": editor.RemoveSelected(); break;
            case "ongedaan": editor.Undo(); break;
            case "taskbar-none": editor.SetTaskbar(null); break;
            case "taskbar-bottom": editor.SetTaskbar(FreeZone.TaskbarBottom); break;
            case "taskbar-top": editor.SetTaskbar(FreeZone.TaskbarTop); break;
        }
        RefreshTexts();
    }

    void AddZone_Click(object sender, RoutedEventArgs e) => RunEditorCommand("toevoegen");
    void SplitColumns_Click(object sender, RoutedEventArgs e) => RunEditorCommand("split-side");
    void SplitRows_Click(object sender, RoutedEventArgs e) => RunEditorCommand("split-stacked");
    void RemoveZone_Click(object sender, RoutedEventArgs e) => RunEditorCommand("verwijderen");
    void Undo_Click(object sender, RoutedEventArgs e) => RunEditorCommand("ongedaan");
    void ShowOnScreen_Click(object sender, RoutedEventArgs e) => app.PreviewLayout(EditingLayout, working);

    void ZonePixels_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyZonePixels();
        e.Handled = true;
    }

    void ZonePixels_Commit(object sender, KeyboardFocusChangedEventArgs e) => ApplyZonePixels();

    void ApplyZonePixels()
    {
        if (!built || loading || editor.Selected is null) return;
        var now = editor.SelectedPixels;
        int Read(TextBox box, int fallback) => int.TryParse(box.Text.Trim().Replace("px", ""), out int v) ? v : fallback;
        int l = Read(ZoneLeft, now.Left), t = Read(ZoneTop, now.Top), w = Read(ZoneWidth, now.Width), h = Read(ZoneHeight, now.Height);
        if ((l, t, w, h) == now) return;
        editor.SetSelectedPixels(l, t, w, h);
    }

    void ZoneTaskbar_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!built || loading || ZoneTaskbarChoice.SelectedItem is not ComboBoxItem item) return;
        string tag = (string)item.Tag;
        RunEditorCommand(tag == "" ? "taskbar-none" : "taskbar-" + tag);
    }

    void WindowsTaskbarMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!built || loading || WindowsTaskbarMode.SelectedItem is not ComboBoxItem item) return;
        EditingLayout.WindowsTaskbar = (string)item.Tag;
        RefreshLayoutPanel();
        RefreshTexts();
        ScheduleCommit(0);
    }

    // ---------------------------------------------------------------- screen

    void RefreshMonitors()
    {
        MonitorList.Children.Clear();
        var all = Monitors.GetAll();
        var largest = Monitors.Largest(all);
        var current = Monitors.Select(all, working.Monitor);
        foreach (var m in all.OrderBy(m => m.Bounds.Left))
        {
            var button = new RadioButton
            {
                GroupName = "monitor",
                Margin = new Thickness(0, 4, 0, 8),
                IsChecked = m.Handle == current?.Handle,
                Content = SetupWindow.MonitorContent(m, m.Handle == largest?.Handle),
            };
            System.Windows.Automation.AutomationProperties.SetName(button, Text.Format("Setup.MonitorName", m.Bounds.Width, m.Bounds.Height));
            var monitor = m;
            button.Checked += (_, _) =>
            {
                if (loading) return;
                working.Monitor = new MonitorChoice { Device = monitor.DeviceName, Width = monitor.Bounds.Width, Height = monitor.Bounds.Height };
                RefreshLayoutPanel();
                ScheduleCommit(0);
            };
            MonitorList.Children.Add(button);
        }
        if (current is null && working.Monitor is not null)
        {
            MonitorList.Children.Add(new TextBlock
            {
                Text = Text.Format("Monitor.Missing", working.Monitor.Width, working.Monitor.Height),
                Foreground = (Brush)FindResource("TextFillColorSecondaryBrush"),
                Margin = new Thickness(0, 8, 0, 0),
            });
        }
    }

    // ---------------------------------------------------------------- building the taskbar

    void BuildStyleChoices()
    {
        foreach (var (style, titleKey, textKey) in new[]
        {
            (TaskbarSettings.StyleWindows11, "Bars.StyleWin11", "Bars.StyleWin11Text"),
            (TaskbarSettings.StyleCompact, "Bars.StyleCompact", "Bars.StyleCompactText"),
        })
        {
            var sample = new TaskbarView(preview: true) { Height = 40, Width = 250, ClipToBounds = true };
            var preset = TaskbarSettings.Preset(style);
            preset.Height = 40;
            preset.TaskView = false; // otherwise it doesn't fit in the small preview
            sample.Apply(preset, FreeZone.TaskbarBottom, 40);
            sample.UpdateClock(DateTime.Now);
            sample.UpdateStatus(new StatusInfo(SystemStatus.NetworkKind.Wireless, (0.5f, false), null));
            var frame = new Border
            {
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                Height = 64,
                Width = 250,
                Background = new LinearGradientBrush(Color.FromRgb(0x7A, 0xA7, 0xE6), Color.FromRgb(0x27, 0x40, 0x7E), 45),
                Child = new Border { VerticalAlignment = VerticalAlignment.Bottom, Child = sample },
            };
            var content = new StackPanel { Width = 250 };
            content.Children.Add(frame);
            content.Children.Add(new TextBlock { Text = Text.Get(titleKey), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
            content.Children.Add(new TextBlock { Text = Text.Get(textKey), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("TextFillColorSecondaryBrush") });
            var button = new RadioButton { GroupName = "barstyle", Content = content, Margin = new Thickness(0, 0, 24, 8), VerticalContentAlignment = VerticalAlignment.Top };
            System.Windows.Automation.AutomationProperties.SetName(button, Text.Get(titleKey));
            string chosen = style;
            button.Checked += (_, _) =>
            {
                if (!built || loading) return;
                // Picking a style sets the parts to that style's defaults; after that, everything can be changed separately.
                working.Taskbars = TaskbarSettings.Preset(chosen);
                loading = true;
                try { PopulateTaskbar(); UpdateValueLabels(); }
                finally { loading = false; }
                ScheduleCommit(0);
            };
            StyleChoices.Children.Add(button);
            styleButtons.Add((button, style));
        }
    }

    // ---------------------------------------------------------------- simple settings

    void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!built) return;
        UpdateValueLabels();
        if (loading) return;
        ReadControls();
        if (sender == ZoneGap || sender == EdgeSpace || sender == TaskbarHeight) editor.Load(EditingLayout, AreaFor(EditingLayout), working.Gap, working.Margin, working.Taskbars.Height);
        if (sender == TaskbarHeight) RefreshBarPreview();
        ScheduleCommit(250);
    }

    void Any_Changed(object sender, RoutedEventArgs e)
    {
        if (!built || loading) return;
        ReadControls();
        RefreshBarPreview();
        ScheduleCommit(0);
    }

    void Combo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!built || loading) return;
        ReadControls();
        RefreshBarPreview();
        ScheduleCommit(0);
    }

    void ReadControls()
    {
        working.Divider.Enabled = DividerOn.IsChecked == true;
        working.Divider.Thickness = (int)DividerThickness.Value;
        working.Divider.Opacity = (int)DividerOpacity.Value;
        working.Divider.HideForFullscreen = HideForFullscreen.IsChecked == true;
        working.Gap = (int)ZoneGap.Value;
        working.Margin = (int)EdgeSpace.Value;

        var t = working.Taskbars;
        t.Height = (int)TaskbarHeight.Value;
        t.StartButton = BarStart.IsChecked == true;
        t.Search = BarSearch.IsChecked == true;
        if (BarSearchKind.SelectedItem is ComboBoxItem searchKind) t.SearchBox = (string)searchKind.Tag == "box";
        BarSearchKind.IsEnabled = t.Search;
        t.TaskView = BarTaskView.IsChecked == true;
        t.PinnedApps = BarPinned.IsChecked == true;
        t.ShowTitles = BarTitles.IsChecked == true;
        t.Previews = BarPreviews.IsChecked == true;
        t.SystemIcons = BarSystemIcons.IsChecked == true;
        t.Clock = BarClock.IsChecked == true;
        t.Date = BarDate.IsChecked == true;
        t.ShowDesktop = BarDesktop.IsChecked == true;
        t.Translucent = BarTranslucent.IsChecked == true;
        if (BarAlignment.SelectedItem is ComboBoxItem align) t.Alignment = (string)align.Tag;

        working.NewWindowsToCursorZone = NewWindowsAtCursor.IsChecked == true;
        working.DragRestore = DragRestore.IsChecked == true;
        working.SuppressAnimation = SuppressAnimation.IsChecked == true;
        working.Keyboard.Arrows = KeysArrows.IsChecked == true;
        working.Keyboard.Vertical = KeysVertical.IsChecked == true;
        working.Keyboard.SwitchLayouts = KeysLayouts.IsChecked == true;
    }

    void DividerColor_Changed(object sender, TextChangedEventArgs e)
    {
        if (!built) return;
        string text = DividerColor.Text.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        bool valid = Panewise.Core.Geometry.TryParseColor(text, out _, out _, out _);
        DividerColor.BorderBrush = valid ? null : Brushes.IndianRed;
        if (loading || !valid) return;
        working.Divider.Color = text.ToUpperInvariant();
        ScheduleCommit(150);
    }

    void Paused_Click(object sender, RoutedEventArgs e)
    {
        app.SetPaused(PausedSwitch.IsChecked == true);
        RefreshStatus();
    }

    void Autostart_Click(object sender, RoutedEventArgs e)
    {
        app.ToggleAutostart();
        RefreshStatus();
    }

    void Admin_Click(object sender, RoutedEventArgs e)
    {
        if (!built || loading) return;
        bool wanted = AdminSwitch.IsChecked == true;
        if (commitTimer.IsEnabled) Commit();
        if (!app.SetRunAsAdministrator(wanted)) AdminSwitch.IsChecked = !wanted;
        RefreshStatus();
    }

    void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!built || loading || LanguageChoice.SelectedItem is not ComboBoxItem item) return;
        string choice = (string)item.Tag;
        if (choice == working.Language) return;
        working.Language = choice;
        if (Commit()) Dispatcher.BeginInvoke(() => app.ReopenSettingsForLanguage(this));
    }

    void Wizard_Click(object sender, RoutedEventArgs e) => app.ShowSetup(firstRun: false);
    void SettingsFile_Click(object sender, RoutedEventArgs e) => app.OpenSettingsFile();
    void Logs_Click(object sender, RoutedEventArgs e) => app.OpenLogFolder();
    void GoToLayouts_Click(object sender, RoutedEventArgs e) => ShowPage("PageLayouts");

    void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (resetConfirm is null)
        {
            ResetButton.Content = Text.Get("General.ResetConfirm");
            ResetButton.Appearance = ControlAppearance.Danger;
            resetConfirm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            resetConfirm.Tick += (_, _) => CancelReset();
            resetConfirm.Start();
            return;
        }
        CancelReset();
        working = new AppSettings
        {
            Monitor = working.Monitor,
            Exclusions = [],
            FirstRunCompleted = true,
            Language = working.Language,
            RunAsAdministrator = working.RunAsAdministrator,
        };
        editing = working.GetActiveLayout().Name;
        Populate();
        Commit();
    }

    void CancelReset()
    {
        resetConfirm?.Stop();
        resetConfirm = null;
        ResetButton.Content = Text.Get("General.ResetButton");
        ResetButton.Appearance = ControlAppearance.Secondary;
    }

    // ---------------------------------------------------------------- uitzonderingen

    void RefreshExclusions()
    {
        ExclusionList.Children.Clear();
        NoExclusions.Visibility = working.Exclusions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string name in working.Exclusions.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new SymbolIcon { Symbol = SymbolRegular.AppGeneric24, Margin = new Thickness(0, 0, 10, 0) });
            label.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(label);
            var remove = new Wpf.Ui.Controls.Button { Content = Text.Get("Layouts.Delete"), Icon = new SymbolIcon { Symbol = SymbolRegular.Delete24 } };
            System.Windows.Automation.AutomationProperties.SetName(remove, Text.Format("Apps.RemoveName", name));
            Grid.SetColumn(remove, 1);
            string target = name;
            remove.Click += (_, _) =>
            {
                working.Exclusions.RemoveAll(n => string.Equals(n, target, StringComparison.OrdinalIgnoreCase));
                RefreshExclusions();
                ScheduleCommit(0);
            };
            row.Children.Add(remove);
            ExclusionList.Children.Add(row);
        }
    }

    void AppPicker_DropDownOpened(object? sender, EventArgs e)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        uint own = (uint)Environment.ProcessId;
        Native.EnumWindows((h, _) =>
        {
            if (WindowCatalog.IsTaskbarWindow(h) && Native.ProcessId(h) != own)
            {
                string n = Native.ProcessName(h);
                if (n != "?" && !working.Exclusions.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
            }
            return true;
        }, IntPtr.Zero);
        string text = AppPicker.Text;
        AppPicker.ItemsSource = names.ToList();
        AppPicker.Text = text;
    }

    void AddExclusion_Click(object sender, RoutedEventArgs e)
    {
        string name = EngineOptions.NormalizeProcessName(AppPicker.Text ?? "");
        if (name.Length == 0) return;
        if (!working.Exclusions.Contains(name, StringComparer.OrdinalIgnoreCase)) working.Exclusions.Add(name);
        AppPicker.Text = "";
        RefreshExclusions();
        ScheduleCommit(0);
    }

    // ---------------------------------------------------------------- opslaan

    void ScheduleCommit(int delayMs)
    {
        commitTimer.Stop();
        commitTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, delayMs));
        commitTimer.Start();
    }

    bool Commit()
    {
        commitTimer.Stop();
        var errors = working.Validate();
        if (errors.Count > 0)
        {
            ShowError(string.Join(" ", errors));
            return false;
        }
        ErrorBar.IsOpen = false;
        app.UpdateSettings(working.Clone(), this);
        RefreshStatus();
        return true;
    }

    void ShowError(string message)
    {
        ErrorBar.Message = message + " " + Text.Get("Settings.KeepPrevious");
        ErrorBar.IsOpen = true;
    }

    void OnAppSettingsChanged(AppSettings settings, object? source)
    {
        if (source == this) return;
        working = settings.Clone();
        if (!working.Layouts.Any(l => string.Equals(l.Name, editing, StringComparison.OrdinalIgnoreCase)))
            editing = working.GetActiveLayout().Name;
        Populate();
    }

    // ---------------------------------------------------------------- navigation and fixed parts

    void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem item || PageLayouts is null) return;
        foreach (var page in new FrameworkElement[] { PageLayouts, PageMonitor, PageLook, PageTaskbars, PageBehaviour, PageKeys, PageApps, PageGeneral })
            page.Visibility = page.Name == (string)item.Tag ? Visibility.Visible : Visibility.Collapsed;
        PageScroller.ScrollToTop();
        if ((string)item.Tag == "PageMonitor") { loading = true; RefreshMonitors(); loading = false; }
        if ((string)item.Tag == "PageGeneral" || (string)item.Tag == "PageBehaviour") RefreshStatus();
        if ((string)item.Tag == "PageTaskbars") RefreshBarPreview();
    }

    void BuildFixedKeys()
    {
        string[] keys = ["Keys.WinUp", "Keys.WinDown", "Keys.DoubleClick", "Keys.DragTop", "Keys.DragAway"];
        for (int i = 0; i < keys.Length; i++)
        {
            FixedKeys.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var keysText = new TextBlock { Text = Text.Get(keys[i]), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 16, 4) };
            var what = new TextBlock { Text = Text.Get(keys[i] + "Text"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
            Grid.SetRow(keysText, i);
            Grid.SetRow(what, i);
            Grid.SetColumn(what, 1);
            FixedKeys.Children.Add(keysText);
            FixedKeys.Children.Add(what);
        }
    }

    static ControlTemplate RoundSwatchTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var ellipse = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));
        ellipse.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        ellipse.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        ellipse.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.0);
        template.VisualTree = ellipse;
        return template;
    }
}
