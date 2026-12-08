using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Panewise.Core;
using Geometry = Panewise.Core.Geometry;

namespace Panewise;

/// <summary>
/// Vrije editor voor een indeling. Elk virtueel scherm is een rechthoek die je kunt verslepen en aan de randen en
/// hoeken groter of kleiner maakt. Randen klikken vast op andere vakken, de schermrand en mooie verhoudingen.
/// Een rand die tegen een buurvak ligt, neemt dat buurvak mee; met Shift beweegt alleen het gekozen vak. Alt zet
/// het vastklikken uit.
/// </summary>
sealed class LayoutEditor : Border
{
    const double Pad = 16, Grab = 6, SnapPixels = 9;

    enum Part { None, Move, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

    readonly Grid host = new();
    readonly Canvas canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
    readonly Wpf.Ui.Controls.Button addButton;
    readonly Stack<(List<FreeZone> Zones, int Selected)> undo = new();
    ZoneLayout? layout;
    RECT area = new(0, 0, 2560, 1392);
    int gap, margin, taskbarHeight = 40;
    FreeZone? selected;
    LayoutResult result = LayoutResult.Empty;
    double sx = 1, sy = 1, ox, oy;

    // Slepen
    Part dragPart;
    Point dragStart;
    List<FreeZone>? dragOriginal;
    (List<FreeZone> Zones, int Selected)? pendingUndo;
    List<(int Index, bool Far)> movingX = [], movingY = [];
    bool dragChanged;

    /// <summary>De indeling is gewijzigd. true: klaar (opslaan); false: nog aan het slepen.</summary>
    public event Action<bool>? Changed;
    public event Action? SelectionChanged;
    /// <summary>Gevraagd vanuit het menu of het toetsenbord; de pagina voert het uit zodat knoppen en menu gelijk lopen.</summary>
    public event Action<string>? Command;

    public FreeZone? Selected => selected;
    public int SelectedNumber => selected is null || layout is null ? 0 : layout.Zones.IndexOf(selected) + 1;
    public bool CanUndo => undo.Count > 0;
    public bool CanAdd => layout is not null && layout.ZoneCount < LayoutEditing.MaxZones;
    public bool CanSplit => CanAdd && selected is not null && selected.Width >= 2 * LayoutEditing.MinSize - 1e-9;
    public bool CanSplitRows => CanAdd && selected is not null && selected.Height >= 2 * LayoutEditing.MinSize - 1e-9;
    public bool CanRemove => layout is not null && selected is not null && layout.ZoneCount > 1;
    /// <summary>Het deel van het scherm waar de vakken in liggen (zonder de rand).</summary>
    public RECT Inner => new(area.Left + margin, area.Top + margin, area.Right - margin, area.Bottom - margin);
    /// <summary>Wat er niet klopt aan de indeling (overlap of lege stukken), of leeg.</summary>
    public string Problem { get; private set; } = "";

    bool focusingByMouse;

    public LayoutEditor()
    {
        CornerRadius = new CornerRadius(8);
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        RequestBringIntoView += (_, e) => { if (focusingByMouse || dragOriginal is not null) e.Handled = true; };
        host.Children.Add(canvas);

        addButton = new Wpf.Ui.Controls.Button
        {
            Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Add24, FontSize = 20 },
            Appearance = Wpf.Ui.Controls.ControlAppearance.Primary,
            Width = 40,
            Height = 40,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(20),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 10, 10),
            ToolTip = Text.Get("Editor.AddTip"),
        };
        System.Windows.Automation.AutomationProperties.SetName(addButton, Text.Get("Editor.Add"));
        addButton.Click += (_, _) => Command?.Invoke("toevoegen");
        host.Children.Add(addButton);
        Child = host;

        SizeChanged += (_, _) => Render();
        canvas.MouseLeftButtonDown += OnMouseDown;
        canvas.MouseMove += OnMouseMove;
        canvas.MouseLeftButtonUp += (_, _) => EndDrag();
        canvas.LostMouseCapture += (_, _) => EndDrag();
        canvas.MouseRightButtonUp += OnRightClick;
        KeyDown += OnKeyDown;
    }

    public void Load(ZoneLayout newLayout, RECT newArea, int newGap, int newMargin, int newTaskbarHeight)
    {
        if (!ReferenceEquals(layout, newLayout))
        {
            undo.Clear();
            selected = newLayout.Zones.FirstOrDefault();
        }
        layout = newLayout;
        area = newArea.Width > 0 ? newArea : new RECT(0, 0, 2560, 1392);
        gap = newGap;
        margin = newMargin;
        taskbarHeight = newTaskbarHeight;
        if (selected is null || !layout.Zones.Contains(selected)) selected = layout.Zones.FirstOrDefault();
        Render();
    }

    // ---------------------------------------------------------------- bewerkingen

    (List<FreeZone>, int) State() => (layout!.Zones.Select(z => z.Clone()).ToList(), Math.Max(0, SelectedNumber - 1));

    void Push((List<FreeZone>, int) state)
    {
        undo.Push(state);
        if (undo.Count > 60)
        {
            var keep = undo.Take(60).Reverse().ToList();
            undo.Clear();
            foreach (var k in keep) undo.Push(k);
        }
    }

    void Snapshot() { if (layout is not null) Push(State()); }

    public void AddZone()
    {
        if (!CanAdd) return;
        Snapshot();
        selected = LayoutEditing.Add(layout!, selected, Inner.Width / (double)Math.Max(1, Inner.Height));
        Done();
    }

    public void SplitSelected(bool sideBySide)
    {
        if (!(sideBySide ? CanSplit : CanSplitRows)) return;
        Snapshot();
        selected = LayoutEditing.Split(layout!, selected!, sideBySide);
        Done();
    }

    public void RemoveSelected()
    {
        if (!CanRemove) return;
        Snapshot();
        selected = LayoutEditing.Remove(layout!, selected!) ?? layout!.Zones.FirstOrDefault();
        Done();
    }

    public void SetTaskbar(string? position)
    {
        if (selected is null || selected.Taskbar == position) return;
        Snapshot();
        selected.Taskbar = position;
        Done();
    }

    /// <summary>Zet het gekozen vak op een plek en grootte in pixels, gemeten vanaf de linkerbovenhoek van het verdeelde gebied.</summary>
    public void SetSelectedPixels(int left, int top, int width, int height)
    {
        if (selected is null) return;
        var inner = Inner;
        double l = Math.Clamp(left / (double)inner.Width, 0, 1 - LayoutEditing.MinSize);
        double t = Math.Clamp(top / (double)inner.Height, 0, 1 - LayoutEditing.MinSize);
        double r = Math.Clamp((left + width) / (double)inner.Width, l + LayoutEditing.MinSize, 1);
        double b = Math.Clamp((top + height) / (double)inner.Height, t + LayoutEditing.MinSize, 1);
        Snapshot();
        selected.SetEdges(l, t, r, b);
        Done();
    }

    /// <summary>Plek en grootte van het gekozen vak in pixels (zonder de tussenruimte).</summary>
    public (int Left, int Top, int Width, int Height) SelectedPixels
    {
        get
        {
            if (selected is null) return default;
            var inner = Inner;
            int l = (int)Math.Round(selected.X * inner.Width), t = (int)Math.Round(selected.Y * inner.Height);
            int r = (int)Math.Round(selected.Right * inner.Width), b = (int)Math.Round(selected.Bottom * inner.Height);
            return (l, t, r - l, b - t);
        }
    }

    public void Undo()
    {
        if (layout is null || undo.Count == 0) return;
        var (zones, index) = undo.Pop();
        layout.Zones = zones;
        selected = zones.Count == 0 ? null : zones[Math.Clamp(index, 0, zones.Count - 1)];
        Done();
    }

    public void SelectNext(int step)
    {
        if (layout is null || layout.ZoneCount == 0) return;
        int i = (SelectedNumber - 1 + step + layout.ZoneCount) % layout.ZoneCount;
        Select(layout.Zones[i]);
    }

    void Done()
    {
        Render();
        Changed?.Invoke(true);
        SelectionChanged?.Invoke();
    }

    void Select(FreeZone zone)
    {
        if (ReferenceEquals(selected, zone)) return;
        selected = zone;
        Render();
        SelectionChanged?.Invoke();
    }

    // ---------------------------------------------------------------- tekenen

    double FX(Point p) => (p.X - ox) / sx;
    double FY(Point p) => (p.Y - oy) / sy;

    public void Render()
    {
        canvas.Children.Clear();
        addButton.IsEnabled = CanAdd;
        if (layout is null || ActualWidth < 40 || ActualHeight < 40) return;
        result = Geometry.Compute(area, layout, gap, margin, taskbarHeight);
        var inner = Inner;

        double w = ActualWidth - 2 * Pad, h = ActualHeight - 2 * Pad;
        double scale = Math.Min(w / inner.Width, h / inner.Height);
        sx = inner.Width * scale;
        sy = inner.Height * scale;
        ox = Pad + (w - sx) / 2;
        oy = Pad + (h - sy) / 2;

        // Het scherm zelf; lege stukken zijn gearceerd.
        var screen = new Rectangle
        {
            Width = sx + 8,
            Height = sy + 8,
            RadiusX = 8,
            RadiusY = 8,
            Fill = Hatch((Brush)FindResource("ControlFillColorSecondaryBrush")),
            Stroke = (Brush)FindResource("ControlStrokeColorDefaultBrush"),
            StrokeThickness = 1,
        };
        Canvas.SetLeft(screen, ox - 4);
        Canvas.SetTop(screen, oy - 4);
        canvas.Children.Add(screen);

        for (int i = 0; i < layout.Zones.Count; i++)
            if (!ReferenceEquals(layout.Zones[i], selected)) canvas.Children.Add(ZoneVisual(i));
        if (selected is not null) canvas.Children.Add(ZoneVisual(layout.Zones.IndexOf(selected)));

        var overlaps = LayoutEditing.Overlaps(layout.Zones);
        foreach (var (a, b) in overlaps)
        {
            var za = layout.Zones[a - 1];
            var zb = layout.Zones[b - 1];
            double l = Math.Max(za.X, zb.X), t = Math.Max(za.Y, zb.Y), r = Math.Min(za.Right, zb.Right), bt = Math.Min(za.Bottom, zb.Bottom);
            var o = new Rectangle
            {
                Width = (r - l) * sx,
                Height = (bt - t) * sy,
                Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xE5, 0x48, 0x4D)),
                Stroke = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)),
                StrokeDashArray = [3, 2],
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(o, ox + l * sx);
            Canvas.SetTop(o, oy + t * sy);
            canvas.Children.Add(o);
        }

        if (selected is not null) AddHandles(selected);

        double empty = LayoutEditing.EmptyShare(layout.Zones, 60);
        Problem = overlaps.Count > 0
            ? Text.Format("Editor.Overlap", string.Join(", ", overlaps.Select(o => $"{o.A} + {o.B}")))
            : empty >= 0.01 ? Text.Format("Editor.Empty", Math.Round(empty * 100)) : "";
    }

    static Brush Hatch(Brush background)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(background, null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
        group.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), 1.2),
            new LineGeometry(new Point(0, 10), new Point(10, 0))));
        return new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 10), ViewportUnits = BrushMappingMode.Absolute };
    }

    UIElement ZoneVisual(int index)
    {
        var zone = layout!.Zones[index];
        var info = result.Zones[index];
        bool isSelected = ReferenceEquals(zone, selected);
        const double inset = 2;
        double width = Math.Max(4, zone.Width * sx - 2 * inset), height = Math.Max(4, zone.Height * sy - 2 * inset);

        var grid = new Grid();
        if (info.Taskbar is { } bar)
        {
            grid.Children.Add(new Border
            {
                Height = Math.Clamp(bar.Height / (double)Math.Max(1, info.Full.Height) * height, 4, Math.Max(4, height / 2)),
                Background = LayoutVisuals.TaskbarFill,
                VerticalAlignment = info.TaskbarPosition == FreeZone.TaskbarTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                CornerRadius = info.TaskbarPosition == FreeZone.TaskbarTop ? new CornerRadius(5, 5, 0, 0) : new CornerRadius(0, 0, 5, 5),
            });
        }
        var label = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        label.Children.Add(new TextBlock
        {
            Text = (index + 1).ToString(),
            FontSize = Math.Clamp(Math.Min(width, height) / 4, 12, 34),
            FontWeight = FontWeights.SemiBold,
            Foreground = LayoutVisuals.Accent,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        if (width > 90 && height > 60)
        {
            label.Children.Add(new TextBlock
            {
                Text = $"{info.Window.Width} × {info.Window.Height}",
                FontSize = 11,
                Foreground = LayoutVisuals.AccentText,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
        }
        grid.Children.Add(label);

        var cell = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(6),
            Background = isSelected ? LayoutVisuals.AccentLight : LayoutVisuals.AccentSoft,
            BorderBrush = LayoutVisuals.Accent,
            BorderThickness = new Thickness(isSelected ? 2.5 : 1.2),
            Child = grid,
            ClipToBounds = true,
        };
        System.Windows.Automation.AutomationProperties.SetName(cell, Text.Format("Editor.ZoneName", index + 1, info.Window.Width, info.Window.Height));
        Canvas.SetLeft(cell, ox + zone.X * sx + inset);
        Canvas.SetTop(cell, oy + zone.Y * sy + inset);
        return cell;
    }

    void AddHandles(FreeZone z)
    {
        double l = ox + z.X * sx, t = oy + z.Y * sy, r = ox + z.Right * sx, b = oy + z.Bottom * sy;
        foreach (var (x, y) in new[] { (l, t), ((l + r) / 2, t), (r, t), (r, (t + b) / 2), (r, b), ((l + r) / 2, b), (l, b), (l, (t + b) / 2) })
        {
            var handle = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = Brushes.White,
                Stroke = LayoutVisuals.Accent,
                StrokeThickness = 2,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(handle, x - 5);
            Canvas.SetTop(handle, y - 5);
            canvas.Children.Add(handle);
        }
    }

    // ---------------------------------------------------------------- muis

    (Part Part, FreeZone? Zone) HitTest(Point p)
    {
        if (layout is null) return (Part.None, null);
        double fx = FX(p), fy = FY(p), gx = Grab / sx, gy = Grab / sy;
        var order = new List<FreeZone>();
        if (selected is not null) order.Add(selected);
        for (int i = layout.Zones.Count - 1; i >= 0; i--)
            if (!ReferenceEquals(layout.Zones[i], selected)) order.Add(layout.Zones[i]);

        foreach (var z in order)
        {
            // Het gekozen vak heeft grotere grepen op de hoeken.
            double cx = ReferenceEquals(z, selected) ? gx * 1.6 : gx, cy = ReferenceEquals(z, selected) ? gy * 1.6 : gy;
            if (fx < z.X - cx || fx > z.Right + cx || fy < z.Y - cy || fy > z.Bottom + cy) continue;
            bool l = Math.Abs(fx - z.X) <= cx, r = Math.Abs(fx - z.Right) <= cx, t = Math.Abs(fy - z.Y) <= cy, b = Math.Abs(fy - z.Bottom) <= cy;
            if (t && l) return (Part.TopLeft, z);
            if (t && r) return (Part.TopRight, z);
            if (b && l) return (Part.BottomLeft, z);
            if (b && r) return (Part.BottomRight, z);
            bool insideY = fy >= z.Y && fy <= z.Bottom, insideX = fx >= z.X && fx <= z.Right;
            if (insideY && Math.Abs(fx - z.X) <= gx) return (Part.Left, z);
            if (insideY && Math.Abs(fx - z.Right) <= gx) return (Part.Right, z);
            if (insideX && Math.Abs(fy - z.Y) <= gy) return (Part.Top, z);
            if (insideX && Math.Abs(fy - z.Bottom) <= gy) return (Part.Bottom, z);
            if (insideX && insideY) return (Part.Move, z);
        }
        return (Part.None, null);
    }

    static Cursor CursorFor(Part part) => part switch
    {
        Part.Move => Cursors.SizeAll,
        Part.Left or Part.Right => Cursors.SizeWE,
        Part.Top or Part.Bottom => Cursors.SizeNS,
        Part.TopLeft or Part.BottomRight => Cursors.SizeNWSE,
        Part.TopRight or Part.BottomLeft => Cursors.SizeNESW,
        _ => Cursors.Arrow,
    };

    void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Focus zonder dat de pagina eronder verschuift: anders springt wat je net aanklikte onder de muis vandaan.
        focusingByMouse = true;
        try { Focus(); }
        finally { focusingByMouse = false; }
        if (layout is null) return;
        var p = e.GetPosition(canvas);
        var (part, zone) = HitTest(p);
        if (zone is null)
        {
            if (e.ClickCount == 2) Command?.Invoke("toevoegen");
            return;
        }
        if (!ReferenceEquals(zone, selected)) { selected = zone; SelectionChanged?.Invoke(); }

        bool alone = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int index = layout.Zones.IndexOf(zone);
        movingX = part switch
        {
            Part.Left or Part.TopLeft or Part.BottomLeft => Linked(index, true, false, !alone),
            Part.Right or Part.TopRight or Part.BottomRight => Linked(index, true, true, !alone),
            _ => [],
        };
        movingY = part switch
        {
            Part.Top or Part.TopLeft or Part.TopRight => Linked(index, false, false, !alone),
            Part.Bottom or Part.BottomLeft or Part.BottomRight => Linked(index, false, true, !alone),
            _ => [],
        };
        pendingUndo = State();
        dragOriginal = layout.Zones.Select(z => z.Clone()).ToList();
        dragPart = part;
        dragStart = p;
        dragChanged = false;
        canvas.CaptureMouse();
        Render();
        e.Handled = true;
    }

    /// <summary>
    /// De randen die meebewegen met één rand van een vak: randen van andere vakken op dezelfde lijn die er
    /// (via elkaar) tegenaan liggen. Zo blijft een aaneengesloten indeling aaneengesloten.
    /// </summary>
    List<(int Index, bool Far)> Linked(int index, bool vertical, bool far, bool linked)
    {
        var zones = layout!.Zones;
        var z = zones[index];
        double v = Edge(z, vertical, far);
        var list = new List<(int, bool)> { (index, far) };
        if (!linked) return list;
        double s = vertical ? z.Y : z.X, e = vertical ? z.Bottom : z.Right;
        for (bool grew = true; grew;)
        {
            grew = false;
            for (int i = 0; i < zones.Count; i++)
                foreach (bool side in new[] { false, true })
                {
                    if (list.Contains((i, side))) continue;
                    var n = zones[i];
                    if (Math.Abs(Edge(n, vertical, side) - v) > LayoutEditing.Same) continue;
                    double ns = vertical ? n.Y : n.X, ne = vertical ? n.Bottom : n.Right;
                    if (Math.Min(e, ne) - Math.Max(s, ns) <= LayoutEditing.Same) continue;
                    list.Add((i, side));
                    s = Math.Min(s, ns);
                    e = Math.Max(e, ne);
                    grew = true;
                }
        }
        return list;
    }

    static double Edge(FreeZone z, bool vertical, bool far) => vertical ? (far ? z.Right : z.X) : (far ? z.Bottom : z.Y);

    void OnMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(canvas);
        if (dragPart == Part.None || dragOriginal is null || layout is null || selected is null)
        {
            canvas.Cursor = CursorFor(HitTest(p).Part);
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
        if (!dragChanged && Math.Abs(p.X - dragStart.X) < 3 && Math.Abs(p.Y - dragStart.Y) < 3) return;
        dragChanged = true;
        double dx = (p.X - dragStart.X) / sx, dy = (p.Y - dragStart.Y) / sy;
        bool snap = !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

        // Steeds opnieuw vanaf de begintoestand rekenen, zodat afronding zich niet opstapelt.
        for (int i = 0; i < layout.Zones.Count; i++)
        {
            var o = dragOriginal[i];
            layout.Zones[i].SetEdges(o.X, o.Y, o.Right, o.Bottom);
        }

        if (dragPart == Part.Move) MoveSelected(dx, dy, snap);
        else
        {
            if (movingX.Count > 0) MoveEdges(movingX, true, dx, snap);
            if (movingY.Count > 0) MoveEdges(movingY, false, dy, snap);
        }
        Render();
        Changed?.Invoke(false);
    }

    IEnumerable<double> Anchors(bool vertical, Func<int, bool, bool> skip)
    {
        foreach (double f in LayoutEditing.NiceFractions) yield return f;
        for (int i = 0; i < layout!.Zones.Count; i++)
            foreach (bool far in new[] { false, true })
                if (!skip(i, far)) yield return Edge(dragOriginal![i], vertical, far);
    }

    void MoveEdges(List<(int Index, bool Far)> edges, bool vertical, double delta, bool snap)
    {
        var (first, firstFar) = edges[0];
        double v = Edge(dragOriginal![first], vertical, firstFar) + delta;
        if (snap) v = LayoutEditing.Snap(v, Anchors(vertical, (i, far) => edges.Contains((i, far))), SnapPixels / (vertical ? sx : sy));
        double min = 0, max = 1;
        foreach (var (i, far) in edges)
        {
            var o = dragOriginal[i];
            if (far) min = Math.Max(min, Edge(o, vertical, false) + LayoutEditing.MinSize);
            else max = Math.Min(max, Edge(o, vertical, true) - LayoutEditing.MinSize);
        }
        if (min > max) return;
        v = Math.Clamp(v, min, max);
        foreach (var (i, far) in edges)
        {
            var z = layout!.Zones[i];
            if (vertical) z.SetEdges(far ? z.X : v, z.Y, far ? v : z.Right, z.Bottom);
            else z.SetEdges(z.X, far ? z.Y : v, z.Right, far ? v : z.Bottom);
        }
    }

    void MoveSelected(double dx, double dy, bool snap)
    {
        int index = layout!.Zones.IndexOf(selected!);
        var o = dragOriginal![index];
        double x = Position(o.X, o.Width, dx, true, index, snap);
        double y = Position(o.Y, o.Height, dy, false, index, snap);
        selected!.SetEdges(x, y, x + o.Width, y + o.Height);
    }

    double Position(double start, double size, double delta, bool vertical, int index, bool snap)
    {
        double near = start + delta;
        if (snap)
        {
            double threshold = SnapPixels / (vertical ? sx : sy);
            var anchors = Anchors(vertical, (i, _) => i == index).ToList();
            double a = LayoutEditing.Snap(near, anchors, threshold);
            double b = LayoutEditing.Snap(near + size, anchors, threshold) - size;
            bool aSnapped = a != near, bSnapped = Math.Abs(b - near) > 1e-12;
            if (aSnapped && bSnapped) near = Math.Abs(a - near) <= Math.Abs(b - near) ? a : b;
            else if (aSnapped) near = a;
            else if (bSnapped) near = b;
        }
        return Math.Clamp(near, 0, 1 - size);
    }

    void EndDrag()
    {
        if (dragPart == Part.None) return;
        dragPart = Part.None;
        if (canvas.IsMouseCaptured) canvas.ReleaseMouseCapture();
        if (dragChanged && pendingUndo is { } state) Push(state);
        pendingUndo = null;
        dragOriginal = null;
        Render();
        if (dragChanged) Changed?.Invoke(true);
        SelectionChanged?.Invoke();
        dragChanged = false;
    }

    void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        var (_, zone) = HitTest(e.GetPosition(canvas));
        if (zone is not null) Select(zone);
        var menu = new ContextMenu { PlacementTarget = canvas };
        void Add(string key, string command, bool enabled = true, bool isChecked = false)
        {
            var item = new MenuItem { Header = Text.Get(key), IsEnabled = enabled, IsChecked = isChecked };
            item.Click += (_, _) => Command?.Invoke(command);
            menu.Items.Add(item);
        }
        Add("Editor.Add", "toevoegen", CanAdd);
        if (zone is not null)
        {
            Add("Editor.SplitColumns", "naast", CanSplit);
            Add("Editor.SplitRows", "onder", CanSplitRows);
            menu.Items.Add(new Separator());
            Add("Editor.NoTaskbar", "taakbalk-geen", true, selected?.Taskbar is null);
            Add("Editor.TaskbarBottom", "taakbalk-onder", true, selected?.Taskbar == FreeZone.TaskbarBottom);
            Add("Editor.TaskbarTop", "taakbalk-boven", true, selected?.Taskbar == FreeZone.TaskbarTop);
            menu.Items.Add(new Separator());
            Add("Editor.Remove", "verwijderen", CanRemove);
        }
        menu.IsOpen = true;
        e.Handled = true;
    }

    // ---------------------------------------------------------------- toetsenbord

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        switch (e.Key)
        {
            case Key.Delete: Command?.Invoke("verwijderen"); break;
            case Key.Z when mods == ModifierKeys.Control: Command?.Invoke("ongedaan"); break;
            case Key.Insert or Key.OemPlus or Key.Add: Command?.Invoke("toevoegen"); break;
            case Key.PageDown: SelectNext(1); break;
            case Key.PageUp: SelectNext(-1); break;
            case Key.Left or Key.Right or Key.Up or Key.Down when selected is not null:
                Nudge(e.Key, mods.HasFlag(ModifierKeys.Shift), mods.HasFlag(ModifierKeys.Control));
                break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Pijltjes verschuiven het gekozen vak; met Shift maak je het groter of kleiner; Ctrl gaat per pixel.</summary>
    void Nudge(Key key, bool resize, bool fine)
    {
        bool horizontal = key is Key.Left or Key.Right;
        double step = fine ? 1.0 / Math.Max(1, horizontal ? Inner.Width : Inner.Height) : 0.01;
        double dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
        double dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
        var z = selected!;
        Snapshot();
        if (resize)
        {
            double r = Math.Clamp(z.Right + dx, z.X + LayoutEditing.MinSize, 1);
            double b = Math.Clamp(z.Bottom + dy, z.Y + LayoutEditing.MinSize, 1);
            z.SetEdges(z.X, z.Y, r, b);
        }
        else
        {
            double x = Math.Clamp(z.X + dx, 0, 1 - z.Width), y = Math.Clamp(z.Y + dy, 0, 1 - z.Height);
            z.SetEdges(x, y, x + z.Width, y + z.Height);
        }
        Done();
    }
}
