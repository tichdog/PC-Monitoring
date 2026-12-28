using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.Views;
using LiteMonitor.src.UI.Wpf.Win32;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    public sealed class SettingsDraftSession
    {
        public Settings Live { get; }
        public Settings Draft { get; }

        public SettingsDraftSession(Settings live)
        {
            Live = live;
            Draft = live.DeepClone();
        }

        /// <summary>
        /// Commits draft into live settings via SettingsChanger.Merge and rebases draft monitor items.
        /// Returns whether AutoStart changed.
        /// </summary>
        public bool Commit(Action<Settings>? saveLive = null)
        {
            bool oldAutoStart = Live.AutoStart;
            SettingsChanger.Merge(Live, Draft);
            bool autoStartChanged = oldAutoStart != Live.AutoStart;
            if (saveLive != null) saveLive(Live);
            else Live.Save();
            SettingsChanger.RebaseDraftMonitorItems(Live, Draft);
            return autoStartChanged;
        }
    }

    public abstract class SettingsPageViewModel : ObservableObject
    {
        protected Settings Draft { get; }
        protected SettingsViewModel? Host { get; }

        protected SettingsPageViewModel(Settings draft, SettingsViewModel? host)
        {
            Draft = draft;
            Host = host;
        }

        public abstract string Title { get; }
        public virtual void OnShow() { }
        public virtual void Save() { }
        public virtual void RefreshAll() => OnPropertyChanged(string.Empty);
    }

    public sealed class SettingsViewModel : ObservableObject
    {
        public Settings Live { get; }
        public Settings Draft { get; }
        public SettingsDraftSession Session { get; }
        public AppController? App { get; }

        public IReadOnlyList<SettingsPageViewModel> Pages { get; }
        public ObservableCollection<PageNavItem> NavItems { get; } = new();

        private SettingsPageViewModel? _selectedPage;
        public SettingsPageViewModel? SelectedPage
        {
            get => _selectedPage;
            set
            {
                if (SetProperty(ref _selectedPage, value))
                {
                    value?.OnShow();
                }
            }
        }

        public event Action<bool>? RequestClose;

        public SettingsViewModel(Settings live, AppController? app)
        {
            Live = live;
            App = app;
            Session = new SettingsDraftSession(live);
            Draft = Session.Draft;

            Pages = new SettingsPageViewModel[]
            {
                new MainPanelPageViewModel(Draft, this),
                new TaskbarPageViewModel(Draft, this),
                new MonitorPageViewModel(Draft, this),
                new ThresholdPageViewModel(Draft, this),
                new SystemPageViewModel(Draft, this),
                new PluginPageViewModel(Draft, this)
            };

            foreach (var page in Pages)
            {
                NavItems.Add(new PageNavItem(page));
            }
            SelectedPage = Pages[0];
        }

        public void SelectPage(string key)
        {
            if (key == "System") key = "System";
            var page = key switch
            {
                "MainPanel" => Pages[0],
                "Taskbar" => Pages[1],
                "Monitor" => Pages[2],
                "Threshold" => Pages[3],
                "System" => Pages[4],
                "Plugins" => Pages[5],
                _ => Pages[0]
            };
            SelectedPage = page;
        }

        public void RefreshPages()
        {
            foreach (var page in Pages) page.RefreshAll();
        }

        public void CheckSafeVisibility()
        {
            if (Draft.HideMainForm && Draft.HideTrayIcon && !Draft.ShowTaskbar)
            {
                MessageBox.Show(LanguageManager.T("Settings.SafeVisibilityWarning"), LanguageManager.T("Menu.SettingsPanel"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Draft.HideTrayIcon = false;
                Draft.ShowTaskbar = true;
            }
        }

        public void ApplySettings()
        {
            foreach (var page in Pages) page.Save();

            if ((Draft.HideMainForm || Draft.ClickThrough) &&
                (!Draft.ShowTaskbar || Draft.TaskbarClickThrough) &&
                Draft.HideTrayIcon)
            {
                Draft.HideTrayIcon = false;
                MessageBox.Show(LanguageManager.T("Settings.NoInteractiveWarning"), "LiteMonitor",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            bool autoStartChanged = Session.Commit(_ => { });
            Live.Save();
            App?.ApplyAllSettings(autoStartChanged);

            foreach (var page in Pages) page.RefreshAll();
        }

        public bool ApplyAndClose()
        {
            ApplySettings();
            RequestClose?.Invoke(true);
            return true;
        }

        public void CancelAndClose() => RequestClose?.Invoke(false);

        public void ResetAll()
        {
            if (MessageBox.Show(LanguageManager.T("Menu.ResetConfirm"), LanguageManager.T("Menu.Reset"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    Settings.GlobalBlockSave = true;
                    SettingsHelper.DeleteStoredSettings();
                    SystemRestart.Restart();
                }
                catch (Exception ex)
                {
                    Settings.GlobalBlockSave = false;
                    MessageBox.Show(ex.Message);
                }
            }
        }
    }

    public sealed class PageNavItem
    {
        public SettingsPageViewModel Page { get; }
        public string Title => Page.Title;
        public PageNavItem(SettingsPageViewModel page) { Page = page; }
        public override string ToString() => Title;
    }

    // ================================================================
    // MainPanelPageViewModel
    // ================================================================
    public sealed class MainPanelPageViewModel : SettingsPageViewModel
    {
        public override string Title => "рџ–ҐпёЏ " + LanguageManager.T("Menu.MainFormSettings");

        public string[] DoubleClickActions { get; } = {
            LanguageManager.T("Menu.ActionSwitchLayout"),
            LanguageManager.T("Menu.ActionTaskMgr"),
            LanguageManager.T("Menu.ActionSettings"),
            LanguageManager.T("Menu.ActionTrafficHistory"),
            LanguageManager.T("Menu.CleanMemory"),
            LanguageManager.T("Menu.OpenWeb")
        };

        public string[] Themes { get; } = ThemeManager.GetAvailableThemes().ToArray();
        public string[] WidthOptions { get; } = new[] { 180, 200, 220, 240, 260, 280, 300, 360, 420, 480, 540, 600, 660, 720, 780, 840, 900, 960, 1020, 1080, 1140, 1200 }.Select(w => w + " px").ToArray();
        public string[] OpacityOptions { get; } = new[] { 1.0, 0.95, 0.9, 0.85, 0.8, 0.75, 0.7, 0.6, 0.5, 0.4, 0.3 }.Select(o => Math.Round(o * 100) + "%").ToArray();
        public string[] ScaleOptions { get; } = new[] { 2.0, 1.75, 1.5, 1.25, 1.0, 0.9, 0.85, 0.8, 0.75, 0.7, 0.6, 0.5 }.Select(s => (s * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%").ToArray();

        public MainPanelPageViewModel(Settings draft, SettingsViewModel host) : base(draft, host) { }

        public bool HideMainForm { get => Draft.HideMainForm; set { Draft.HideMainForm = value; OnPropertyChanged(); Host?.CheckSafeVisibility(); Host?.RefreshPages(); } }
        public bool TopMost { get => Draft.TopMost; set { Draft.TopMost = value; OnPropertyChanged(); } }
        public bool ClampToScreen { get => Draft.ClampToScreen; set { Draft.ClampToScreen = value; OnPropertyChanged(); } }
        public bool AutoHide { get => Draft.AutoHide; set { Draft.AutoHide = value; OnPropertyChanged(); } }
        public bool ClickThrough { get => Draft.ClickThrough; set { Draft.ClickThrough = value; OnPropertyChanged(); } }

        public int DoubleClickActionIndex { get => Draft.MainFormDoubleClickAction; set { Draft.MainFormDoubleClickAction = value; OnPropertyChanged(); } }
        public string SelectedTheme { get => Draft.Skin; set { if (value != null) { Draft.Skin = value; OnPropertyChanged(); } } }
        public int DisplayModeIndex { get => Draft.HorizontalMode ? 1 : 0; set { Draft.HorizontalMode = value == 1; OnPropertyChanged(); } }
        public string SelectedWidth
        {
            get => Draft.PanelWidth + " px";
            set { if (value != null) { Draft.PanelWidth = MetricUtils.ParseInt(value); OnPropertyChanged(); } }
        }
        public string SelectedOpacity
        {
            get => Math.Round(Draft.Opacity * 100) + "%";
            set { if (value != null) { Draft.Opacity = MetricUtils.ParseDouble(value) / 100.0; OnPropertyChanged(); } }
        }
        public string SelectedScale
        {
            get => (Draft.UIScale * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
            set { if (value != null) { Draft.UIScale = MetricUtils.ParseDouble(value) / 100.0; OnPropertyChanged(); } }
        }

        public bool HorizontalFollowsTaskbar { get => Draft.HorizontalFollowsTaskbar; set { Draft.HorizontalFollowsTaskbar = value; OnPropertyChanged(); } }
        public bool HorizontalSingleLine { get => Draft.HorizontalSingleLine; set { Draft.HorizontalSingleLine = value; OnPropertyChanged(); } }
        public int HorizontalItemSpacing { get => Draft.HorizontalItemSpacing; set { Draft.HorizontalItemSpacing = value; OnPropertyChanged(); } }
        public int HorizontalInnerSpacing { get => Draft.HorizontalInnerSpacing; set { Draft.HorizontalInnerSpacing = value; OnPropertyChanged(); } }

        public bool WebServerEnabled { get => Draft.WebServerEnabled; set { Draft.WebServerEnabled = value; OnPropertyChanged(); } }
        public int WebServerPort { get => Draft.WebServerPort; set { Draft.WebServerPort = value; OnPropertyChanged(); } }
        public string WebServerPassword { get => Draft.WebServerPassword ?? ""; set { Draft.WebServerPassword = value ?? ""; OnPropertyChanged(); } }

        public RelayCommand OpenWebCommand => new(() => Host?.App?.OpenWeb());
        public RelayCommand FirewallHelpCommand => new(() =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("firewall.cpl") { UseShellExecute = true }); } catch { }
            MessageBox.Show(LanguageManager.T("Dialog.FirewallHelp"), LanguageManager.T("Menu.WebServer"), MessageBoxButton.OK, MessageBoxImage.Warning);
        });
    }

    // ================================================================
    // TaskbarPageViewModel
    // ================================================================
    public sealed class TaskbarPageViewModel : SettingsPageViewModel
    {
        private static readonly Lazy<string[]> AllFonts = new(() =>
        {
            try { return System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(n => n).ToArray(); }
            catch { return new[] { Settings.DEFAULT_TB_FONT }; }
        });

        public override string Title => "вћ– " + LanguageManager.T("Menu.TaskbarSettings");

        public string[] StyleOptions { get; } = { LanguageManager.T("Menu.TaskbarStyleBold"), LanguageManager.T("Menu.TaskbarStyleRegular") };
        public string[] DoubleClickActions { get; } = {
            LanguageManager.T("Menu.ActionToggleVisible"),
            LanguageManager.T("Menu.ActionTaskMgr"),
            LanguageManager.T("Menu.ActionSettings"),
            LanguageManager.T("Menu.ActionTrafficHistory"),
            LanguageManager.T("Menu.CleanMemory"),
            LanguageManager.T("Menu.OpenWeb")
        };
        public string[] AlignOptions { get; } = { LanguageManager.T("Menu.TaskbarAlignRight"), LanguageManager.T("Menu.TaskbarAlignLeft") };
        public string[] MonitorOptions { get; }
        public string[] FontOptions => AllFonts.Value;
        private readonly IReadOnlyList<MonitorInfoData> _monitors;

        public TaskbarPageViewModel(Settings draft, SettingsViewModel host) : base(draft, host)
        {
            _monitors = MonitorHelper.GetAllMonitors();
            var list = new List<string> { LanguageManager.T("Menu.Auto") };
            for (int i = 0; i < _monitors.Count; i++)
            {
                var s = _monitors[i];
                list.Add($"{i + 1}: {s.DeviceName.Replace(@"\\.\DISPLAY", "Display ")}{(s.IsPrimary ? " [Main]" : "")}");
            }
            MonitorOptions = list.ToArray();
        }

        public bool ShowTaskbar { get => Draft.ShowTaskbar; set { Draft.ShowTaskbar = value; OnPropertyChanged(); Host?.CheckSafeVisibility(); Host?.RefreshPages(); } }
        public int SelectedStyleIndex
        {
            get => (Draft.TaskbarPresetStyle == 0) ? 1 : 0;
            set { Draft.TaskbarPresetStyle = value == 0 ? 1 : 0; OnPropertyChanged(); }
        }
        public bool SingleLine { get => Draft.TaskbarSingleLine; set { Draft.TaskbarSingleLine = value; OnPropertyChanged(); } }
        public bool HoverShowAll { get => Draft.TaskbarHoverShowAll; set { Draft.TaskbarHoverShowAll = value; OnPropertyChanged(); } }
        public bool ClickThrough { get => Draft.TaskbarClickThrough; set { Draft.TaskbarClickThrough = value; OnPropertyChanged(); } }
        public int MonitorIndex
        {
            get
            {
                if (string.IsNullOrEmpty(Draft.TaskbarMonitorDevice)) return 0;
                for (int i = 0; i < _monitors.Count; i++)
                    if (_monitors[i].DeviceName == Draft.TaskbarMonitorDevice) return i + 1;
                return 0;
            }
            set
            {
                if (value <= 0 || value > _monitors.Count) Draft.TaskbarMonitorDevice = "";
                else Draft.TaskbarMonitorDevice = _monitors[value - 1].DeviceName;
                OnPropertyChanged();
            }
        }
        public int DoubleClickActionIndex { get => Draft.TaskbarDoubleClickAction; set { Draft.TaskbarDoubleClickAction = value; OnPropertyChanged(); } }
        public int AlignIndex { get => Draft.TaskbarAlignLeft ? 1 : 0; set { Draft.TaskbarAlignLeft = value == 1; OnPropertyChanged(); } }
        public int TaskbarManualOffset { get => Draft.TaskbarManualOffset; set { Draft.TaskbarManualOffset = value; OnPropertyChanged(); } }

        public bool CustomLayout
        {
            get => Draft.TaskbarCustomLayout;
            set
            {
                Draft.TaskbarCustomLayout = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPresetStyleEnabled));
                OnPropertyChanged(nameof(IsCustomLayoutEnabled));
            }
        }
        public bool IsPresetStyleEnabled => !Draft.TaskbarCustomLayout;
        public bool IsCustomLayoutEnabled => Draft.TaskbarCustomLayout;

        public string TaskbarFontFamily
        {
            get => string.IsNullOrEmpty(Draft.TaskbarFontFamily) ? Settings.DEFAULT_TB_FONT : Draft.TaskbarFontFamily;
            set { if (Draft.TaskbarCustomLayout && !string.IsNullOrEmpty(value)) { Draft.TaskbarFontFamily = value; OnPropertyChanged(); } }
        }
        public double TaskbarFontSize
        {
            get => Draft.TaskbarFontSize;
            set { if (Draft.TaskbarCustomLayout) { Draft.TaskbarFontSize = (float)value; OnPropertyChanged(); } }
        }
        public bool TaskbarFontBold
        {
            get => Draft.TaskbarFontBold;
            set { if (Draft.TaskbarCustomLayout) { Draft.TaskbarFontBold = value; OnPropertyChanged(); } }
        }
        public int TaskbarItemSpacing
        {
            get => Draft.TaskbarItemSpacing;
            set { if (Draft.TaskbarCustomLayout) { Draft.TaskbarItemSpacing = value; OnPropertyChanged(); } }
        }
        public int TaskbarInnerSpacing
        {
            get => Draft.TaskbarInnerSpacing;
            set { if (Draft.TaskbarCustomLayout) { Draft.TaskbarInnerSpacing = value; OnPropertyChanged(); } }
        }
        public int TaskbarVerticalPadding
        {
            get => Draft.TaskbarVerticalPadding;
            set { if (Draft.TaskbarCustomLayout) { Draft.TaskbarVerticalPadding = value; OnPropertyChanged(); } }
        }

        public bool CustomStyle
        {
            get => Draft.TaskbarCustomStyle;
            set { Draft.TaskbarCustomStyle = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsCustomStyleEnabled)); }
        }
        public bool IsCustomStyleEnabled => Draft.TaskbarCustomStyle;
        public string ColorBg { get => Draft.TaskbarColorBg ?? "#D2D2D2"; set { Draft.TaskbarColorBg = value ?? ""; OnPropertyChanged(); } }
        public string ColorLabel { get => Draft.TaskbarColorLabel ?? "#141414"; set { Draft.TaskbarColorLabel = value ?? ""; OnPropertyChanged(); } }
        public string ColorSafe { get => Draft.TaskbarColorSafe ?? "#008040"; set { Draft.TaskbarColorSafe = value ?? ""; OnPropertyChanged(); } }
        public string ColorWarn { get => Draft.TaskbarColorWarn ?? "#B57500"; set { Draft.TaskbarColorWarn = value ?? ""; OnPropertyChanged(); } }
        public string ColorCrit { get => Draft.TaskbarColorCrit ?? "#C03030"; set { Draft.TaskbarColorCrit = value ?? ""; OnPropertyChanged(); } }

        public RelayCommand PickColorCommand => new(() =>
        {
            string? hex = ScreenColorPickerWindow.PickColor();
            if (string.IsNullOrEmpty(hex)) return;
            if (MessageBox.Show(string.Format(LanguageManager.T("Menu.ScreenColorPickerTip"), hex), "LiteMonitor",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ColorBg = hex;
            }
        });
    }

    // ================================================================
    // ThresholdPageViewModel
    // ================================================================
    public sealed class ThresholdRowViewModel : ObservableObject
    {
        private readonly ValueRange _range;
        public string Title { get; }
        public string Unit { get; }

        public ThresholdRowViewModel(string title, string unit, ValueRange range)
        {
            Title = title;
            Unit = unit;
            _range = range;
        }

        public string WarnText
        {
            get => _range.Warn.ToString(CultureInfo.CurrentCulture);
            set
            {
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) ||
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    _range.Warn = v;
                }
                OnPropertyChanged();
            }
        }

        public string CritText
        {
            get => _range.Crit.ToString(CultureInfo.CurrentCulture);
            set
            {
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) ||
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    _range.Crit = v;
                }
                OnPropertyChanged();
            }
        }
    }

    public sealed class ThresholdPageViewModel : SettingsPageViewModel
    {
        public override string Title => "рџ”” " + LanguageManager.T("Menu.Thresholds");
        public bool AlertTempEnabled { get => Draft.AlertTempEnabled; set { Draft.AlertTempEnabled = value; OnPropertyChanged(); } }
        public int AlertThreshold { get => Draft.AlertTempThreshold; set { Draft.AlertTempThreshold = value; OnPropertyChanged(); } }

        public ThresholdRowViewModel[] HardwareRows { get; }
        public ThresholdRowViewModel[] NetworkRows { get; }
        public ThresholdRowViewModel[] DataRows { get; }

        public ThresholdPageViewModel(Settings draft, SettingsViewModel host) : base(draft, host)
        {
            var th = draft.Thresholds;
            HardwareRows = new[]
            {
                new ThresholdRowViewModel(LanguageManager.T("Menu.HardwareLoad"), "%", th.Load),
                new ThresholdRowViewModel(LanguageManager.T("Menu.HardwareTemp"), "В°C", th.Temp)
            };
            NetworkRows = new[]
            {
                new ThresholdRowViewModel(LanguageManager.T("Menu.DiskIOSpeed"), "MB/s", th.DiskIOMB),
                new ThresholdRowViewModel(LanguageManager.T("Menu.UploadSpeed"), "MB/s", th.NetUpMB),
                new ThresholdRowViewModel(LanguageManager.T("Menu.DownloadSpeed"), "MB/s", th.NetDownMB)
            };
            DataRows = new[]
            {
                new ThresholdRowViewModel(LanguageManager.T("Items.DATA.DayUp"), "MB", th.DataUpMB),
                new ThresholdRowViewModel(LanguageManager.T("Items.DATA.DayDown"), "MB", th.DataDownMB)
            };
        }
    }

    // ================================================================
    // SystemPageViewModel
    // ================================================================
    public sealed class SettingOption
    {
        public string Label { get; set; } = "";
        public string Value { get; set; } = "";
        public override string ToString() => Label;
    }

    public sealed class SystemPageViewModel : SettingsPageViewModel
    {
        private bool _loadedHardware;
        private bool _loadingHardware;

        public override string Title => "вљ™пёЏ " + LanguageManager.T("Menu.SystemHardwar");

        public string[] MemoryModeOptions { get; } = {
            LanguageManager.T("Menu.Percent"),
            LanguageManager.T("Menu.UsedSize"),
            LanguageManager.T("Menu.UsedOfMax"),
            LanguageManager.T("Menu.MaxSize")
        };

        public string[] RefreshOptions { get; private set; }
        public ObservableCollection<SettingOption> DiskOptions { get; } = new();
        public ObservableCollection<SettingOption> NetworkOptions { get; } = new();
        public ObservableCollection<SettingOption> GpuOptions { get; } = new();
        public ObservableCollection<SettingOption> MoboOptions { get; } = new();
        public ObservableCollection<SettingOption> FanCpuOptions { get; } = new();
        public ObservableCollection<SettingOption> FanPumpOptions { get; } = new();
        public ObservableCollection<SettingOption> FanCaseOptions { get; } = new();
        public string[] LanguageOptions { get; }

        public SystemPageViewModel(Settings draft, SettingsViewModel host) : base(draft, host)
        {
            var rates = new[] { 100, 200, 300, 500, 600, 700, 800, 1000, 1500, 2000, 3000 };
            var list = rates.Select(r => r + " ms").ToList();
            string current = draft.RefreshMs + " ms";
            if (!list.Contains(current)) list.Insert(0, current);
            RefreshOptions = list.ToArray();

            var langs = new List<string>();
            string langDir = Path.Combine(AppContext.BaseDirectory, "resources", "lang");
            if (Directory.Exists(langDir))
                langs.AddRange(Directory.EnumerateFiles(langDir, "*.json").Select(f => Path.GetFileNameWithoutExtension(f).ToUpperInvariant()).OrderBy(x => x));
            LanguageOptions = langs.ToArray();

            InitDefaultOptions();
        }

        private void InitDefaultOptions()
        {
            string auto = LanguageManager.T("Menu.Auto");
            foreach (var col in new[] { DiskOptions, NetworkOptions, GpuOptions, MoboOptions, FanCpuOptions, FanPumpOptions, FanCaseOptions })
            {
                col.Clear();
                col.Add(new SettingOption { Label = auto, Value = "" });
            }
        }

        public bool UseWinPerCounters { get => Draft.UseWinPerCounters; set { Draft.UseWinPerCounters = value; OnPropertyChanged(); } }
        public bool IgnoreSmbTraffic { get => Draft.IgnoreSmbTraffic; set { Draft.IgnoreSmbTraffic = value; OnPropertyChanged(); } }
        public int MemoryModeIndex { get => Draft.MemoryDisplayMode; set { Draft.MemoryDisplayMode = value; OnPropertyChanged(); } }
        public string SelectedRefresh
        {
            get => Draft.RefreshMs + " ms";
            set
            {
                if (value != null && MetricUtils.ParseInt(value) > 0)
                {
                    Draft.RefreshMs = MetricUtils.ParseInt(value);
                    OnPropertyChanged();
                }
            }
        }
        public bool ShowAllDevices { get => Draft.ShowAllDevices; set { Draft.ShowAllDevices = value; OnPropertyChanged(); } }

        public string DiskValue { get => Draft.PreferredDisk ?? ""; set { if (!_loadingHardware) { Draft.PreferredDisk = value ?? ""; OnPropertyChanged(); } } }
        public string NetworkValue { get => Draft.PreferredNetwork ?? ""; set { if (!_loadingHardware) { Draft.PreferredNetwork = value ?? ""; OnPropertyChanged(); } } }
        public string GpuValue { get => Draft.PreferredGpu ?? ""; set { if (!_loadingHardware) { Draft.PreferredGpu = value ?? ""; OnPropertyChanged(); } } }
        public string MoboValue { get => Draft.PreferredMoboTemp ?? ""; set { if (!_loadingHardware) { Draft.PreferredMoboTemp = value ?? ""; OnPropertyChanged(); } } }
        public string FanCpuValue { get => Draft.PreferredCpuFan ?? ""; set { if (!_loadingHardware) { Draft.PreferredCpuFan = value ?? ""; OnPropertyChanged(); } } }
        public string FanPumpValue { get => Draft.PreferredCpuPump ?? ""; set { if (!_loadingHardware) { Draft.PreferredCpuPump = value ?? ""; OnPropertyChanged(); } } }
        public string FanCaseValue { get => Draft.PreferredCaseFan ?? ""; set { if (!_loadingHardware) { Draft.PreferredCaseFan = value ?? ""; OnPropertyChanged(); } } }

        public string CpuPowerMax { get => Draft.RecordedMaxCpuPower.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxCpuPower = v; } OnPropertyChanged(); } }
        public string CpuClockMax { get => Draft.RecordedMaxCpuClock.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxCpuClock = v; } OnPropertyChanged(); } }
        public string GpuPowerMax { get => Draft.RecordedMaxGpuPower.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxGpuPower = v; } OnPropertyChanged(); } }
        public string GpuClockMax { get => Draft.RecordedMaxGpuClock.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxGpuClock = v; } OnPropertyChanged(); } }
        public string CpuFanMax { get => Draft.RecordedMaxCpuFan.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxCpuFan = v; } OnPropertyChanged(); } }
        public string CpuPumpMax { get => Draft.RecordedMaxCpuPump.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxCpuPump = v; } OnPropertyChanged(); } }
        public string GpuFanMax { get => Draft.RecordedMaxGpuFan.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxGpuFan = v; } OnPropertyChanged(); } }
        public string CaseFanMax { get => Draft.RecordedMaxChassisFan.ToString("0.##", CultureInfo.InvariantCulture); set { if (TryFloat(value, out float v)) { Draft.RecordedMaxChassisFan = v; } OnPropertyChanged(); } }

        public string SelectedLanguage
        {
            get
            {
                string lang = string.IsNullOrEmpty(Draft.Language) ? LanguageManager.CurrentLang : Draft.Language;
                return lang.ToUpperInvariant();
            }
            set
            {
                if (!string.IsNullOrEmpty(value)) { Draft.Language = value.ToLowerInvariant(); OnPropertyChanged(); }
            }
        }
        public bool AutoStart { get => Draft.AutoStart; set { Draft.AutoStart = value; OnPropertyChanged(); } }
        public bool HideTrayIcon
        {
            get => Draft.HideTrayIcon;
            set { Draft.HideTrayIcon = value; OnPropertyChanged(); Host?.CheckSafeVisibility(); Host?.RefreshPages(); }
        }

        private static bool TryFloat(string? text, out float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) return true;
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        public override void OnShow()
        {
            if (_loadedHardware) return;
            _loadedHardware = true;
            _ = LoadHardwareAsync();
        }

        private async Task LoadHardwareAsync()
        {
            try
            {
                var mon = HardwareMonitor.Instance;
                if (mon == null) return;
                var taskDisks = Task.Run(() => HardwareScanner.ListAllDisks(mon.ComputerInstance));
                var taskNets = Task.Run(() => HardwareScanner.ListAllNetworks(mon.ComputerInstance));
                var taskGpus = Task.Run(() => HardwareMonitor.ListAllGpuOptions());
                var taskFans = Task.Run(() => HardwareScanner.ListAllFans(mon.ComputerInstance, mon.SyncLock));
                var taskMobo = Task.Run(() => HardwareScanner.ListAllMoboTemps(mon.ComputerInstance, mon.SyncLock));
                await Task.WhenAll(taskDisks, taskNets, taskGpus, taskFans, taskMobo);

                void Populate()
                {
                    if (_loadingHardware) return;
                    _loadingHardware = true;
                    try
                    {
                        string auto = LanguageManager.T("Menu.Auto");
                        void Fill(ObservableCollection<SettingOption> target, List<string> data, string current, Action<string> set)
                        {
                            target.Clear();
                            target.Add(new SettingOption { Label = auto, Value = "" });
                            foreach (var d in data) target.Add(new SettingOption { Label = d, Value = d });
                            string selected = data.Contains(current) ? current : "";
                            set(selected);
                        }

                        Fill(DiskOptions, taskDisks.Result, Draft.PreferredDisk, v => Draft.PreferredDisk = v);
                        Fill(NetworkOptions, taskNets.Result, Draft.PreferredNetwork, v => Draft.PreferredNetwork = v);

                        GpuOptions.Clear();
                        GpuOptions.Add(new SettingOption { Label = auto, Value = "" });
                        foreach (var g in taskGpus.Result)
                            GpuOptions.Add(new SettingOption { Label = g.Label, Value = g.Value });
                        var gpuData = taskGpus.Result;
                        string currentGpu = Draft.PreferredGpu ?? "";
                        var byValue = gpuData.FirstOrDefault(x => string.Equals(x.Value, currentGpu, StringComparison.OrdinalIgnoreCase));
                        if (byValue != null) Draft.PreferredGpu = byValue.Value;
                        else
                        {
                            var byName = gpuData.Where(x => string.Equals(x.Name, currentGpu, StringComparison.OrdinalIgnoreCase)).ToList();
                            Draft.PreferredGpu = byName.Count == 1 ? byName[0].Value : "";
                        }

                        var fans = taskFans.Result;
                        Fill(MoboOptions, taskMobo.Result, Draft.PreferredMoboTemp, v => Draft.PreferredMoboTemp = v);
                        Fill(FanCpuOptions, fans, Draft.PreferredCpuFan, v => Draft.PreferredCpuFan = v);
                        Fill(FanPumpOptions, fans, Draft.PreferredCpuPump, v => Draft.PreferredCpuPump = v);
                        Fill(FanCaseOptions, fans, Draft.PreferredCaseFan, v => Draft.PreferredCaseFan = v);
                    }
                    finally
                    {
                        _loadingHardware = false;
                        RefreshAll();
                    }
                }

                var app = Application.Current;
                if (app != null && !app.Dispatcher.CheckAccess())
                    await app.Dispatcher.InvokeAsync(Populate);
                else
                    Populate();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Failed to load hardware options: " + ex.Message);
            }
        }
    }
}

