using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Panewise.Core;

namespace Panewise;

/// <summary>Icoon en menu in het systeemvak.</summary>
sealed class TrayIcon : IDisposable
{
    readonly App app;
    readonly NotifyIcon icon;
    readonly ContextMenuStrip menu;
    readonly Icon iconImage;
    readonly ToolStripMenuItem statusItem, layoutMenu, dividerItem, pauseItem, autostartItem;

    public TrayIcon(App app)
    {
        this.app = app;
        iconImage = CreateIcon();

        statusItem = new ToolStripMenuItem { Enabled = false };
        var settingsItem = new ToolStripMenuItem(Text.Get("Tray.Settings")) { Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
        settingsItem.Click += (_, _) => app.ShowSettings();
        layoutMenu = new ToolStripMenuItem(Text.Get("Tray.Layout"));
        layoutMenu.DropDownItems.Add(new ToolStripMenuItem("…")); // anders toont Windows geen pijltje

        dividerItem = new ToolStripMenuItem(Text.Get("Tray.Divider"));
        dividerItem.Click += (_, _) => app.SetDivider(!app.Settings.Divider.Enabled);
        pauseItem = new ToolStripMenuItem(Text.Get("Tray.Pause"));
        pauseItem.Click += (_, _) => app.SetPaused(!app.Paused);
        var setupItem = new ToolStripMenuItem(Text.Get("Tray.Wizard"));
        setupItem.Click += (_, _) => app.ShowSetup(firstRun: false);
        autostartItem = new ToolStripMenuItem(Text.Get("Tray.Autostart"));
        autostartItem.Click += (_, _) => app.ToggleAutostart();
        var exitItem = new ToolStripMenuItem(Text.Get("Tray.Exit"));
        exitItem.Click += (_, _) => app.ExitApp();

        menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[]
        {
            statusItem, new ToolStripSeparator(),
            settingsItem, layoutMenu, dividerItem, pauseItem, new ToolStripSeparator(),
            setupItem, autostartItem, new ToolStripSeparator(),
            exitItem,
        });
        menu.Opening += (_, _) => Refresh();

        icon = new NotifyIcon
        {
            Icon = iconImage,
            Text = "Panewise",
            ContextMenuStrip = menu,
            Visible = true,
        };
        icon.DoubleClick += (_, _) => app.ShowSettings();
        Refresh();
    }

    public void Refresh()
    {
        var s = app.Settings;
        string status = app.StatusLine;
        statusItem.Text = status;

        layoutMenu.DropDownItems.Clear();
        for (int i = 0; i < s.Layouts.Count; i++)
        {
            string name = s.Layouts[i].Name;
            var item = new ToolStripMenuItem(name)
            {
                Checked = name == s.GetActiveLayout().Name,
                ShortcutKeyDisplayString = s.Keyboard.SwitchLayouts && i < 9 ? $"Win+Ctrl+Alt+{i + 1}" : null,
            };
            item.Click += (_, _) => app.SetActiveLayout(name, flash: true);
            layoutMenu.DropDownItems.Add(item);
        }
        layoutMenu.DropDownItems.Add(new ToolStripSeparator());
        var edit = new ToolStripMenuItem(Text.Get("Tray.EditLayouts"));
        edit.Click += (_, _) => app.ShowSettings("PageLayouts");
        layoutMenu.DropDownItems.Add(edit);

        dividerItem.Checked = s.Divider.Enabled;
        pauseItem.Checked = app.Paused;
        autostartItem.Checked = Autostart.IsEnabled;
        icon.Text = Truncate("Panewise – " + status + (Native.IsElevated ? " (admin)" : ""), 127);
    }

    public void ShowWarning(string message) =>
        icon.ShowBalloonTip(8000, "Panewise", Truncate(message, 250), ToolTipIcon.Warning);

    public void ShowInfo(string message) =>
        icon.ShowBalloonTip(6000, "Panewise", Truncate(message, 250), ToolTipIcon.Info);

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    /// <summary>Tekent een eenvoudig icoon: een breed scherm met een scheidingslijn in het midden.</summary>
    static Icon CreateIcon()
    {
        // Het icoon van Panewise in de kleine maat; lukt dat niet, dan een getekend schermpje.
        try
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("panewise.ico");
            if (stream is not null) return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch (ArgumentException) { }
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var accent = Color.FromArgb(255, 0x3B, 0x5B, 0xDB);
            using var fill = new SolidBrush(Color.FromArgb(255, 0xDC, 0xE4, 0xFF));
            using var pen = new Pen(accent, 2.5f);
            var screen = new Rectangle(2, 5, 28, 18);
            using (var path = Rounded(screen, 3)) { g.FillPath(fill, path); g.DrawPath(pen, path); }
            using var divider = new Pen(accent, 2f);
            g.DrawLine(divider, 16, 6, 16, 22);
            g.DrawLine(pen, 12, 27, 20, 27);
            g.DrawLine(pen, 16, 23, 16, 27);
        }
        IntPtr handle = bmp.GetHicon();
        var result = (Icon)Icon.FromHandle(handle).Clone();
        DestroyIcon(handle);
        return result;
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        iconImage.Dispose();
    }
}
