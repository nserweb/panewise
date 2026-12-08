using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Panewise.Core;
using Geometry = Panewise.Core.Geometry;

namespace Panewise;

/// <summary>Gedeelde kleuren en kleine voorbeeldplaatjes van indelingen.</summary>
static class LayoutVisuals
{
    public static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x5B, 0xDB)));
    public static readonly Brush AccentLight = Freeze(new SolidColorBrush(Color.FromRgb(0xC9, 0xD5, 0xFF)));
    public static readonly Brush AccentSoft = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xEA, 0xFF)));
    public static readonly Brush AccentText = Freeze(new SolidColorBrush(Color.FromRgb(0x4A, 0x55, 0x80)));
    public static readonly Brush TaskbarFill = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x3A)));

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>Klein voorbeeld van een indeling, met de eigen taakbalken als donkere strook.</summary>
    public static FrameworkElement Preview(ZoneLayout layout, double width, double height, bool selected = false)
    {
        var area = new RECT(0, 0, 1600, (int)Math.Round(1600 * height / width));
        var result = Geometry.Compute(area, layout, 24, 0, 90);
        double scale = width / area.Width;
        var canvas = new Canvas { Width = width, Height = height, ClipToBounds = true };
        foreach (var z in result.Zones)
        {
            var cell = new Border
            {
                Width = Math.Max(2, z.Full.Width * scale),
                Height = Math.Max(2, z.Full.Height * scale),
                CornerRadius = new CornerRadius(3),
                Background = selected ? AccentLight : AccentSoft,
                BorderBrush = Accent,
                BorderThickness = new Thickness(1.2),
                ClipToBounds = true,
            };
            if (z.Taskbar is { } bar)
            {
                var strip = new Border
                {
                    Height = Math.Max(3, bar.Height * scale),
                    Background = TaskbarFill,
                    VerticalAlignment = z.TaskbarPosition == FreeZone.TaskbarTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                    CornerRadius = z.TaskbarPosition == FreeZone.TaskbarTop ? new CornerRadius(2, 2, 0, 0) : new CornerRadius(0, 0, 2, 2),
                };
                cell.Child = strip;
            }
            Canvas.SetLeft(cell, z.Full.Left * scale);
            Canvas.SetTop(cell, z.Full.Top * scale);
            canvas.Children.Add(cell);
        }
        return canvas;
    }
}

/// <summary>
/// Laat kort op het echte scherm zien welke virtuele schermen er zijn, met hun nummer, zoals "Identificeren" bij
/// de beeldscherminstellingen van Windows. Klikken gaan erdoorheen.
/// </summary>
sealed class ZoneFlash : Window
{
    static ZoneFlash? current;

    public static void Show(EngineLayout layout, string title, double seconds = 1.6)
    {
        current?.Close();
        if (!layout.Active || layout.Monitor is null) return;
        current = new ZoneFlash(layout, title);
        current.Show();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        var flash = current;
        timer.Tick += (_, _) => { timer.Stop(); flash.Close(); if (current == flash) current = null; };
        timer.Start();
    }

    readonly RECT bounds;

    ZoneFlash(EngineLayout layout, string title)
    {
        bounds = layout.Monitor!.Bounds;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;

        var canvas = new Canvas { Width = bounds.Width, Height = bounds.Height };
        int n = 0;
        foreach (var z in layout.Result.Zones)
        {
            n++;
            var cell = new Border
            {
                Width = z.Full.Width,
                Height = z.Full.Height,
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0x3B, 0x5B, 0xDB)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xE6, 0x3B, 0x5B, 0xDB)),
                BorderThickness = new Thickness(4),
                CornerRadius = new CornerRadius(10),
                Child = new TextBlock
                {
                    Text = n.ToString(),
                    FontSize = Math.Clamp(Math.Min(z.Full.Width, z.Full.Height) / 4.0, 36, 160),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = 0.6 },
                },
            };
            Canvas.SetLeft(cell, z.Full.Left - bounds.Left);
            Canvas.SetTop(cell, z.Full.Top - bounds.Top);
            canvas.Children.Add(cell);
        }
        var label = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x20, 0x20, 0x20)),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(28, 14, 28, 14),
            Child = new TextBlock { Text = title, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White },
        };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, (bounds.Width - label.DesiredSize.Width) / 2);
        Canvas.SetTop(label, 48);
        canvas.Children.Add(label);
        Content = new Viewbox { Stretch = Stretch.Fill, Child = canvas };

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(h, -20).ToInt64();
            Native.SetWindowLongPtr(h, -20, new IntPtr(ex | 0x20 | 0x80 | 0x08000000)); // doorklikbaar, geen taakbalk, geen focus
            Native.SetWindowPos(h, new IntPtr(-1), bounds.Left, bounds.Top, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
        };
    }
}
