using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using PCMonitoring;
using PCMonitoring.src.Core;
using PCMonitoring.src.Core.Actions;
using PCMonitoring.src.Plugins;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        SettingsHelper.GlobalBlockSave = true;

        Run("Адаптивная ширина: авто, скрытие с конца и пустое место", AdaptiveWidthTest);
        Run("Ресайз высоты: вертикальный и горизонтальный режимы", HeightResizeTest);
        Run("Режимы отображения памяти и индивидуальный объём VRAM", MemoryModesTest);
        Run("Многодевайсные ключи GPU/DISK/CPU/NET", MultiDeviceKeysTest);
        Run("Draft-Commit настроек через SettingsChanger.Merge", DraftCommitTest);
        Run("Переключение языков (включая zh/zh-tw) и загрузка JSON-тем", LanguageAndThemesTest);
        Run("Загрузка XAML-экранов и настроек без WinForms", SmokeXamlLoadTest);
        Run("Пользовательский монитор: макет, JSON, категории и переводы", CustomMonitorLayoutTest);
        Run("Пользовательский монитор: ViewModel, палитра, drag/resize и файлы", CustomMonitorViewModelTest);
        Run("Пользовательский монитор: мультивыделение и групповое перемещение", CustomMonitorMultiSelectTest);
        Run("FPS: разбор PresentMon CSV и расчёт по отображаемым кадрам", FpsParsingTest);

        Console.WriteLine($"ViewModel-тесты: пройдено {_passed}, провалено {_failed}.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try { test(); _passed++; Console.WriteLine("Пройдено: " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine($"Провалено: {name}: {ex.GetBaseException().Message}"); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    // ------------------------------------------------------------------
    private sealed class FixedMeasurer : ITextMeasurer
    {
        public double MeasureText(string? text, FontSpec font) => string.IsNullOrEmpty(text) ? 0 : text.Length * 7.0 * (font.Size / 16.0);
        public double LineHeight(FontSpec font) => font.LineHeight;
    }

    private static Column MakeColumn(string key, string shortLabel)
    {
        var cfg = new MonitorItemConfig { Key = key };
        var item = new MetricItem { Key = key, BoundConfig = cfg, ShortLabel = shortLabel, Value = 50, DisplayValue = 50 };
        return new Column { Top = item };
    }

    private static void AdaptiveWidthTest()
    {
        var style = PanelStyle.FromTheme(new Theme(), 1.0);
        var measurer = new FixedMeasurer();
        var cols = new List<Column>
        {
            MakeColumn("CPU.Load", "CPU"),
            MakeColumn("CPU.Temp", "TMP"),
            MakeColumn("GPU.Load", "GPU"),
            MakeColumn("MEM.Load", "RAM"),
            MakeColumn("NET.Down", "NET")
        };
        double gap = 12, inner = 8;

        var auto = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, singleLine: true, gap, inner, targetWidthDip: 0);
        Check(auto.Width == auto.NaturalWidth, "Режим «Авто» должен использовать естественную ширину");
        Check(auto.VisibleCount == cols.Count, "В режиме «Авто» должны быть видны все блоки");
        Check(auto.Columns.All(c => !c.Bounds.IsEmpty && !c.BoundsTop.IsEmpty), "Видимые блоки должны иметь геометрию");

        var wide = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, singleLine: true, gap, inner, targetWidthDip: auto.NaturalWidth + 180);
        Check(Math.Abs(wide.Width - (auto.NaturalWidth + 180)) < 0.01, "Лишняя ширина должна сохраняться в размере панели");
        Check(wide.VisibleCount == cols.Count, "При избытке ширины все блоки остаются видимыми");
        var last = wide.Columns[^1];
        Check(last.Bounds.Right < wide.Width - 1, "При избытке ширины справа должно оставаться пустое место");

        double narrowTarget = 190;
        var narrow = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, singleLine: true, gap, inner, targetWidthDip: narrowTarget);
        Check(narrow.Width == narrowTarget, "Панель должна принять заданную пользователем ширину");
        Check(narrow.VisibleCount > 0 && narrow.VisibleCount < cols.Count, "При нехватке ширины блоки должны скрываться с конца");
        int hiddenCount = narrow.Columns.Count(c => c.Bounds.IsEmpty);
        Check(hiddenCount == cols.Count - narrow.VisibleCount, "Скрытые блоки должны иметь пустые границы");
        double visibleRight = narrow.Columns.Where(c => !c.Bounds.IsEmpty).Max(c => c.Bounds.Right);
        Check(visibleRight <= narrow.Width + 0.01, "Видимые блоки не должны выходить за ширину панели");

        var tiny = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, singleLine: true, gap, inner, targetWidthDip: 10);
        Check(tiny.VisibleCount == 0, "При слишком малой ширине не должно оставаться блоков");
        Check(tiny.Width >= style.Padding * 2, "Ширина панели не может быть меньше отступов");
    }

    private static void HeightResizeTest()
    {
        var style = PanelStyle.FromTheme(new Theme(), 1.0);
        var measurer = new FixedMeasurer();
        var groups = new List<GroupLayoutInfo>
        {
            new("CPU", new List<MetricItem>
            {
                new() { Key = "CPU.Load", BoundConfig = new MonitorItemConfig { Key = "CPU.Load" }, Value = 20, DisplayValue = 20 },
                new() { Key = "CPU.Temp", BoundConfig = new MonitorItemConfig { Key = "CPU.Temp" }, Value = 50, DisplayValue = 50 }
            }) { Label = "CPU" }
        };

        var natural = PanelLayoutEngine.BuildVertical(groups, style, 240, false, "");
        double target = natural.Height + 80;
        var stretched = PanelLayoutEngine.BuildVertical(groups, style, 240, false, "", target);
        Check(Math.Abs(stretched.Height - target) < 0.6, "Вертикальный макет должен принимать заданную высоту");
        Check(stretched.Groups[0].Bounds.Bottom <= stretched.Height, "Контент не должен выходить за высоту окна");
        Check(stretched.Groups[0].Items[0].Bounds.Height > natural.Groups[0].Items[0].Bounds.Height, "Строки должны растягиваться по высоте");

        var shrink = PanelLayoutEngine.BuildVertical(groups, style, 240, false, "", natural.Height - 40);
        Check(Math.Abs(shrink.Height - natural.Height) < 0.01, "Нельзя сжимать вертикальную панель меньше естественной высоты");

        var cols = new List<Column> { MakeColumn("CPU.Load", "CPU"), MakeColumn("CPU.Temp", "TMP") };
        var auto = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, false, 12, 8, 0);
        double targetH = auto.Height + 60;
        var tall = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, false, 12, 8, 0, targetH);
        Check(Math.Abs(tall.Height - targetH) < 4.0, "Горизонтальная панель должна принимать заданную высоту");
        Check(tall.Style.ItemFont.Size > auto.Style.ItemFont.Size, "При увеличении высоты шрифты/иконки должны масштабироваться");
        Check(tall.Columns[0].Bounds.Height > auto.Columns[0].Bounds.Height, "Строки горизонтальной панели должны заполнять высоту");
        Check(tall.Columns[0].Bounds.Top <= style.Padding, "Не должно появляться пустое место сверху");
        Check(tall.Columns[0].Bounds.Bottom <= tall.Height + 0.01, "Контент горизонтальной панели не должен выходить за окно");
        double emptyBottom = tall.Height - tall.Columns[0].Bounds.Bottom;
        Check(emptyBottom <= style.Padding / 2 + 0.5, "Под контентом не должно оставаться большой пустой области");
        var small = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, false, 12, 8, 0, auto.Height - 10);
        Check(small.Style.ItemFont.Size < auto.Style.ItemFont.Size, "При уменьшении высоты шрифты должны уменьшаться");
        Check(small.Height < auto.Height, "Горизонтальная панель должна уметь сжиматься по высоте");
        var huge = PanelLayoutEngine.BuildMainHorizontal(cols, style, measurer, false, 12, 8, 0, 600);
        Check(huge.Height <= auto.Height * 2.5, "Горизонтальная панель не должна растягиваться на пол-экрана");
        Check(huge.Style.ItemFont.Size <= auto.Style.ItemFont.Size * 1.4, "Шрифты горизонтальной панели не должны раздуваться");
    }

    private static void MemoryModesTest()
    {
        var cfg = Settings.Load();
        Settings.GlobalBlockSave = true;
        Settings.DetectedRamTotalGB = 32;
        Settings.DetectedGpuVramTotalGB = 16; // global fallback must not override per-key VRAM
        Settings.DetectedGpuVramTotalsByKey.Clear();
        Settings.DetectedGpuVramTotalsByKey["GPU.gpu-primary-vram"] = 8;

        string Format(string key, int mode)
        {
            cfg.MemoryDisplayMode = mode;
            var item = new MetricItem
            {
                Key = key,
                DisplayValue = 50,
                BoundConfig = new MonitorItemConfig { Key = key }
            };
            return item.GetFormattedText(false);
        }

        Check(Format("MEM.Load", Settings.MemoryModePercent) == "50.0%", "Режим «Проценты» для ОЗУ");
        Check(Format("MEM.Load", Settings.MemoryModeUsed) == "16.0GB", "Режим «Занято» для ОЗУ");
        Check(Format("MEM.Load", Settings.MemoryModeUsedOfMax) == "16.0 / 32.0GB", "Режим «Занято / Максимум» для ОЗУ");
        Check(Format("MEM.Load", Settings.MemoryModeMax) == "32.0GB", "Режим «Максимум» для ОЗУ");

        Check(Format("GPU.gpu-primary-vram", Settings.MemoryModeUsed) == "4.00GB", "Режим «Занято» для VRAM учитывает объём конкретной GPU");
        Check(Format("GPU.gpu-primary-vram", Settings.MemoryModeUsedOfMax) == "4.00 / 8.00GB", "Режим «Занято / Максимум» для VRAM");
        Check(Format("GPU.gpu-primary-vram", Settings.MemoryModeMax) == "8.00GB", "Режим «Максимум» для VRAM");

        cfg.MemoryDisplayMode = Settings.MemoryModeUsed;
    }

    private static void MultiDeviceKeysTest()
    {
        foreach (var key in new[]
        {
            "GPU.gpu-nvidia-0.Load", "GPU.gpu-amd-1.VRAM", "DISK.disk-nvme-0.Read",
            "DISK.disk-sata-1.Temp", "CPU.cpu-intel-0.Load", "NET.net-ethernet-0.Down"
        })
        {
            Check(DeviceKeys.IsAnyDeviceKey(key), "Ключ устройства должен распознаваться: " + key);
        }
        Check(!DeviceKeys.IsAnyDeviceKey("GPU.Load"), "Обычный ключ не должен считаться многодевайсным");
        Check(!DeviceKeys.IsAnyDeviceKey("DASH.HOST"), "DASH-ключ не должен считаться многодевайсным");

        Check(DeviceKeys.TryParse("GPU.gpu-nvidia-0.Load", out var prefix, out var token, out var metric), "TryParse должен вернуть true");
        Check(prefix == "GPU" && token == "gpu-nvidia-0" && metric == "Load", "TryParse вернул неверные части ключа");

        Check(new MonitorItemConfig { Key = "GPU.gpu-nvidia-0.Load" }.UIGroup == "GPU", "UIGroup GPU");
        Check(new MonitorItemConfig { Key = "DISK.disk-nvme-0.Read" }.UIGroup == "DISK", "UIGroup DISK");
        Check(new MonitorItemConfig { Key = "CPU.cpu-intel-0.Load" }.UIGroup == "CPU", "UIGroup CPU");
    }

    private static void DraftCommitTest()
    {
        var live = new Settings
        {
            Skin = "DarkFlat_Classic",
            Opacity = 0.5,
            TopMost = true,
            AutoStart = false,
            MemoryDisplayMode = 1,
            ShowAllDevices = false
        };
        live.InitDefaultItems();

        var session = new SettingsDraftSession(live);
        var draft = session.Draft;
        draft.Skin = "AuroraDream_Purple";
        draft.Opacity = 0.9;
        draft.TopMost = false;
        draft.AutoStart = true;
        draft.MemoryDisplayMode = 3;
        draft.ShowAllDevices = true;
        draft.MonitorItems.First(x => x.Key == "CPU.Load").VisibleInPanel = false;
        draft.PluginInstances.Add(new PluginInstanceConfig { Id = "copy-1", TemplateId = "Weather", Enabled = true });

        Check(live.Skin == "DarkFlat_Classic" && Math.Abs(live.Opacity - 0.5) < 0.001 && live.TopMost, "Черновик не должен менять live до Commit");
        Check(live.MonitorItems.First(x => x.Key == "CPU.Load").VisibleInPanel, "Черновик не должен менять live MonitorItems до Commit");
        Check(live.PluginInstances.Count == 0, "Черновик не должен менять live PluginInstances до Commit");

        bool autoStartChanged = session.Commit(_ => { });
        Check(autoStartChanged, "Commit должен сообщить об изменении AutoStart");
        Check(live.Skin == "AuroraDream_Purple" && Math.Abs(live.Opacity - 0.9) < 0.001 && !live.TopMost, "Commit должен перенести скалярные настройки");
        Check(live.MemoryDisplayMode == 3 && live.ShowAllDevices, "Commit должен перенести режим памяти и устройства");
        Check(!live.MonitorItems.First(x => x.Key == "CPU.Load").VisibleInPanel, "Commit должен перенести список показателей");
        Check(live.PluginInstances.Count == 1 && live.PluginInstances[0].Id == "copy-1", "Commit должен перенести плагины");

        // Draft is rebased and isolated from live after commit.
        draft.PluginInstances[0].Id = "mutated";
        draft.MonitorItems.First(x => x.Key == "CPU.Load").VisibleInPanel = true;
        Check(live.PluginInstances[0].Id == "copy-1", "Изменение черновика после Commit не должно влиять на live");
        Check(!live.MonitorItems.First(x => x.Key == "CPU.Load").VisibleInPanel, "MonitorItems черновика должны быть перебазированы");

        // SettingsChanger.Merge keeps new live items missing from the draft list.
        var target = new Settings();
        target.MonitorItems.Add(new MonitorItemConfig { Key = "GPU.gpu-new-0-load", VisibleInPanel = true });
        var working = new List<MonitorItemConfig> { new() { Key = "CPU.Load", VisibleInPanel = false } };
        SettingsChanger.UpdateMonitorList(target, working, horizontalFollowsTaskbar: true);
        Check(target.MonitorItems.Any(x => x.Key == "GPU.gpu-new-0-load"), "UpdateMonitorList не должен терять новые элементы live");
        Check(target.HorizontalFollowsTaskbar, "UpdateMonitorList должен сохранять связь с порядком панели задач");
    }

    private static void LanguageAndThemesTest()
    {
        string[] langs = { "ru", "en", "de", "es", "fr", "ja", "ko", "zh", "zh-tw" };
        var values = new Dictionary<string, string>();
        foreach (var lang in langs)
        {
            LanguageManager.ClearOverrides();
            LanguageManager.Load(lang);
            Check(LanguageManager.CurrentLang == lang, "Язык не переключился: " + lang);
            string v = LanguageManager.T("Menu.SettingsPanel");
            Check(!string.IsNullOrWhiteSpace(v) && !v.StartsWith("Menu."), "Нет перевода Menu.SettingsPanel для " + lang);
            values[lang] = v;
            string allDevices = LanguageManager.T("Menu.ShowAllDevices");
            Check(!string.IsNullOrWhiteSpace(allDevices) && !allDevices.Contains("???"), "Повреждён перевод ShowAllDevices для " + lang);
            string showPanel = LanguageManager.T("Menu.ShowMainForm");
            Check(!string.IsNullOrWhiteSpace(showPanel) && !showPanel.StartsWith("Menu."), "Нет перевода Menu.ShowMainForm для " + lang);
            string frameTime = LanguageManager.T("Trend.FrameTime");
            Check(!string.IsNullOrWhiteSpace(frameTime) && !frameTime.StartsWith("Trend."), "Нет перевода Trend.FrameTime для " + lang);
        }
        Check(values["ru"] != values["en"], "Русский и английский переводы не должны совпадать");
        Check(values["zh"] != values["ru"] && values["zh-tw"] != values["ru"], "Китайские переводы должны загружаться");
        LanguageManager.Load("ru");

        int languagesInDir = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "resources", "lang"), "*.json").Length;
        Check(languagesInDir >= langs.Length, "Должны присутствовать все 9 языковых файлов");

        var themes = ThemeManager.GetAvailableThemes().ToList();
        Check(themes.Count >= 9, "Должны загружаться существующие JSON-темы");
        foreach (var themeName in themes)
        {
            var theme = ThemeManager.Load(themeName);
            Check(theme != null && !string.IsNullOrWhiteSpace(theme.Color.Background), "Тема не загружена: " + themeName);
            Check(theme.Layout.RowHeight > 0 && theme.Layout.Padding >= 0, "Повреждены параметры макета темы: " + themeName);
            Check(ThemeManager.ParseColor(theme.Color.Background).A > 0, "Цвет фона темы не парсится: " + themeName);
        }
        var red = ThemeManager.ParseColor("#FF0000");
        Check(red.R == 255 && red.G == 0 && red.B == 0, "Парсер hex-цветов работает неверно");
        var mc = ThemeManager.Load("Minecraft");
        Check(mc.Skin != null && mc.Skin.Style == "pixel" && mc.Skin.Bevel && mc.Skin.WindowPattern == "dirt",
            "Скин Minecraft должен загружаться с пиксельным стилем, фаской и узором");
    }

    private static void SmokeXamlLoadTest()
    {
        if (System.Windows.Application.Current == null)
        {
            var app = new System.Windows.Application();
            app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PC-Monitoring;component/src/UI/Wpf/Styles/WpfStyles.xaml", UriKind.Absolute)
            });
        }

        var cfg = new Settings();
        cfg.InitDefaultItems();
        var settingsVm = new SettingsViewModel(cfg, null);
        Check(settingsVm.Pages.Count == 6, "Должны создаваться все 6 страниц настроек");

        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.MainPanelPageView { DataContext = settingsVm.Pages[0] };
        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.TaskbarPageView { DataContext = settingsVm.Pages[1] };
        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.MonitorPageView { DataContext = settingsVm.Pages[2] };
        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.ThresholdPageView { DataContext = settingsVm.Pages[3] };
        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.SystemPageView { DataContext = settingsVm.Pages[4] };
        _ = new PCMonitoring.src.UI.Wpf.Views.Settings.PluginPageView { DataContext = settingsVm.Pages[5] };
        _ = new SettingsWindow(settingsVm);

        _ = new ThemeEditorWindow();
        _ = new HardwareInfoWindow();
        _ = new AboutWindow();
        _ = new CleanMemoryWindow();
        _ = new TrafficHistoryWindow(cfg);
        _ = new HardwareTrendWindow(cfg);
        _ = new SpeedTestWindow();
        var ctx = new DownloadContext { Title = "Test", Description = "https://github.com/tichdog/PC-Monitoring", Urls = new[] { "https://example.invalid/file" }, SavePath = Path.Combine(Path.GetTempPath(), "lm_test.bin"), VersionLabel = "v1" };
        _ = new DownloadWindow(ctx, cfg);
        _ = new MainWindow();
        _ = new TooltipWindow();

        var cmVm = new CustomMonitorViewModel(cfg, null);
        cfg.Opacity = 0.6;
        var cmWindow = new CustomMonitorWindow(cfg, null, null);
        Check(Math.Abs(cmWindow.Opacity - 0.6) < 0.001, "Пользовательский монитор получает прозрачность из настроек");
        var aboutForOpacity = new AboutWindow();
        var settingsForOpacity = new SettingsWindow(settingsVm);
        WindowOpacity.Apply(aboutForOpacity, 0.55);
        Check(Math.Abs(aboutForOpacity.Opacity - 0.55) < 0.001, "Прозрачность применяется к окнам приложения");
        WindowOpacity.Apply(settingsForOpacity, 0.55);
        Check(Math.Abs(settingsForOpacity.Opacity - 1.0) < 0.001, "Окно настроек не становится прозрачным");
        WindowOpacity.ApplyToOpenWindows(0.45);
        Check(Math.Abs(aboutForOpacity.Opacity - 0.45) < 0.001 && Math.Abs(cmWindow.Opacity - 0.45) < 0.001,
            "Общая прозрачность применяется ко всем открытым окнам");
        Check(Math.Abs(settingsForOpacity.Opacity - 1.0) < 0.001, "Общая прозрачность не применяется к окну настроек");
        Check(WindowOpacity.Normalize(0.05) == 0.1 && WindowOpacity.Normalize(5.0) == 1.0, "Прозрачность ограничивается диапазоном 10–100%");
        Check(WindowOpacity.Presets.Contains(0.3) && WindowOpacity.Presets.Contains(1.0), "Пресеты прозрачности доступны всем меню");
        var widgetView = new PCMonitoring.src.UI.Wpf.Views.CustomWidgetView { DataContext = cmVm.Widgets[0] };
        widgetView.Measure(new System.Windows.Size(180, 100));
        widgetView.Arrange(new System.Windows.Rect(0, 0, 180, 100));
        widgetView.UpdateLayout();
        var widgetBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(180, 100, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        widgetBitmap.Render(widgetView);

        // Force WPF OnRender pass for the theme preview / panel surface.
        var preview = new PCMonitoring.src.UI.Wpf.Views.ThemePreviewControl();
        preview.SetTheme(ThemeManager.Current);
        preview.Measure(new System.Windows.Size(320, 700));
        preview.Arrange(new System.Windows.Rect(0, 0, 320, 700));
        preview.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(260, 400, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(preview);

        using (var tray = new PCMonitoring.src.UI.Wpf.Services.TrayIconService())
        {
            tray.Initialize(false);
        }
    }

    private static void CustomMonitorLayoutTest()
    {
        string[] langs = { "ru", "en", "de", "es", "fr", "ja", "ko", "zh", "zh-tw" };
        foreach (var lang in langs)
        {
            LanguageManager.ClearOverrides();
            LanguageManager.Load(lang);
            string title = LanguageManager.T("CustomMonitor.Title");
            Check(!string.IsNullOrWhiteSpace(title) && !title.StartsWith("CustomMonitor."), "Нет перевода CustomMonitor.Title для " + lang);
            string menu = LanguageManager.T("Menu.CustomMonitor");
            Check(!string.IsNullOrWhiteSpace(menu) && !menu.StartsWith("Menu."), "Нет перевода Menu.CustomMonitor для " + lang);
            foreach (string key in new[] { "Configure", "PaletteTitle", "MoveTopLeft", "StyleTile", "SaveError", "CategoryPlugins", "CategoryElements", "FontTitle", "FontValue", "WindowSize", "SizeVertical", "CropToContent", "ShowHeader", "ShowBorder", "ShowBorderTip", "ShowWindowBackground", "ShowBackground", "ShowBackgroundTip", "TitleSize", "ValueSize", "SelectedCount", "MultiSelectionHint" })
            {
                string v = LanguageManager.T("CustomMonitor." + key);
                Check(!string.IsNullOrWhiteSpace(v) && !v.StartsWith("CustomMonitor."), $"Нет перевода CustomMonitor.{key} для {lang}");
            }
        }
        LanguageManager.ClearOverrides();
        LanguageManager.Load("ru");

        var def = CustomMonitorLayoutStore.CreateDefaultLayout();
        Check(def.Widgets.Count >= 6, "Стандартный макет должен содержать элементы");
        Check(def.Widgets.All(w => w.X >= 0 && w.Y >= 0 && w.X + w.Width <= def.Width + 0.01 && w.Y + w.Height <= def.Height + 0.01),
            "Элементы стандартного макета должны помещаться в холст");
        Check(def.Widgets.Select(w => w.Id).Distinct().Count() == def.Widgets.Count, "ID элементов должны быть уникальными");
        Check(Math.Abs(def.Width % def.GridSize) < 0.01 && Math.Abs(def.Height % def.GridSize) < 0.01, "Размер холста должен быть кратен сетке");
        Check(def.Widgets.All(w => Math.Abs(w.X % def.GridSize) < 0.01 && Math.Abs(w.Y % def.GridSize) < 0.01),
            "Позиции стандартного макета должны быть выровнены по сетке");
        Check(def.TitleFontSize == CustomMonitorLayoutStore.DefaultTitleFontSize &&
              def.ValueFontSize == CustomMonitorLayoutStore.DefaultValueFontSize,
            "Стандартные размеры шрифтов названий и значений должны различаться и быть заданы по умолчанию");

        string json = CustomMonitorLayoutStore.Serialize(def);
        Check(json.Contains("\"Widgets\""), "JSON макета должен содержать Widgets");
        var parsed = CustomMonitorLayoutStore.Deserialize(json);
        Check(parsed.Widgets.Count == def.Widgets.Count, "Количество элементов после JSON roundtrip");
        for (int i = 0; i < def.Widgets.Count; i++)
        {
            var a = def.Widgets[i];
            var b = parsed.Widgets[i];
            Check(a.Kind == b.Kind && a.MetricKey == b.MetricKey && a.Style == b.Style, "Тип/ключ/стиль элемента должны сохраняться");
            Check(Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01 &&
                  Math.Abs(a.Width - b.Width) < 0.01 && Math.Abs(a.Height - b.Height) < 0.01, "Геометрия элемента должна сохраняться");
        }
        var defStyled = CustomMonitorLayoutStore.Deserialize(json);
        Check(Math.Abs(defStyled.TitleFontSize - def.TitleFontSize) < 0.01 &&
              Math.Abs(defStyled.ValueFontSize - def.ValueFontSize) < 0.01,
            "Размеры шрифтов названий и значений должны сохраняться в JSON");

        var legacyJson = CustomMonitorLayoutStore.Deserialize("{\"Widgets\":[]}");
        Check(legacyJson.TitleFontSize == CustomMonitorLayoutStore.DefaultTitleFontSize &&
              legacyJson.ValueFontSize == CustomMonitorLayoutStore.DefaultValueFontSize,
            "Старый JSON без размеров шрифтов получает значения по умолчанию");
        var borderDefault = CustomMonitorLayoutStore.Deserialize("{\"Widgets\":[{\"Kind\":\"metric\",\"MetricKey\":\"CPU.Load\"}]}");
        Check(borderDefault.Widgets.Count == 1 && borderDefault.Widgets[0].ShowBorder,
            "Рамка элемента включена по умолчанию");
        var noBorder = CustomMonitorLayoutStore.Deserialize(
            CustomMonitorLayoutStore.Serialize(new CustomMonitorLayout
            {
                Widgets = new List<CustomWidgetConfig>
                {
                    new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Load", ShowBorder = false, ShowBackground = false, TitleFontSize = 21, ValueFontSize = 37 },
                    new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Temp", TitleFontSize = 999, ValueFontSize = -5 }
                }
            }));
        Check(noBorder.Widgets.Count == 2 && !noBorder.Widgets[0].ShowBorder && !noBorder.Widgets[0].ShowBackground,
            "Отключённые рамка и фон элемента сохраняются в JSON");
        Check(noBorder.Widgets[0].TitleFontSize == 21 && noBorder.Widgets[0].ValueFontSize == 37,
            "Индивидуальные размеры текста элемента сохраняются в JSON");
        Check(noBorder.Widgets[1].TitleFontSize == CustomMonitorLayoutStore.MaxFontSize && noBorder.Widgets[1].ValueFontSize == 0,
            "Индивидуальные размеры текста нормализуются (0 = общий, верхний предел ограничен)");
        Check(CustomMonitorLayoutStore.Deserialize("{\"Widgets\":[{\"Kind\":\"metric\",\"MetricKey\":\"CPU.Load\"}]}")
            .Widgets[0].ShowBackground, "Фон элемента включён по умолчанию");
        Check(CustomMonitorLayoutStore.Deserialize("{\"Widgets\":[{\"Kind\":\"metric\",\"MetricKey\":\"CPU.Load\"}]}")
            .Widgets[0].TitleFontSize == 0, "Индивидуальный размер текста по умолчанию не задан (0)");
        Check(noBorder.Widgets[0].TitleFontSize != noBorder.Widgets[0].ValueFontSize, "Размеры названия и значения независимы");

        var dirty = new CustomMonitorLayout
        {
            Width = 10,
            Height = 99999,
            GridSize = 1,
            TitleFontSize = 1,
            ValueFontSize = 999,
            Widgets = new List<CustomWidgetConfig>
            {
                new() { Id = "", Kind = "metric", MetricKey = "CPU.Load", X = -50, Y = 5000, Width = -3, Height = 99999, Style = "weird" },
                new() { Id = "empty", Kind = "metric", MetricKey = "", X = 0, Y = 0 },
                new() { Id = "bad", Kind = "label", MetricKey = "CPU.Temp", Title = null!, X = 9999, Y = -10, Width = 10, Height = 5, Style = "weird" },
                new() { Id = "bad", Kind = "unknown-kind", MetricKey = "", X = 0, Y = 0 },
                null!
            }
        };
        var norm = CustomMonitorLayoutStore.Normalize(dirty);
        Check(norm.Width == CustomMonitorLayoutStore.MinCanvasWidth, "Ширина холста должна ограничиваться минимумом");
        Check(norm.Height == CustomMonitorLayoutStore.MaxCanvasHeight, "Высота холста должна ограничиваться максимумом");
        Check(norm.GridSize == (int)CustomMonitorLayoutStore.MinGridSize, "Размер сетки ограничивается");
        Check(norm.TitleFontSize == CustomMonitorLayoutStore.MinFontSize &&
              norm.ValueFontSize == CustomMonitorLayoutStore.MaxFontSize,
            "Размеры шрифтов названий и значений ограничиваются при загрузке");
        Check(norm.Widgets.Count == 2, "Некорректные элементы без ключа должны отбрасываться");
        Check(norm.Widgets.All(w => !string.IsNullOrWhiteSpace(w.Id)), "Пустые ID должны генерироваться");
        Check(norm.Widgets.Select(w => w.Id).Distinct().Count() == 2, "Дубли ID должны устраняться");
        var first = norm.Widgets[0];
        Check(first.X >= 0 && first.Y >= 0 && first.X + first.Width <= norm.Width + 0.01 && first.Y + first.Height <= norm.Height + 0.01,
            "Элемент должен вписываться в холст после Normalize");
        Check(first.Style == CustomWidgetStyles.Tile, "Неизвестный стиль заменяется на tile");
        Check(first.Width >= CustomMonitorLayoutStore.GetMinWidth(CustomWidgetKinds.Metric), "Минимальная ширина элемента");
        var label = norm.Widgets[1];
        Check(label.Kind == CustomWidgetKinds.Label && label.MetricKey == "" && label.Title == "", "Метка очищается от ключа показателя и null-заголовка");
        Check(label.Width >= CustomMonitorLayoutStore.GetMinWidth(CustomWidgetKinds.Label) &&
              label.Height >= CustomMonitorLayoutStore.GetMinHeight(CustomWidgetKinds.Label), "Минимальные размеры метки");
        Check(label.X + label.Width <= norm.Width + 0.01 && label.Y + label.Height <= norm.Height + 0.01, "Метка вписывается в холст");

        Check(CustomMonitorCatalog.GetCategoryKey(new MonitorItemConfig { Key = "CPU.Load" }) == "CPU", "Категория CPU");
        Check(CustomMonitorCatalog.GetCategoryKey(new MonitorItemConfig { Key = "MEM.Load" }) == "HOST", "Категория HOST");
        Check(CustomMonitorCatalog.GetCategoryKey(new MonitorItemConfig { Key = "DASH.HOST" }) == "DASH", "DASH.HOST в категории DASH");
        Check(CustomMonitorCatalog.GetCategoryKey(new MonitorItemConfig { Key = "DASH.weather-1.temp" }) == CustomMonitorCatalog.CategoryPlugins,
            "Плагинные DASH-ключи в категории PLUGINS");
        Check(CustomMonitorCatalog.GetCategoryKey(new MonitorItemConfig { Key = "GPU.gpu-nvidia-0.Load" }) == "GPU", "Устройство GPU в категории GPU");
        Check(CustomMonitorCatalog.GetCategoryTitle("CPU") == LanguageManager.T("Groups.CPU"), "Локализованное имя категории");
        Check(CustomMonitorCatalog.GetCategoryTitle(CustomMonitorCatalog.CategoryElements) == LanguageManager.T("CustomMonitor.CategoryElements"),
            "Категория виджетов");

        var cfg = new Settings();
        cfg.InitDefaultItems();
        cfg.CustomMonitor.Layout = def;
        cfg.CustomMonitor.Position = new AppPoint(12, 34);
        cfg.CustomMonitor.Visible = true;
        cfg.CustomMonitor.ShowHeader = false;
        cfg.CustomMonitor.ShowWindowBackground = false;
        var clone = cfg.DeepClone();
        Check(clone.CustomMonitor.Visible && clone.CustomMonitor.Position.X == 12 && clone.CustomMonitor.Position.Y == 34 &&
              !clone.CustomMonitor.ShowHeader && !clone.CustomMonitor.ShowWindowBackground,
            "Настройки пользовательского монитора должны сериализоваться в Settings");
        Check(new CustomMonitorSettings().ShowHeader && new CustomMonitorSettings().ShowWindowBackground,
            "Заголовок и фон окна показываются по умолчанию");
        Check(clone.CustomMonitor.Layout != null && clone.CustomMonitor.Layout.Widgets.Count == def.Widgets.Count,
            "Макет должен сериализоваться внутри Settings");

        string tempDir = Path.Combine(Path.GetTempPath(), "pcmon_cm_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string file = Path.Combine(tempDir, "layout.json");
            CustomMonitorLayoutStore.SaveFile(file, def);
            Check(File.Exists(file), "Файл макета должен создаваться");
            var loaded = CustomMonitorLayoutStore.LoadFile(file);
            Check(loaded.Widgets.Count == def.Widgets.Count && loaded.Widgets[0].MetricKey == def.Widgets[0].MetricKey, "Загрузка файла макета");

            bool threw = false;
            try { CustomMonitorLayoutStore.Deserialize("{ not json"); } catch { threw = true; }
            Check(threw, "Повреждённый JSON должен отклоняться");

            threw = false;
            CustomMonitorLayout? cleaned = null;
            try { cleaned = CustomMonitorLayoutStore.Deserialize("{\"Widgets\":[{\"Kind\":\"metric\",\"MetricKey\":\"\"}]}"); } catch { threw = true; }
            Check(!threw && cleaned != null && cleaned.Widgets.Count == 0, "Макет с пустым элементом должен загружаться с очисткой");

            threw = false;
            try { CustomMonitorLayoutStore.LoadFile(Path.Combine(tempDir, "missing.json")); } catch { threw = true; }
            Check(threw, "Отсутствующий файл макета должен выдавать ошибку");
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void CustomMonitorViewModelTest()
    {
        static bool HasOverlap(IReadOnlyList<CustomWidgetViewModel> widgets)
        {
            for (int i = 0; i < widgets.Count; i++)
            {
                for (int j = i + 1; j < widgets.Count; j++)
                {
                    var a = widgets[i];
                    var b = widgets[j];
                    if (a.X < b.X + b.Width - 0.01 && a.X + a.Width > b.X + 0.01 &&
                        a.Y < b.Y + b.Height - 0.01 && a.Y + a.Height > b.Y + 0.01)
                        return true;
                }
            }
            return false;
        }

        LanguageManager.Load("ru");
        var cfg = new Settings();
        cfg.InitDefaultItems();
        var vm = new CustomMonitorViewModel(cfg, null);

        Check(vm.Widgets.Count == 8, "Стандартный макет должен создать 8 виджетов");
        Check(ReferenceEquals(vm.Layout, cfg.CustomMonitor.Layout), "Layout должен храниться в настройках");
        Check(vm.Categories.Any(c => c.Key == "CPU") && vm.Categories.Any(c => c.Key == "GPU") &&
              vm.Categories.Any(c => c.Key == "HOST") && vm.Categories.Any(c => c.Key == CustomMonitorCatalog.CategoryElements),
            "Палитра должна содержать категории CPU/GPU/HOST/Виджеты");
        Check(vm.Categories.Any(c => c.Key == "DASH") && vm.Categories.Any(c => c.Key == "NET") && vm.Categories.Any(c => c.Key == "DATA"),
            "Палитра должна содержать категории DASH/NET/DATA");
        var elements = vm.Categories.First(c => c.Key == CustomMonitorCatalog.CategoryElements);
        Check(elements.Items.Any(i => i.Kind == CustomWidgetKinds.Clock) &&
              elements.Items.Any(i => i.Kind == CustomWidgetKinds.Date) &&
              elements.Items.Any(i => i.Kind == CustomWidgetKinds.Label), "Категория виджетов содержит часы/дату/метку");
        Check(vm.Widgets.All(w => w.Width > 0 && w.Height > 0 && w.X >= 0 && w.Y >= 0 && !string.IsNullOrEmpty(w.ValueText)),
            "Виджеты должны иметь корректную геометрию и значение");
        Check(vm.CanvasBackgroundBrush is System.Windows.Media.SolidColorBrush initialBg && initialBg.Color.A > 0, "Фон холста включён по умолчанию");
        vm.SetCanvasBackgroundVisible(false);
        Check(vm.CanvasBackgroundBrush is System.Windows.Media.SolidColorBrush hiddenBg && hiddenBg.Color.A == 0, "Фон холста можно сделать прозрачным");
        vm.RefreshTheme();
        Check(vm.CanvasBackgroundBrush is System.Windows.Media.SolidColorBrush stillHidden && stillHidden.Color.A == 0, "Прозрачный фон сохраняется при смене темы");
        vm.SetCanvasBackgroundVisible(true);
        Check(vm.CanvasBackgroundBrush is System.Windows.Media.SolidColorBrush shownBg && shownBg.Color.A > 0, "Фон холста возвращается");

        vm.SearchText = "Часы";
        Check(vm.Categories.Count == 1 && vm.Categories[0].Items.Any(i => i.Kind == CustomWidgetKinds.Clock),
            "Поиск по палитре должен фильтровать категории");
        vm.SearchText = "";
        Check(vm.Categories.Count >= 5, "После очистки поиска возвращаются все категории");

        var cpuItem = vm.Categories.First(c => c.Key == "CPU").Items.First(i => i.MetricKey == "CPU.Load");
        var added = vm.AddWidget(cpuItem, 400, 115);
        Check(added != null && ReferenceEquals(vm.SelectedWidget, added), "Добавленный виджет должен выделяться");
        Check(vm.Widgets.Count == 9 && vm.Layout.Widgets.Contains(added!.Config), "Виджет добавляется в Layout");
        Check(added.X >= 0 && added.X + added.Width <= vm.Layout.Width + 0.01 &&
              added.Y >= 0 && added.Y + added.Height <= vm.Layout.Height + 0.01, "Добавленный виджет в пределах холста");
        Check(added.Config.MetricKey == "CPU.Load", "Ключ показателя сохраняется у виджета");
        Check(vm.TitleFontSize == 12 && vm.ValueFontSize == 24, "Стандартные размеры шрифтов в редакторе");
        Check(added.TitleFontSize == 12 && added.ValueFontSize == 24, "Плитка использует базовые размеры шрифтов");
        Check(added.ShowBorder && added.CanToggleBorder, "Рамка карточки включена по умолчанию");
        added.ShowBorder = false;
        Check(!added.Config.ShowBorder && !added.ShowBorder, "Рамку карточки можно отключить");
        Check(added.ShowBackground && added.CanToggleBackground, "Фон карточки включён по умолчанию");
        added.ShowBackground = false;
        Check(!added.Config.ShowBackground && !added.ShowBackground, "Фон карточки можно отключить");
        vm.TitleFontSize = 16;
        vm.ValueFontSize = 40;
        Check(vm.TitleFontSize == 16 && vm.ValueFontSize == 40 && vm.Layout.TitleFontSize == 16 && vm.Layout.ValueFontSize == 40,
            "Размеры шрифтов названий и значений задаются отдельно");
        Check(added.TitleFontSize == 16 && added.ValueFontSize == 40, "Новые размеры применяются к существующим виджетам");
        added.TitleFontSizeInput = 28;
        added.ValueFontSizeInput = 18;
        Check(added.Config.TitleFontSize == 28 && added.TitleFontSize == 28 && added.LabelFontSize == 28 &&
              added.Config.ValueFontSize == 18 && added.ValueFontSize == 18 && added.TitleFontSizeInput == 28 && added.ValueFontSizeInput == 18,
            "Индивидуальные размеры текста названия и значения задаются для элемента");
        vm.TitleFontSize = 20;
        vm.ValueFontSize = 50;
        Check(added.TitleFontSize == 28 && added.ValueFontSize == 18, "Индивидуальные размеры не зависят от общих");
        Check(vm.Widgets[0].TitleFontSize == 20 && vm.Widgets[0].ValueFontSize == 50, "Остальные элементы следуют общим размерам");
        added.TitleFontSizeInput = 0;
        added.ValueFontSizeInput = 0;
        Check(added.Config.TitleFontSize == 0 && added.Config.ValueFontSize == 0 && added.TitleFontSize == 20 && added.ValueFontSize == 50,
            "0 возвращает элементу общие размеры текста");
        vm.TitleFontSize = 16;
        vm.ValueFontSize = 40;
        Check(added.TitleFontSize == 16 && added.ValueFontSize == 40, "Общие размеры снова применяются");

        added.MoveTo(137, 9999);
        Check(Math.Abs(added.X - 140) < 0.01, "Перемещение должно привязываться к сетке (137 -> 140)");
        Check(Math.Abs(added.Y - (vm.Layout.Height - added.Height)) < 0.01, "Перемещение должно ограничиваться холстом");
        added.MoveTo(-500, -500);
        Check(added.X == 0 && added.Y == 0, "Отрицательные координаты ограничиваются нулём");

        added.ResizeBy(5000, 5000);
        Check(added.X + added.Width <= vm.Layout.Width + 0.01 && added.Y + added.Height <= vm.Layout.Height + 0.01,
            "Размер виджета ограничивается холстом");
        added.ResizeBy(-5000, -5000);
        Check(added.Width >= CustomMonitorLayoutStore.GetMinWidth(added.Kind) &&
              added.Height >= CustomMonitorLayoutStore.GetMinHeight(added.Kind), "Минимальный размер виджета соблюдается");

        added.SelectedStyleIndex = 2;
        Check(added.SelectedStyleIndex == 2 && added.Config.Style == CustomWidgetStyles.Compact && added.UsesRowLayout,
            "Стиль виджета переключается");
        Check(Math.Abs(added.ValueFontSize - 26) < 0.01, "Компактный стиль масштабирует базовый размер значения");
        added.ShowBar = false;
        Check(!added.HasBar, "Полосу можно отключить");
        added.ShowBar = true;
        Check(added.HasBar, "Полоса возвращается в компактном стиле");
        added.SelectedStyleIndex = 3;
        Check(added.SelectedStyleIndex == 3 && added.Config.Style == CustomWidgetStyles.Text &&
              added.UsesPlainTextLayout && added.UsesRowLayout && !added.HasBar,
            "Стиль «Только текст» отключает полосу и карточку");
        Check(Math.Abs(added.ValueFontSize - 26) < 0.01, "Текстовый стиль использует уменьшенный размер значения");
        added.SelectedStyleIndex = 2;
        added.Title = "Мой CPU";
        Check(added.DisplayTitle == "Мой CPU", "Пользовательский заголовок отображается");

        added.ValueFontSizeInput = 22;
        var dup = vm.DuplicateWidget(added);
        Check(dup != null && vm.Widgets.Count == 10 && dup.Config.Id != added.Config.Id, "Дублирование виджета");
        Check(dup != null && !dup.ShowBorder && !dup.ShowBackground, "Дубликат сохраняет настройки рамки и фона");
        Check(dup != null && dup.Config.ValueFontSize == 22 && dup.ValueFontSize == 22, "Дубликат сохраняет индивидуальный размер текста");
        added.ValueFontSizeInput = 0;
        vm.RemoveWidget(dup);
        Check(vm.Widgets.Count == 9 && !vm.Layout.Widgets.Any(w => w.Id == dup!.Config.Id), "Удаление виджета");

        var clock = elements.Items.First(i => i.Kind == CustomWidgetKinds.Clock);
        var clockVm = vm.AddWidget(clock);
        Check(clockVm != null && clockVm.IsClock && clockVm.UsesBigLayout, "Виджет часов добавлен");
        Check(clockVm != null && clockVm.CanToggleBorder && clockVm.CanToggleBackground && clockVm.ShowBorder && clockVm.ShowBackground,
            "У часов есть настраиваемые рамка и фон");
        Check(clockVm != null && Math.Abs(clockVm.ValueFontSize - 50) < 0.01, "Часы масштабируют базовый размер значения");
        vm.UpdateSpecialWidgets();
        Check(clockVm != null && !string.IsNullOrEmpty(clockVm.ValueText) && clockVm.ValueText.Contains(':'), "Часы показывают время");

        var dateVm = vm.AddWidget(elements.Items.First(i => i.Kind == CustomWidgetKinds.Date));
        vm.UpdateSpecialWidgets();
        Check(dateVm != null && dateVm.IsDate && !string.IsNullOrEmpty(dateVm.ValueText), "Виджет даты показывает дату");
        Check(dateVm != null && Math.Abs(dateVm.ValueFontSize - 32) < 0.01, "Дата использует свой масштаб размера значения");

        var labelVm = vm.AddWidget(elements.Items.First(i => i.Kind == CustomWidgetKinds.Label));
        Check(labelVm != null && labelVm.IsLabelWidget && labelVm.DisplayTitle == LanguageManager.T("CustomMonitor.DefaultLabelText"),
            "Текстовая метка получает заголовок по умолчанию");
        Check(labelVm != null && Math.Abs(labelVm.LabelFontSize - 22.4) < 0.01 && Math.Abs(labelVm.TitleFontSize - 22.4) < 0.01,
            "Текстовая метка использует размер шрифта названий");
        Check(labelVm != null && !labelVm.CanToggleBorder && !labelVm.CanToggleBackground, "У текстовой метки нет рамки и фона карточки");
        labelVm!.Title = "Заголовок секции";
        Check(labelVm.DisplayTitle == "Заголовок секции", "Текст метки редактируется");
        labelVm.TitleFontSizeInput = 30;
        Check(labelVm.TitleFontSize == 30 && labelVm.LabelFontSize == 30, "Индивидуальный размер текста метки");
        Check(!labelVm.HasValueFont, "У метки нет поля размера значения");
        labelVm.TitleFontSizeInput = 0;
        Check(Math.Abs(labelVm.LabelFontSize - 22.4) < 0.01, "Сброс размера текста метки к общему");

        vm.TitleFontSize = 1;
        vm.ValueFontSize = 999;
        Check(vm.TitleFontSize == 8 && vm.ValueFontSize == 72, "Размеры шрифтов ограничиваются допустимым диапазоном");
        Check(added.TitleFontSize == 8 && Math.Abs(added.ValueFontSize - 46.8) < 0.01, "Ограниченные размеры применяются к виджетам");
        vm.TitleFontSize = 12;
        vm.ValueFontSize = 24;
        Check(vm.TitleFontSize == 12 && vm.ValueFontSize == 24, "Размеры шрифтов можно вернуть к стандартным");

        Check(vm.TryGetContentBounds(out double contentRight, out double contentBottom), "Границы элементов определяются");
        var boundsSnapshot = vm.Widgets.Select(w => (w.X, w.Y, w.Width, w.Height)).ToList();
        vm.SetCanvasSize(10, 10);
        Check(vm.CanvasWidth == (int)Math.Ceiling(contentRight) && vm.CanvasHeight == (int)Math.Ceiling(contentBottom),
            "Холст нельзя уменьшить меньше границ элементов");
        Check(vm.Widgets.Select(w => (w.X, w.Y, w.Width, w.Height)).SequenceEqual(boundsSnapshot),
            "Уменьшение холста не сдвигает и не сжимает элементы");
        vm.SetCanvasSize(1000, 1000);
        Check(vm.CanvasWidth == 1000 && vm.CanvasHeight == 1000, "Размер холста задаётся");
        Check(vm.Widgets.Select(w => (w.X, w.Y, w.Width, w.Height)).SequenceEqual(boundsSnapshot),
            "После увеличения холста элементы остаются на своих местах");

        vm.SetEditMode(true);
        Check(vm.IsEditMode && vm.Widgets.All(w => w.IsEditing) && vm.EmptyHint == LanguageManager.T("CustomMonitor.EmptyEditHint"),
            "Режим редактирования включается");
        vm.SelectWidget(added);
        Check(vm.HasSelection && added.IsSelected, "Выделение виджета");
        vm.SetEditMode(false);
        Check(!vm.IsEditMode && vm.SelectedWidget == null && !added.IsSelected && !added.IsEditing,
            "Выход из режима редактирования снимает выделение");

        var small = new CustomMonitorLayout
        {
            Width = 400,
            Height = 200,
            TitleFontSize = 18,
            ValueFontSize = 36,
            Widgets = new List<CustomWidgetConfig>
            {
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "GPU.Temp", X = 10, Y = 10, Width = 180, Height = 100 }
            }
        };
        bool resized = false;
        vm.CanvasSizeChanged += () => resized = true;
        vm.ApplyLayout(small);
        Check(vm.Widgets.Count == 1 && vm.Widgets[0].MetricKey == "GPU.Temp" && vm.CanvasWidth == 400 && vm.CanvasHeight == 200,
            "ApplyLayout заменяет макет и размер холста");
        Check(vm.TitleFontSize == 18 && vm.ValueFontSize == 36 && vm.Widgets[0].TitleFontSize == 18 && vm.Widgets[0].ValueFontSize == 36,
            "ApplyLayout применяет размеры шрифтов из макета");
        Check(resized, "ApplyLayout должен уведомлять об изменении размера холста");

        string path = Path.Combine(Path.GetTempPath(), "cm_vm_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            vm.SaveLayoutToFile(path);
            Check(File.Exists(path), "SaveLayoutToFile создаёт файл");
            var vm2 = new CustomMonitorViewModel(cfg, null);
            Check(vm2.Widgets.Count == 1 && vm2.Widgets[0].MetricKey == "GPU.Temp", "Макет сохраняется внутри Settings");
            Check(vm2.TitleFontSize == 18 && vm2.ValueFontSize == 36, "Размеры шрифтов сохраняются в Settings");
            vm2.ResetToDefaultLayout();
            Check(vm2.Widgets.Count == 8 && vm2.TitleFontSize == 12 && vm2.ValueFontSize == 24, "Сброс к стандартному макету");
            vm2.LoadLayoutFromFile(path);
            Check(vm2.Widgets.Count == 1 && vm2.Widgets[0].MetricKey == "GPU.Temp", "Загрузка макета из файла");
            Check(vm2.TitleFontSize == 18 && vm2.ValueFontSize == 36, "Загрузка файла восстанавливает размеры шрифтов");
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }

        vm.SetCanvasSize(50, 50);
        Check(vm.CanvasWidth == 190 && vm.CanvasHeight == 110, "Холст нельзя сжать меньше одного элемента с отступами");
        Check(vm.Widgets[0].X == 10 && vm.Widgets[0].Y == 10 && vm.Widgets[0].Width == 180 && vm.Widgets[0].Height == 100,
            "Элемент не сжимается при уменьшении холста");
        vm.SetCanvasSize(800, 400);
        Check(vm.CanvasWidth == 800 && vm.CanvasHeight == 400 && vm.Widgets[0].X == 10 && vm.Widgets[0].Width == 180,
            "После увеличения холста элемент сохраняет позицию и размер");

        var shifted = new CustomMonitorLayout
        {
            Width = 700,
            Height = 500,
            GridSize = 10,
            SnapToGrid = true,
            Widgets = new List<CustomWidgetConfig>
            {
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Load", X = 50, Y = 60, Width = 180, Height = 100 },
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Temp", X = 300, Y = 220, Width = 180, Height = 80 }
            }
        };
        vm.ApplyLayout(shifted);
        bool cropEvent = false;
        vm.CanvasSizeChanged += () => cropEvent = true;
        Check(vm.FitCanvasToContent(), "Холст должен обрезаться по содержимому");
        Check(vm.CanvasWidth == 430 && vm.CanvasHeight == 240, "Размер холста точно равен области элементов, без отступов");
        Check(cropEvent, "Обрезка холста уведомляет об изменении размера");
        Check(vm.Widgets[0].X == 0 && vm.Widgets[0].Y == 0, "Первый элемент прижат к левому верхнему углу");
        Check(vm.Widgets[1].X == 250 && vm.Widgets[1].Y == 160, "Второй элемент сохраняет взаимное расположение без отступов");
        Check(!vm.FitCanvasToContent(), "Повторная обрезка уже обрезанного холста ничего не меняет");

        var flush = new CustomMonitorLayout
        {
            Width = 500,
            Height = 300,
            Widgets = new List<CustomWidgetConfig>
            {
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Load", X = 0, Y = 0, Width = 110, Height = 100 },
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Temp", X = 110, Y = 0, Width = 110, Height = 100 }
            }
        };
        vm.ApplyLayout(flush);
        Check(vm.FitCanvasToContent(), "Холст с элементами вплотную к углу обрезается");
        Check(vm.CanvasWidth == 220 && vm.CanvasHeight == 100, "Вплотную расположенные элементы не получают внешних отступов");
        Check(vm.Widgets[0].X == 0 && vm.Widgets[0].Y == 0 && vm.Widgets[1].X == 110 && vm.Widgets[1].Y == 0,
            "Элементы, прижатые к углу, остаются на месте");
        vm.ResetToDefaultLayout();
        Check(!vm.FitCanvasToContent(), "Стандартный макет уже плотно обрезан по содержимому");

        vm.ApplySizePresetLayout(360, 640, 360, 1000);
        Check(vm.CanvasWidth == 360 && vm.CanvasHeight == 870, "Вертикальный пресет задаёт ширину и растёт по высоте под элементы");
        Check(vm.Widgets.All(w => w.X >= 0 && w.Y >= 0 && w.X + w.Width <= 360.01 && w.Y + w.Height <= 870.01),
            "Вертикальный пресет: элементы помещаются в холст");
        Check(vm.Widgets.All(w => w.Width == 180), "Вертикальный пресет сохраняет ширину элементов");
        Check(!HasOverlap(vm.Widgets), "Вертикальный пресет: элементы перестроены без наложений");
        vm.ApplySizePresetLayout(1000, 320, 1000, 1000);
        Check(vm.CanvasWidth == 1000 && vm.CanvasHeight == 320, "Широкий пресет задаёт размер холста");
        Check(vm.Widgets.All(w => w.X >= 0 && w.Y >= 0 && w.X + w.Width <= 1000.01 && w.Y + w.Height <= 320.01 && w.Width == 180),
            "Широкий пресет сохраняет ширину элементов и помещает их в холст");
        Check(!HasOverlap(vm.Widgets), "Широкий пресет: элементы не перекрываются");

        vm.ClearLayout();
        Check(!vm.FitCanvasToContent(), "Пустой макет не обрезается");
        Check(vm.Widgets.Count == 0 && vm.Layout.Widgets.Count == 0 && vm.IsEmpty, "Очистка макета");
        Check(vm.EmptyHint == LanguageManager.T("CustomMonitor.EmptyViewHint"), "Подсказка пустого холста в режиме просмотра");

        LanguageManager.Load("en");
        vm.RefreshLanguage();
        Check(vm.UiTitle == "My monitor", "Смена языка обновляет строки окна");
        Check(vm.Categories.Any(c => c.Title == "Widgets"), "Смена языка обновляет категории палитры");
        LanguageManager.Load("ru");
        vm.RefreshLanguage();
        Check(vm.UiTitle == "Мой монитор", "Русский язык возвращается");
    }

    private static void CustomMonitorMultiSelectTest()
    {
        LanguageManager.Load("ru");
        var cfg = new Settings();
        cfg.InitDefaultItems();
        cfg.CustomMonitor.Layout = new CustomMonitorLayout
        {
            Width = 800,
            Height = 400,
            GridSize = 10,
            SnapToGrid = true,
            Widgets = new List<CustomWidgetConfig>
            {
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Load", X = 10, Y = 10, Width = 110, Height = 60 },
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "CPU.Temp", X = 130, Y = 10, Width = 110, Height = 60 },
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "GPU.Load", X = 10, Y = 90, Width = 110, Height = 60 },
                new() { Kind = CustomWidgetKinds.Metric, MetricKey = "GPU.Temp", X = 300, Y = 300, Width = 110, Height = 60 }
            }
        };
        var vm = new CustomMonitorViewModel(cfg, null);
        vm.SetEditMode(true);
        var a = vm.Widgets[0];
        var b = vm.Widgets[1];
        var c = vm.Widgets[2];
        var d = vm.Widgets[3];

        Check(!vm.HasSelection && vm.SelectedCount == 0, "Изначально ничего не выделено");
        vm.SelectWidget(a);
        Check(vm.HasSelection && vm.HasSingleSelection && !vm.HasMultiSelection && ReferenceEquals(vm.SelectedWidget, a),
            "Одиночное выделение");
        Check(a.IsSelected && a.ShowResizeHandle && !b.IsSelected && !b.ShowResizeHandle, "Ручка ресайза только у одиночного выделения");

        vm.ToggleWidgetSelection(b);
        Check(vm.HasMultiSelection && vm.SelectedCount == 2 && vm.SelectedWidget == null && vm.HasSelection,
            "Shift-клик добавляет второй элемент в выделение");
        Check(a.IsSelected && b.IsSelected && !a.ShowResizeHandle && !b.ShowResizeHandle,
            "При мультивыделении рамки видны у всех, ручки ресайза скрыты");

        vm.ToggleWidgetSelection(a);
        Check(vm.HasSingleSelection && vm.SelectedCount == 1 && b.IsSelected && !a.IsSelected &&
              ReferenceEquals(vm.SelectedWidget, b) && b.ShowResizeHandle,
            "Повторный Shift-клик убирает элемент из выделения");

        vm.SelectWidgetsInRect(new Rect(0, 0, 240, 160), additive: false);
        Check(vm.SelectedCount == 3 && a.IsSelected && b.IsSelected && c.IsSelected && !d.IsSelected,
            "Рамка мышью выделяет пересекающиеся элементы");
        vm.SelectWidgetsInRect(new Rect(290, 290, 120, 80), additive: true);
        Check(vm.SelectedCount == 4 && d.IsSelected && a.IsSelected, "Shift+рамка добавляет элементы к выделению");
        vm.SelectWidgetsInRect(new Rect(500, 100, 50, 50), additive: false);
        Check(vm.SelectedCount == 0, "Рамка вне элементов сбрасывает выделение");

        vm.SelectWidgetsInRect(new Rect(0, 0, 240, 160), additive: false);
        vm.BeginSelectionDrag(a);
        vm.MoveSelectionTo(a.X + 20, a.Y + 20);
        Check(a.X == 30 && a.Y == 30 && b.X == 150 && b.Y == 30 && c.X == 30 && c.Y == 110,
            "Групповое перемещение двигает все выделенные элементы на одну дельту");
        Check(d.X == 300 && d.Y == 300, "Невыделенный элемент остаётся на месте");
        vm.MoveSelectionTo(5000, 5000);
        Check(b.X + b.Width == 800 && c.Y + c.Height == 400 && a.X == 570 && a.Y == 260,
            "Групповое перемещение ограничивается границами холста без слипания");
        vm.EndSelectionDrag();

        vm.SelectWidgetsInRect(new Rect(560, 250, 240, 160), additive: false);
        Check(vm.SelectedCount == 3, "Выделение после группового перемещения");
        int before = vm.Widgets.Count;
        vm.DuplicateSelected();
        Check(vm.Widgets.Count == before + 3 && vm.SelectedCount == 3 && vm.HasMultiSelection,
            "Дублирование нескольких выделенных элементов");
        Check(vm.SelectedWidgets.All(w => w.IsSelected && !w.ShowResizeHandle), "Дубликаты выделены группой");
        Check(vm.Widgets.Count(w => w.IsSelected) == 3 && !a.IsSelected, "Исходные элементы сняты с выделения после дублирования");
        vm.RemoveSelected();
        Check(vm.Widgets.Count == before && vm.SelectedCount == 0 && vm.Widgets.Count == 4,
            "Удаление выбранных удаляет всю группу");
        Check(vm.Widgets.Contains(a) && vm.Widgets.Contains(b) && vm.Widgets.Contains(c) && vm.Widgets.Contains(d),
            "Исходные элементы остаются после удаления дубликатов");

        vm.SelectWidget(a);
        vm.ToggleWidgetSelection(b);
        vm.SelectWidget(null);
        Check(!vm.HasSelection && !a.IsSelected && !b.IsSelected && vm.SelectedCount == 0, "Сброс выделения");
        vm.SelectWidget(a);
        vm.SetEditMode(false);
        Check(!vm.HasSelection && !a.IsSelected && !a.IsEditing, "Выход из редактора снимает выделение");
    }

    private static void FpsParsingTest()
    {
        const string header = "Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents,AllowsTearing,PresentMode,msUntilRenderComplete,msUntilDisplayed,msBetweenDisplayChange";
        Check(PresentMonCsv.TryParseHeader(header, out var cols) && cols != null, "Заголовок PresentMon CSV распознаётся");
        Check(PresentMonCsv.TryParseFrame(
            @"C:\Games\game.exe,1234,0x1,DXGI,1,0,0,10.500000,0.150,6.060,0,Hardware Composed: Independent Flip,1.0,1.5,6.061",
            cols!, out var frame), "Строка кадра PresentMon разбирается");
        Check(frame.ProcessId == 1234 && Math.Abs(frame.TimeSeconds - 10.5) < 0.0001 && !frame.Dropped &&
              Math.Abs(frame.MsBetweenPresents - 6.06) < 0.0001 && Math.Abs(frame.MsBetweenDisplayChange - 6.061) < 0.0001,
            "Поля кадра PresentMon разобраны");
        Check(!PresentMonCsv.TryParseFrame("Application,ProcessID", cols!, out _), "Короткая/битая строка отклоняется");

        Check(PresentMonCsv.TryParseFrame(
            "\"C:\\Games\\My, Game\\game.exe\",4321,0x1,DXGI,1,0,1,10.500000,0.1,5.0,0,Hardware: Legacy Flip,0.1,0.1,0",
            cols!, out var droppedFrame), "Строка с запятой в имени приложения разбирается");
        Check(droppedFrame.ProcessId == 4321 && droppedFrame.Dropped, "Флаг Dropped распознаётся");
        Check(!PresentMonCsv.TryParseHeader("<error>,2088,0x0,Other,-1,0,0,0.01,0,5.8,0,Hardware: Legacy Flip,0.2,5.4,6.0", out _),
            "Служебные строки <error> не принимаются за заголовок");

        // 179 present attempts with 14 dropped frames = 165 displayed frames at 165 Hz.
        var samples = new List<FrameTimingSample>();
        for (int i = 0; i < 179; i++)
        {
            if ((i % 12) == 11) continue;
            samples.Add(new FrameTimingSample { TimeSeconds = i / 179.0, FrameMs = 1000.0 / 165.0 });
        }
        double fps = PresentMonCsv.ComputeRollingFps(samples, samples[^1].TimeSeconds, 1.25);
        Check(Math.Abs(fps - 165.0) < 1.5, "FPS считается по отображаемым кадрам, а не по числу Present-событий (165, не 179)");

        var fallback = new List<FrameTimingSample>();
        for (int i = 0; i < 120; i++)
            fallback.Add(new FrameTimingSample { TimeSeconds = i / 120.0, FrameMs = 0 });
        double fallbackFps = PresentMonCsv.ComputeRollingFps(fallback, fallback[^1].TimeSeconds, 1.25);
        Check(Math.Abs(fallbackFps - 120.0) < 1.5, "Резервный расчёт FPS по временным меткам кадров");

        var old = new List<FrameTimingSample>
        {
            new() { TimeSeconds = 0, FrameMs = 100 },
            new() { TimeSeconds = 0.5, FrameMs = 100 },
            new() { TimeSeconds = 2.0, FrameMs = 10 },
            new() { TimeSeconds = 2.01, FrameMs = 10 }
        };
        double recentFps = PresentMonCsv.ComputeRollingFps(old, 2.01, 1.25);
        Check(Math.Abs(recentFps - 100.0) < 2.0, "Старые кадры вне окна не влияют на FPS");
    }
}
