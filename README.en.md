[Русский](./README.md)

# <img src="./resources/screenshots/logo.png"  width="28" style="vertical-align: middle; margin-top: -4px;" /> PC-Monitoring

A lightweight and fully customizable **Windows hardware monitor** — track CPU, GPU, memory, disk, and network statistics in real time.

> **Download latest version:**
> [ GitHub Releases → PC-Monitoring](https://github.com/tichdog/PC-Monitoring/releases/latest)

PC-Monitoring is a modern **Windows desktop system monitoring tool**.
It supports horizontal/vertical display, multiple languages, theme switching, transparency, adaptive DPI scaling, and three-level color alerts — in a clean and highly configurable interface.

---

# Monitoring Features

| Category | Metrics |
|-----------|----------|
| **CPU** | Real-time usage & temperature (multi-core average + peak). |
| **GPU** | GPU usage, temperature, VRAM usage; supports NVIDIA / AMD / Intel. |
| **Memory** | RAM usage overview in percentage. |
| **Disk** | Read/Write throughput (KB/s, MB/s). Auto/manual disk selection supported. |
| **Network** | Upload/Download speed with adaptive unit formatting. Auto/manual NIC selection supported. |

---

# Product Features

| Feature | Description |
|--------|-------------|
| **Theme Customization** | JSON-defined colors, fonts, spacing, corner radius. New Theme System v2 with cleaner structure & scaling logic. |
| **Three-Level Color Alerts** | Bars and values change colors based on thresholds; network/disk have independent logic. |
| **Multilingual UI** | Supports 7 languages (EN/JA/KO/FR/DE/ES/RU). Switching languages updates UI instantly. |
| **Show/Hide Metrics** | Toggle CPU/GPU/VRAM/MEM/NET/DISK modules individually. |
| **My Monitor (layout builder)** | Separate "My Monitor" window: drag elements from categorized palette (CPU, GPU, System, Disk, Network, Traffic, Battery, Summary, Plugins, Widgets) onto a canvas, resize/reorder them, pick style and title, add clock/date/text labels. The window can be freely resized from its edges/corners (including tall vertical layouts) and has ready window-size presets in the menu; after finishing editing or saving, unused canvas space is automatically cropped to the widgets' bounds. The window cannot be shrunk below the area occupied by elements — widgets are never squeezed or overlapped and keep their positions when enlarged again. Title and value font sizes are configured separately — both globally for the layout and individually per element (in the selected element properties; 0 returns to the global size). The editor supports selecting multiple elements at once (Shift+click or mouse marquee), dragging them as a group, duplicating and deleting together; the progress bar can be turned off or the "Text only" style selected (no card, no bar), and each element's card border and background can be removed individually via the "Border" and "Background" checkboxes. Layout is auto-saved in `settings.json` and can be exported/loaded as JSON. Opens in the upper-left corner of the screen by default and remembers its position (including another display). The window header can be hidden and the window background/frame can be turned off (`⋯` menu or right mouse button → "Window header" / "Window background"), so widgets sit directly on the desktop with no dark backdrop. The "Opacity" setting applies to all application windows except the Settings window. The options menu is available via right-click anywhere on the window; in view mode the window can be dragged by any free area. |
| **Horizontal Mode** | Brand-new two-row layout with per-column dynamic width, smart unit formatting, and automatic panel width calculation. |
| **Adjustable Panel Width** | Change width from menu; layout refreshes instantly. |
| **UI Scaling (UIScale)** | Full DPI + user-defined scaling support; fonts and layout resize proportionally. |
| **Smooth Animations** | Numeric values transition smoothly; speed configurable. |
| **Window Features** | Rounded corners, transparency, high-quality text rendering, always-on-top. |
| **Auto Hide on Screen Edge** | Automatically collapses when docked to edges; reappears on mouse hover. Multi-monitor aware. |
| **Clamp to Screen** | Prevents window from being dragged outside visible screen area. |
| **Click-Through Mode** | Allows mouse interactions to pass through the window. |
| **Instant Theme/Language Switching** | No restart required; UI updates immediately. |
| **Smart Value Formatting** | Automatic unit conversion, adaptive decimals; horizontal mode removes `/s`, trims decimals for large values. |
| **Auto Startup** | Uses Windows Task Scheduler (supports elevated run). |
| **Persistent Settings** | All preferences saved to `settings.json` in real time. |

---

## Installation

1. Download from [GitHub Releases](https://github.com/tichdog/PC-Monitoring/releases)
2. Extract and run `PC-Monitoring.exe`
3. The app automatically loads the correct theme & language

---

## Multilingual Support

Language files are stored in `/resources/lang/`:

| Language | File |
|-----------|------|
| English | `en.json` |
| Japanese | `ja.json` |
| Korean | `ko.json` |
| French | `fr.json` |
| German | `de.json` |
| Spanish | `es.json` |
| Russian | `ru.json` |

---

## Theme System

Themes are stored under `/resources/themes/` as JSON files.

Example:
```json
{
  "name": "DarkFlat_Classic",
  "layout": { "rowHeight": 40, "cornerRadius": 10 },
  "color": {
    "background": "#202225",
    "textPrimary": "#EAEAEA",
    "barLow": "#00C853"
  }
}
```

**Theme System v2 Improvements:**
- Unified layout fields
- Separate scaling for layout (DPI×UIScale) and fonts (UIScale only)
- Cleaner JSON structure, easier for custom themes

---

## Settings (settings.json)

| Field | Description |
|--------|-------------|
| `Skin` | Current theme name |
| `PanelWidth` | Panel width (works in both modes) |
| `UIScale` | User interface scaling factor |
| `Opacity` | Window opacity (0.1–1.0) |
| `Language` | Active language |
| `TopMost` | Always-on-top |
| `AutoStart` | Run at system startup |
| `AutoHide` | Enable auto-hide on screen edges |
| `ClampToScreen` | Prevent dragging window outside visible screen |
| `ClickThrough` | Allow mouse pass-through |
| `RefreshMs` | Refresh interval |
| `AnimationSpeed` | Smooth animation speed |
| `HorizontalMode` | Horizontal/Vertical display |
| `PreferredNetwork` | Manual NIC selection (empty = auto) |
| `PreferredDisk` | Manual disk selection (empty = auto) |
| `Enabled` | Toggles for CPU/GPU/MEM/NET/DISK modules |
| `CustomMonitor` | "My Monitor" window state: visibility, position, display and layout (`Widgets`) |

---

## Architecture Overview

| File | Responsibility |
|------|----------------|
| `App.xaml(.cs)` | WPF application startup, single-instance mutex, global exceptions, tray |
| `src/UI/Wpf/MainWindow.xaml(.cs)` | Main WPF window: drag, width resize, auto-hide, transparency, click-through |
| `src/UI/Wpf/TaskbarWindow.xaml(.cs)` | Taskbar widget (WPF + Win32 host), tooltip, multi-monitor, Win10/Win11 strategies |
| `src/UI/Wpf/Views/PanelSurface.cs` | Panel rendering via WPF `DrawingContext` (vertical and horizontal modes) |
| `src/UI/Wpf/ViewModels/PanelController.cs` | Background sensor updates, dispatcher UI updates, themes/language/layout |
| `src/UI/Wpf/ViewModels/PanelLayoutEngine.cs` | Adaptive layout, hide-from-end, memory modes |
| `src/UI/Wpf/ViewModels/Settings/*` | MVVM settings pages with Draft-Commit (`SettingsChanger.Merge`) |
| `src/UI/Wpf/Services/AppController.cs` | App orchestrator: menus, tray, themes, language, web server, plugins |
| `src/Core/ThemeManager.cs` | Loads JSON themes and parses colors to WPF `Color` (theme schema v3 kept) |
| `src/Core/LanguageManager.cs` | Localization loader with flattened key access |
| `src/System/HardwareMonitor.cs` | Collects CPU/GPU/MEM/NET/DISK data; smart device auto-selection |
| `src/System/AutoStart.cs` | Manages Windows Task Scheduler startup task |
| `src/UI/Wpf/AboutWindow.xaml(.cs)` | About dialog |
| `src/UI/Wpf/CustomMonitorWindow.xaml(.cs)` | "My Monitor" window: canvas, categorized palette, drag & drop, placement and JSON dialogs |
| `src/UI/Wpf/Views/CustomWidgetView.xaml(.cs)` | Rendering and edit interactions (move/resize) for a single layout element |
| `src/UI/Wpf/ViewModels/CustomMonitorViewModel.cs` | Element catalog, palette, selection, properties, live values and theme refresh |
| `src/Core/CustomMonitorLayout.cs` | Layout model, validation/JSON serialization, default layout and categories |

---

## Build Instructions

### Requirements
- Windows 10 / 11
- .NET 8 SDK
- Visual Studio 2022 / JetBrains Rider

### Build
```bash
git clone https://github.com/tichdog/PC-Monitoring.git PC-Monitoring
cd PC-Monitoring
dotnet build -c Release
```

Output (portable unpackaged x64 EXE with `requireAdministrator` manifest):
```
/bin/Release/net8.0-windows/PC-Monitoring.exe
```

The UI is implemented in WPF (.NET 8, `UseWPF=true`, no WinForms). Regression checks:
```bash
dotnet run --project test/feedback_check/FeedbackCheck.csproj -c Release
dotnet run --project test/release_review/ReleaseReview.csproj -c Release
dotnet run --project test/security_fix_regression/SecurityFixRegression.csproj -c Release
dotnet run --project test/wpf_viewmodel_tests/WpfViewModelTests.csproj -c Release
```
Set `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` if needed for number formatting tests on a Russian locale.

---

## License
Released under the **MIT License** (free for personal & commercial use).

---

## Contact
**Fork author:** tichdog
**GitHub:** https://github.com/tichdog/PC-Monitoring

---

<!-- SEO Keywords: Windows hardware monitor, system monitor, desktop performance widget, traffic monitor alternative, CPU GPU temperature monitor, open-source hardware monitor, lightweight system widget, memory and network usage tracker -->
