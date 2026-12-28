using System.Globalization;
using System.IO;
using System.Reflection;
using PCMonitoring;
using PCMonitoring.src.Core;
using PCMonitoring.src.Core.Actions;
using PCMonitoring.src.Plugins;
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
}
