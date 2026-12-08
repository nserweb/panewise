using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Panewise.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Geometry = Panewise.Core.Geometry;

namespace Panewise;

/// <summary>Eerste-startwizard: scherm kiezen, indeling kiezen, uitleg.</summary>
public partial class SetupWindow : FluentWindow
{
    static Brush Accent => LayoutVisuals.Accent;
    static Brush AccentLight => LayoutVisuals.AccentLight;

    readonly List<(System.Windows.Controls.RadioButton Button, MonitorDescriptor Monitor)> monitorButtons = new();
    /// <summary>Naam null: zelf samenstellen in de instellingen.</summary>
    readonly List<(System.Windows.Controls.RadioButton Button, string? Name)> layoutButtons = new();
    readonly string currentLayout;
    int step;

    /// <summary>De gemaakte keuze, of null als het venster is gesloten zonder af te ronden.</summary>
    public SetupResult? Result { get; private set; }

    public SetupWindow(IReadOnlyList<MonitorDescriptor> monitors, MonitorChoice? current, IReadOnlyList<ZoneLayout> layouts, string activeLayout)
    {
        InitializeComponent();
        currentLayout = activeLayout;
        SystemThemeWatcher.Watch(this);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var largest = Monitors.Largest(monitors);
        var preselect = Monitors.Select(monitors, current) ?? largest;
        foreach (var m in monitors.OrderBy(m => m.Bounds.Left))
        {
            var button = new System.Windows.Controls.RadioButton
            {
                GroupName = "monitor",
                Margin = new Thickness(0, 0, 0, 12),
                IsChecked = m.Handle == preselect?.Handle,
                Content = MonitorContent(m, m.Handle == largest?.Handle),
            };
            AutomationName(button, Text.Format("Setup.MonitorName", m.Bounds.Width, m.Bounds.Height));
            MonitorList.Children.Add(button);
            monitorButtons.Add((button, m));
        }

        foreach (var layout in layouts)
        {
            var button = new System.Windows.Controls.RadioButton
            {
                GroupName = "layout",
                Margin = new Thickness(0, 0, 20, 16),
                IsChecked = layout.Name == activeLayout,
                Content = LayoutContent(layout.Name, LayoutVisuals.Preview(layout, 128, 72)),
            };
            AutomationName(button, Text.Format("Layouts.ChipName", layout.Name));
            LayoutList.Children.Add(button);
            layoutButtons.Add((button, layout.Name));
        }
        var custom = new System.Windows.Controls.RadioButton
        {
            GroupName = "layout",
            Margin = new Thickness(0, 0, 20, 16),
            Content = LayoutContent(Text.Get("Setup.Custom"), new Border
            {
                Width = 128,
                Height = 72,
                CornerRadius = new CornerRadius(3),
                BorderBrush = Accent,
                BorderThickness = new Thickness(1.2),
                Background = Brushes.Transparent,
                Child = new SymbolIcon { Symbol = SymbolRegular.Add24, FontSize = 28, Foreground = Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            }),
        };
        AutomationName(custom, Text.Get("Setup.CustomName"));
        LayoutList.Children.Add(custom);
        layoutButtons.Add((custom, null));
        if (!layoutButtons.Any(b => b.Button.IsChecked == true)) layoutButtons[0].Button.IsChecked = true;

        ShowStep(0);
    }

    static void AutomationName(UIElement e, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(e, name);

    internal static UIElement MonitorContent(MonitorDescriptor m, bool largest)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        double ratio = m.Bounds.Height == 0 ? 0.56 : (double)m.Bounds.Height / m.Bounds.Width;
        panel.Children.Add(new Border
        {
            Width = 72,
            Height = Math.Max(24, 72 * ratio),
            BorderBrush = Accent,
            BorderThickness = new Thickness(2),
            Background = AccentLight,
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(4, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new System.Windows.Controls.TextBlock { Text = Text.Format("Setup.Monitor", m.Bounds.Width, m.Bounds.Height), FontWeight = FontWeights.SemiBold });
        var details = new List<string>();
        if (m.IsPrimary) details.Add(Text.Get("Setup.Primary"));
        if (largest) details.Add(Text.Get("Setup.Largest"));
        details.Add(m.DeviceName.Replace(@"\\.\", ""));
        text.Children.Add(new System.Windows.Controls.TextBlock { Text = string.Join(" · ", details), Opacity = 0.7 });
        panel.Children.Add(text);
        return panel;
    }

    static UIElement LayoutContent(string name, FrameworkElement preview)
    {
        preview.Margin = new Thickness(0, 0, 0, 8);
        var panel = new StackPanel { Width = 140 };
        panel.Children.Add(preview);
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        return panel;
    }

    void ShowStep(int s)
    {
        step = s;
        StepMonitor.Visibility = s == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepLayout.Visibility = s == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepDone.Visibility = s == 2 ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = s == 0 ? Visibility.Hidden : Visibility.Visible;
        NextButton.Content = Text.Get(s == 2 ? "Setup.Done" : "Setup.Next");

        if (s == 2)
        {
            var m = monitorButtons.First(b => b.Button.IsChecked == true).Monitor;
            var l = layoutButtons.First(b => b.Button.IsChecked == true);
            SummaryText.Text = l.Name is null
                ? Text.Format("Setup.SummaryCustom", m.Bounds.Width, m.Bounds.Height)
                : Text.Format("Setup.Summary", m.Bounds.Width, m.Bounds.Height, l.Name);
        }

        var first = s switch
        {
            0 => monitorButtons.FirstOrDefault(b => b.Button.IsChecked == true).Button,
            1 => layoutButtons.FirstOrDefault(b => b.Button.IsChecked == true).Button,
            _ => null,
        };
        (first as UIElement ?? NextButton).Focus();
    }

    void Next_Click(object sender, RoutedEventArgs e)
    {
        if (step == 0 && !monitorButtons.Any(b => b.Button.IsChecked == true)) return;
        if (step == 1 && !layoutButtons.Any(b => b.Button.IsChecked == true)) return;
        if (step < 2)
        {
            ShowStep(step + 1);
            return;
        }
        var monitor = monitorButtons.First(b => b.Button.IsChecked == true).Monitor;
        var name = layoutButtons.First(b => b.Button.IsChecked == true).Name;
        Result = new SetupResult(monitor, name ?? currentLayout, OpenSettings: name is null);
        DialogResult = true;
    }

    void Back_Click(object sender, RoutedEventArgs e)
    {
        if (step > 0) ShowStep(step - 1);
    }
}
