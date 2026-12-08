using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Panewise.Core;

namespace Panewise;

/// <summary>
/// Het venster van een eigen taakbalk voor één virtueel scherm. Krijgt nooit de focus, net als de Windows-taakbalk,
/// en is doorschijnend (acrylic) zoals in Windows 11 als dat aan staat.
/// </summary>
sealed class ZoneTaskbar : Window
{
    static readonly IntPtr HWND_TOPMOST = new(-1);

    readonly TaskbarView view = new();
    IntPtr handle;
    RECT bounds;
    TaskbarSettings settings = new();

    public string Position { get; private set; } = FreeZone.TaskbarBottom;
    public TaskbarView View => view;

    public ZoneTaskbar()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Title = "Panewise taakbalk";
        Background = Brushes.Transparent;
        Content = view;

        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
            if (HwndSource.FromHwnd(handle) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
            var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(handle, ref margins);
            ApplyBackground();
            ApplyBounds();
        };
        Closed += (_, _) => view.Shutdown();
    }

    public void Place(RECT rect, string position, TaskbarSettings s)
    {
        bounds = rect;
        Position = position;
        settings = s;
        double scale = VisualTreeHelper.GetDpi(view).DpiScaleY;
        view.Apply(s, position, (int)Math.Round(rect.Height / Math.Max(0.5, scale)));
        if (handle != IntPtr.Zero)
        {
            ApplyBackground();
            ApplyBounds();
        }
    }

    void ApplyBackground()
    {
        var tint = view.Tint;
        bool acrylic = settings.Translucent && SystemStatus.SetAcrylic(handle, tint, true);
        if (!acrylic) SystemStatus.SetAcrylic(handle, tint, false);
        view.Background = acrylic ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(tint.R, tint.G, tint.B));
    }

    void ApplyBounds() =>
        Native.SetWindowPos(handle, HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

    [StructLayout(LayoutKind.Sequential)]
    struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
}

/// <summary>
/// Voorbeelden van vensters boven een taakbalkknop, met een live miniatuur van elk venster (via DWM), de titel en
/// een sluitknop. Zonder voorbeelden alleen de titels. Krijgt geen focus.
/// </summary>
sealed class ThumbnailPopup : Window, IDisposable
{
    const double ThumbWidth = 220, ThumbHeight = 128;
    static readonly IntPtr HWND_TOPMOST = new(-1);

    readonly StackPanel cards = new() { Orientation = Orientation.Horizontal };
    readonly Border frame;
    readonly List<IntPtr> thumbs = [];
    readonly List<(FrameworkElement Area, IntPtr Source)> pending = [];
    IntPtr handle;
    FrameworkElement? anchor;
    bool above, light;
    Brush text = Brushes.Black, hover = Brushes.Transparent;

    public string? Key { get; private set; }
    public IReadOnlyList<IntPtr> Handles { get; private set; } = [];
    public bool FromClick { get; private set; }
    public event Action<IntPtr>? Chosen, CloseRequested;

    public ThumbnailPopup()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Panewise voorbeeld";
        Background = Brushes.Transparent;
        Left = -32000;
        Top = -32000;
        frame = new Border { Padding = new Thickness(6), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = cards };
        Content = frame;
        UseLayoutRounding = true;

        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
            if (HwndSource.FromHwnd(handle) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
            SystemStatus.RoundCorners(handle);
        };
    }

    void ApplyTheme(bool isLight)
    {
        light = isLight;
        var tint = isLight ? Color.FromArgb(0xEB, 0xF6, 0xF6, 0xF6) : Color.FromArgb(0xEB, 0x2B, 0x2B, 0x2B);
        bool acrylic = handle != IntPtr.Zero && SystemStatus.SetAcrylic(handle, tint, true);
        frame.Background = acrylic ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(tint.R, tint.G, tint.B));
        frame.BorderBrush = new SolidColorBrush(isLight ? Color.FromArgb(0x24, 0, 0, 0) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        text = new SolidColorBrush(isLight ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White);
        hover = new SolidColorBrush(isLight ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    }

    /// <summary>De vensters van een app tonen boven (of onder) de knop.</summary>
    public void Open(BarItem item, FrameworkElement anchorElement, bool showAbove, bool thumbnails, bool isLight, bool fromClick)
    {
        Unregister();
        Key = item.Key;
        Handles = item.Windows.Select(w => w.Handle).ToList();
        FromClick = fromClick;
        anchor = anchorElement;
        above = showAbove;
        EnsureHandle();
        ApplyTheme(isLight);
        cards.Children.Clear();
        cards.Orientation = thumbnails ? Orientation.Horizontal : Orientation.Vertical;
        var icon = Shell.AppImage(item.Identity, item.Pin, item.Windows[0].Handle);
        foreach (var w in item.Windows) cards.Children.Add(Card(w, icon, thumbnails));
        ShowAndPlace();
    }

    /// <summary>Alleen een naam, bijvoorbeeld van een vastgemaakte app die niet draait.</summary>
    public void OpenName(BarItem item, FrameworkElement anchorElement, bool showAbove, bool isLight)
    {
        Unregister();
        Key = item.Key;
        Handles = [];
        FromClick = false;
        anchor = anchorElement;
        above = showAbove;
        EnsureHandle();
        ApplyTheme(isLight);
        cards.Children.Clear();
        cards.Children.Add(new TextBlock { Text = item.Name, Foreground = text, Margin = new Thickness(8, 4, 8, 4), FontSize = 12 });
        ShowAndPlace();
    }

    void EnsureHandle()
    {
        if (handle == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
    }

    FrameworkElement Card(TaskWindow w, ImageSource? icon, bool thumbnails)
    {
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 6), LastChildFill = true };
        var close = new Button
        {
            Content = new TextBlock { Text = "", FontFamily = SystemStatus.IconFont, FontSize = 10, Foreground = text },
            Width = 26,
            Height = 22,
            Focusable = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Opacity = 0,
            ToolTip = Text.Get("Bar.CloseWindow"),
            Template = CloseTemplate(),
        };
        System.Windows.Automation.AutomationProperties.SetName(close, Text.Get("Bar.CloseWindow"));
        close.Click += (_, e) => { CloseRequested?.Invoke(w.Handle); e.Handled = true; };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        if (icon is not null)
        {
            var image = new Image { Source = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(image, Dock.Left);
            header.Children.Add(image);
        }
        header.Children.Add(new TextBlock
        {
            Text = w.Title,
            Foreground = text,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = thumbnails ? ThumbWidth - 50 : 320,
        });

        var panel = new StackPanel();
        panel.Children.Add(header);
        if (thumbnails)
        {
            var area = new Border { Width = ThumbWidth, Height = ThumbHeight, Background = Brushes.Transparent };
            if (w.IsMinimized && icon is not null)
                area.Child = new Image { Source = icon, Width = 48, Height = 48, Opacity = 0.9 };
            else pending.Add((area, w.Handle));
            panel.Children.Add(area);
        }

        var card = new Border
        {
            Padding = new Thickness(8, 6, 6, 8),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Child = panel,
            Cursor = Cursors.Hand,
            MinWidth = thumbnails ? 0 : 240,
        };
        System.Windows.Automation.AutomationProperties.SetName(card, w.Title);
        card.MouseEnter += (_, _) => { card.Background = hover; close.Opacity = 1; };
        card.MouseLeave += (_, _) => { card.Background = Brushes.Transparent; close.Opacity = 0; };
        card.MouseLeftButtonUp += (_, _) => Chosen?.Invoke(w.Handle);
        return card;
    }

    void ShowAndPlace()
    {
        if (!IsVisible) Show();
        UpdateLayout();
        if (anchor is null || PresentationSource.FromVisual(anchor) is null) { Dismiss(); return; }
        var source = PresentationSource.FromVisual(this);
        double sx = source?.CompositionTarget.TransformToDevice.M11 ?? 1, sy = source?.CompositionTarget.TransformToDevice.M22 ?? 1;
        int w = (int)Math.Ceiling(ActualWidth * sx), h = (int)Math.Ceiling(ActualHeight * sy);
        var origin = anchor.PointToScreen(new Point(0, 0));
        var far = anchor.PointToScreen(new Point(anchor.ActualWidth, anchor.ActualHeight));
        int centerX = (int)Math.Round((origin.X + far.X) / 2);
        int gap = (int)Math.Round(10 * sy);
        int y = above ? (int)Math.Round(origin.Y) - h - gap : (int)Math.Round(far.Y) + gap;
        var screen = Native.MonitorBoundsAt(new POINT(centerX, (int)Math.Round(origin.Y)));
        int x = Math.Clamp(centerX - w / 2, screen.Left + 4, Math.Max(screen.Left + 4, screen.Right - w - 4));
        y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - h));
        Native.SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        Register(sx, sy);
    }

    void Register(double sx, double sy)
    {
        foreach (var (area, sourceWindow) in pending)
        {
            if (!Native.IsWindow(sourceWindow) || DwmRegisterThumbnail(handle, sourceWindow, out IntPtr thumb) != 0) continue;
            thumbs.Add(thumb);
            if (DwmQueryThumbnailSourceSize(thumb, out SIZE size) != 0 || size.cx <= 0 || size.cy <= 0) continue;
            var p = area.TransformToAncestor(this).Transform(new Point(0, 0));
            double aw = area.ActualWidth * sx, ah = area.ActualHeight * sy;
            double scale = Math.Min(1, Math.Min(aw / size.cx, ah / size.cy));
            int tw = (int)(size.cx * scale), th = (int)(size.cy * scale);
            int left = (int)Math.Round(p.X * sx + (aw - tw) / 2), top = (int)Math.Round(p.Y * sy + (ah - th) / 2);
            var props = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = 0x1 | 0x8 | 0x10, // bestemming, zichtbaar, alleen client-gebied: nee
                rcDestination = new RECT(left, top, left + tw, top + th),
                fVisible = 1,
                fSourceClientAreaOnly = 0,
            };
            DwmUpdateThumbnailProperties(thumb, ref props);
        }
        pending.Clear();
    }

    void Unregister()
    {
        foreach (var t in thumbs) DwmUnregisterThumbnail(t);
        thumbs.Clear();
        pending.Clear();
    }

    /// <summary>Verbergen (het venster blijft bestaan voor de volgende keer).</summary>
    public void Dismiss()
    {
        Unregister();
        Key = null;
        Handles = [];
        FromClick = false;
        if (IsVisible) Hide();
    }

    public void Dispose()
    {
        Unregister();
        Close();
    }

    static ControlTemplate? closeTemplate;

    static ControlTemplate CloseTemplate()
    {
        if (closeTemplate is not null) return closeTemplate;
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "Bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)), "Bg"));
        template.Triggers.Add(hover);
        closeTemplate = template;
        return template;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags;
        public RECT rcDestination;
        public RECT rcSource;
        public byte opacity;
        public int fVisible;
        public int fSourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref DWM_THUMBNAIL_PROPERTIES properties);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out SIZE size);
}

/// <summary>Beheert de eigen taakbalken: één per virtueel scherm dat er een heeft.</summary>
sealed class ZoneTaskbarManager : IDisposable
{
    readonly List<(int Zone, ZoneTaskbar Bar)> bars = new();
    readonly DispatcherTimer clockTimer, statusTimer;
    readonly Dictionary<IntPtr, long> firstSeen = new();
    long sequence;
    IntPtr monitor;
    IReadOnlyList<RECT> zones = [];
    StatusInfo status = new(SystemStatus.NetworkKind.None, null, null);

    public ZoneTaskbarManager()
    {
        clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clockTimer.Tick += (_, _) => { var now = DateTime.Now; foreach (var (_, bar) in bars) bar.View.UpdateClock(now); };
        statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        statusTimer.Tick += (_, _) => RefreshStatus();
    }

    public bool Any => bars.Count > 0;

    /// <summary>Taakbalken passend maken bij de indeling; zonder actieve indeling verdwijnen ze.</summary>
    public void Update(EngineLayout layout, TaskbarSettings settings, bool visible)
    {
        var wanted = visible && layout.Active
            ? layout.Result.Zones.Select((z, i) => (Zone: i, Info: z)).Where(z => z.Info.Taskbar is not null).ToList()
            : [];
        while (bars.Count > wanted.Count)
        {
            bars[^1].Bar.Close();
            bars.RemoveAt(bars.Count - 1);
        }
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i >= bars.Count) bars.Add((wanted[i].Zone, new ZoneTaskbar()));
            var bar = bars[i].Bar;
            bars[i] = (wanted[i].Zone, bar);
            if (!bar.IsVisible) bar.Show();
            bar.Place(wanted[i].Info.Taskbar!.Value, wanted[i].Info.TaskbarPosition!, settings);
            bar.View.UpdateClock(DateTime.Now);
        }
        monitor = layout.Monitor?.Handle ?? IntPtr.Zero;
        zones = layout.Zones;
        if (bars.Count > 0)
        {
            clockTimer.Start();
            statusTimer.Start();
            RefreshStatus();
            RefreshWindows();
        }
        else
        {
            clockTimer.Stop();
            statusTimer.Stop();
        }
    }

    /// <summary>Alle balken sluiten, zodat de volgende Update ze opnieuw opbouwt (bijvoorbeeld in een andere taal).</summary>
    public void Rebuild()
    {
        foreach (var (_, bar) in bars) bar.Close();
        bars.Clear();
    }

    public void RefreshWindows()
    {
        if (bars.Count == 0) return;
        var all = WindowCatalog.Snapshot(monitor, zones);
        var alive = all.Select(w => w.Handle).ToHashSet();
        foreach (var gone in firstSeen.Keys.Where(h => !alive.Contains(h)).ToList()) firstSeen.Remove(gone);
        foreach (var w in all) if (!firstSeen.ContainsKey(w.Handle)) firstSeen[w.Handle] = ++sequence;
        Shell.Prune(alive);
        var ordered = all.OrderBy(w => firstSeen[w.Handle]).ToList();
        foreach (var (zone, bar) in bars)
            bar.View.SetWindows(ordered.Where(w => w.Zone == zone).ToList());
    }

    void RefreshStatus()
    {
        status = new StatusInfo(SystemStatus.Network(), SystemStatus.Volume(), SystemStatus.Battery());
        foreach (var (_, bar) in bars) bar.View.UpdateStatus(status);
    }

    public void Dispose()
    {
        clockTimer.Stop();
        statusTimer.Stop();
        foreach (var (_, bar) in bars) bar.Close();
        bars.Clear();
    }
}
