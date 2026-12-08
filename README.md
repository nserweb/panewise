<p align="center">
  <img src="docs/assets/logo.png" alt="Panewise logo" width="96" height="96">
</p>

<h1 align="center">Panewise</h1>

<p align="center"><strong>One screen. As many monitors as you want.</strong></p>

<p align="center">
  <a href="https://github.com/nserweb/panewise/releases/download/v0.2.1-beta/Panewise-Setup-0.2.1-beta.exe">Download the beta</a> ·
  <a href="https://nserweb.github.io/panewise/">Website</a> ·
  <a href="https://github.com/nserweb/panewise/issues">Feedback</a>
</p>

<p align="center">
  <img src="docs/assets/demo.gif" alt="Windows moving between three virtual monitors on one screen, then a switch to another layout" width="900">
</p>

Panewise splits one big or ultrawide display into virtual monitors on Windows. A window maximizes inside its own zone instead of across the whole screen, <kbd>Win</kbd>+<kbd>←</kbd>/<kbd>→</kbd> moves it between zones, and every zone can have its own Windows 11-style taskbar. Your other displays stay exactly as they are.

> **Beta.** This is a public beta (0.2.1). It works well day to day, but expect rough edges. Please report anything odd in [Issues](https://github.com/nserweb/panewise/issues).

## Screenshots

![Three browser windows, each maximized in its own virtual monitor with its own taskbar](docs/assets/screen.png)

| Layouts | Taskbars | Windows |
| --- | --- | --- |
| ![The layout editor](docs/assets/settings-layouts.png) | ![Taskbar settings](docs/assets/settings-taskbars.png) | ![Window settings](docs/assets/settings-windows.png) |

## Features

- **Free-form layouts.** Start with one empty screen and press **+** to add zones. Drag them, pull edges and corners, and they snap to each other and to neat ratios (Alt: no snapping, Shift: move only this zone). You can also type exact pixels or nudge with the arrow keys, and undo up to 60 steps. Templates are available too. You can have up to 50 layouts with up to 40 zones each.
- **Maximize inside the zone.** The maximize button, a title-bar double-click, <kbd>Win</kbd>+<kbd>↑</kbd> and dragging to the top edge all work, within the zone.
- **A taskbar per zone.**
  - The **Windows 11** style mirrors the real taskbar:
    - Start, search and task view.
    - Your pinned apps in the same order, Store apps included.
    - Windows grouped per app, with the accent indicator.
    - Live previews on hover.
    - Network, volume, battery, clock and date, and show desktop.
  - The **Compact** style is a slim bar with window titles.
  - Each part can be turned on or off, with a live preview.
- **Keyboard shortcuts.**
  - <kbd>Win</kbd>+<kbd>←</kbd>/<kbd>→</kbd> moves a window to the next zone, and on to other displays at the edge.
  - <kbd>Win</kbd>+<kbd>Alt</kbd>+<kbd>↑</kbd>/<kbd>↓</kbd> moves it up or down.
  - <kbd>Win</kbd>+<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>1</kbd>–<kbd>9</kbd> switches layouts.
- **Works with every app.**
  - Classic apps, Store apps and apps with custom title bars work.
  - Full-screen games are left alone.
  - Optional administrator mode lets apps like Task Manager fit too.
- **Out of the way.**
  - Panewise runs in the system tray, and changes apply instantly.
  - A thin divider shows where zones meet.
  - The Windows taskbar always comes back when you quit.
- **Private.**
  - No account, no telemetry and no network connections.
  - Logs never contain window titles.
- **English and Dutch.** The language follows Windows, and you can change it under General › Language.

## Install

1. Download [`Panewise-Setup-0.2.1-beta.exe`](https://github.com/nserweb/panewise/releases/download/v0.2.1-beta/Panewise-Setup-0.2.1-beta.exe) (69 MB, self-contained: no .NET needed).
2. Run it and click **Install**.
   - Panewise installs for your Windows account only, without administrator rights, to `%LocalAppData%\Programs\Panewise`.
   - You choose whether it starts with Windows and whether you get a desktop shortcut.
3. A short wizard asks which screen to split and how. After that, Panewise lives in the system tray.

**SmartScreen warning?** The beta isn't code-signed yet, so Windows may say *"Windows protected your PC"*. Click **More info** and then **Run anyway**. To verify the download, compare `Get-FileHash .\Panewise-Setup-0.2.1-beta.exe` with the SHA-256 on the [release page](https://github.com/nserweb/panewise/releases/tag/v0.2.1-beta).

**Updating:** run a newer setup file. It closes the running Panewise, replaces it and keeps your settings.

**Uninstalling:** go to Settings › Apps › Installed apps › Panewise › Uninstall. You can choose whether to keep your layouts.

Requirements: Windows 11, 64-bit. Windows 10 may work but hasn't been tested in this beta.

## Using Panewise

| What | How |
|---|---|
| Maximize inside the zone | Maximize button, double-click the title bar, <kbd>Win</kbd>+<kbd>↑</kbd> or drag to the top edge |
| Restore | Maximize again, <kbd>Win</kbd>+<kbd>↓</kbd>, or drag the window away |
| Move to the zone next to it | <kbd>Win</kbd>+<kbd>←</kbd> / <kbd>Win</kbd>+<kbd>→</kbd> (continues to other displays at the edge) |
| Move to the zone above or below | <kbd>Win</kbd>+<kbd>Alt</kbd>+<kbd>↑</kbd> / <kbd>Win</kbd>+<kbd>Alt</kbd>+<kbd>↓</kbd> |
| Switch layout | <kbd>Win</kbd>+<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>1</kbd>–<kbd>9</kbd>, or right-click the tray icon › Layout |
| Open settings | Double-click the tray icon, or start Panewise again |
| Pause or quit | Right-click the tray icon › Pause or Quit |

### Settings pages

| Page | What you set there |
|---|---|
| Layouts | Your layouts and their zones, a taskbar per zone (bottom or top) and what the Windows taskbar does per layout (normal, auto-hide or hidden) |
| Screen | Which display is split |
| Appearance | Divider line (thickness, colour, opacity) and the gaps between zones and along the edges |
| Taskbars | Style (Windows 11 or Compact) and every part of the bar, with a live preview |
| Windows | New windows open in the zone under the mouse, drag-away restores the window, reduced flicker, pause, and administrator mode |
| Shortcuts | Turn each group of shortcuts on or off |
| Exceptions | Apps that should maximize over the whole display |
| General | Language, start with Windows, the setup wizard, the settings file and the log folder |

### Settings file and logs

- **Settings file:** `%AppData%\Panewise\settings.json`. You can edit it by hand; `//` comments are allowed, and changes apply as soon as you save. If the file contains an error, the previous settings stay active and Panewise tells you. Files from 0.1.0 are converted automatically the first time 0.2.0 starts; the original is kept as `settings.before-0.2.json`.
- **Logs:** `%LocalAppData%\Panewise\logs`. They are removed after 7 days.

### Command line

| Option | Effect |
|---|---|
| `Panewise.exe --quit` | Quit a running Panewise and restore the Windows taskbar |
| `Panewise.exe --settings-dir <folder>` | Use a different settings folder (handy for testing) |
| `Panewise.exe --install` | Show the installer |
| `Panewise.exe --install --silent` | Install or update without a window; keeps your autostart and shortcut choices |
| `Panewise.exe --uninstall [--quiet]` | Uninstall |
| `Panewise.exe --no-admin` | Start once without administrator rights, even if administrator mode is on |

The Dutch option names from 0.1.0 (`--afsluiten`, `--instellingenmap`, `--zonder-rechten`) still work.

## Building from source

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build Panewise.slnx -c Release
```

To build the installer, run the script below. It produces a single self-contained `dist\Panewise-Setup-<version>.exe` plus a `.sha256` file. Any copy of the app whose file name contains "setup" opens as the installer.

```powershell
.\build-installer.ps1
```

### Project layout

| Folder | Contents |
|---|---|
| `src/Panewise.Core` | Window engine, layout maths, displays, settings, texts and logging. No UI. |
| `src/Panewise` | The WPF app: tray icon, settings window with the layout editor, wizard, zone taskbars, divider, installer and autostart. Uses [WPF UI](https://github.com/lepoco/wpfui). |
| `tools/ZoneProbe` | Test tool (see below). |
| `docs` | The website, published with GitHub Pages. |

### Tests

```powershell
dotnet run --project tools\ZoneProbe -c Release -- selftest
```

- `selftest` covers:
  - layout maths and the layout editor;
  - settings, including migration of older formats;
  - texts in both languages;
  - display selection.

  It opens no windows.
- `probe [--mouse] [app …]` opens real apps and checks maximize, restore and <kbd>Win</kbd>+arrows with the real engine. Quit Panewise first and don't use the PC while it runs. Results go to `tools/ZoneProbe/logs`.
  - `--mouse` also uses real mouse moves, so it moves your mouse.
- `appcheck` checks the divider lines of a running Panewise.

## Known limitations

- The installer isn't code-signed yet, so SmartScreen warns on first run.
- Zone taskbars don't show other apps' tray icons, widgets, Copilot, jump lists or badges.
- Dark mode, a taskbar at the top and displays with different scaling have had less testing.
- Administrator mode has had only limited real-world testing.

## About

Panewise is made by **nserweb**. Feedback and ideas are welcome in [Issues](https://github.com/nserweb/panewise/issues).

## License

Panewise is open source under the [MIT License](LICENSE): you may use, change and share it freely, as long as the copyright notice stays with it. It comes without any warranty.

© 2026 nserweb. Windows is a trademark of Microsoft; Panewise is not affiliated with Microsoft.
