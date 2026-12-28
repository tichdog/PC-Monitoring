using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using PCMonitoring.src.Core;
using PCMonitoring.src.Plugins;
namespace PCMonitoring
{
    public struct AppPoint
    {
        public int X { get; set; }
        public int Y { get; set; }

        public AppPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    public class Settings
    {

        public string Skin { get; set; } = "DarkFlat_Classic";
        public bool TopMost { get; set; } = true;
        public bool AutoStart { get; set; } = false;
        public int RefreshMs { get; set; } = 1000;
        public double AnimationSpeed { get; set; } = 0.35;
        public AppPoint Position { get; set; } = new AppPoint(-1, -1);


        public bool HorizontalMode { get; set; } = false;
        public double Opacity { get; set; } = 0.85;
        public string Language { get; set; } = "";
        public bool ClickThrough { get; set; } = false;
        public bool AutoHide { get; set; } = true;
        public bool ClampToScreen { get; set; } = true;
        public int PanelWidth { get; set; } = 240;
        public int HorizontalWidth { get; set; } = 0;
        // Optional manual window heights (0 = auto).  Kept optional for backward-compatible settings.json.
        public int PanelHeight { get; set; } = 0;
        public int HorizontalHeight { get; set; } = 0;
        public double UIScale { get; set; } = 1.0;


        public string PreferredNetwork { get; set; } = "";
        public string LastAutoNetwork { get; set; } = "";
        public string PreferredDisk { get; set; } = "";
        public string LastAutoDisk { get; set; } = "";
        public string PreferredGpu { get; set; } = "";


        public string PreferredCpuFan { get; set; } = "";
        public string PreferredCpuPump { get; set; } = "";
        public string PreferredCaseFan { get; set; } = "";
        public string PreferredMoboTemp { get; set; } = "";


        public string ScreenDevice { get; set; } = "";


        public bool ShowTaskbar { get; set; } = true;

        public bool HorizontalFollowsTaskbar { get; set; } = false;
        public bool HideMainForm { get; set; } = false;
        public bool HideTrayIcon { get; set; } = false;
        public bool TaskbarAlignLeft { get; set; } = true;



        public int TaskbarPresetStyle { get; set; } = -1;



        public bool TaskbarCustomLayout { get; set; } = false;

        public string TaskbarFontFamily { get; set; } = DEFAULT_TB_FONT;
        public float TaskbarFontSize { get; set; } = DEFAULT_TB_SIZE_BOLD;
        public bool TaskbarFontBold { get; set; } = true;


        public int TaskbarItemSpacing { get; set; } = DEFAULT_TB_GAP;
        public int TaskbarInnerSpacing { get; set; } = DEFAULT_TB_INNER_BOLD;
        public int TaskbarVerticalPadding { get; set; } = DEFAULT_TB_VOFF;


        public int HorizontalItemSpacing { get; set; } = 12;
        public int HorizontalInnerSpacing { get; set; } = 8;
        public bool HorizontalSingleLine { get; set; } = false;


        public const string DEFAULT_TB_FONT = "Microsoft YaHei UI";
        public const float DEFAULT_TB_SIZE_BOLD = 10f;
        public const float DEFAULT_TB_SIZE_REGULAR = 9f;
        public const int DEFAULT_TB_GAP = 6;
        public const int DEFAULT_TB_INNER_BOLD = 8;
        public const int DEFAULT_TB_INNER_REGULAR = 6;
        public const int DEFAULT_TB_VOFF = 2;



        public string TaskbarMonitorDevice { get; set; } = "";


        public bool TaskbarClickThrough { get; set; } = false;
        public bool TaskbarSingleLine { get; set; } = false;
        public bool TaskbarHoverShowAll { get; set; } = true;
        public int TaskbarManualOffset { get; set; } = 0;


        public bool TaskbarCustomStyle { get; set; } = false;
        public string TaskbarColorLabel { get; set; } = "#141414";
        public string TaskbarColorSafe { get; set; } = "#008040";
        public string TaskbarColorWarn { get; set; } = "#B57500";
        public string TaskbarColorCrit { get; set; } = "#C03030";
        public string TaskbarColorBg { get; set; } = "#D2D2D2";


        public int MainFormDoubleClickAction { get; set; } = 0;
        public int TaskbarDoubleClickAction { get; set; } = 0;

        public bool ShowMainTitle { get; set; } = true;
        public List<string> HiddenGroupTitles { get; set; } = new List<string>();


        public const int MemoryModePercent = 0;
        public const int MemoryModeUsed = 1;
        public const int MemoryModeUsedOfMax = 2;
        public const int MemoryModeMax = 3;

        // Resolved while metrics are built; keeps VRAM total per generated GPU item key.
        public static readonly ConcurrentDictionary<string, float> DetectedGpuVramTotalsByKey =
            new ConcurrentDictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public int MemoryDisplayMode { get; set; } = 1;
        public bool ShowAllDevices { get; set; } = false;


        [JsonIgnore] public static float DetectedRamTotalGB { get; set; } = 0;
        [JsonIgnore] public static float DetectedGpuVramTotalGB { get; set; } = 0;


        public bool UseWinPerCounters { get; set; } = true;


        public bool IgnoreSmbTraffic { get; set; } = true;


        public float RecordedMaxCpuPower { get; set; } = 65.0f;
        public float RecordedMaxCpuClock { get; set; } = 4200.0f;
        public float RecordedMaxGpuPower { get; set; } = 100.0f;
        public float RecordedMaxGpuClock { get; set; } = 1800.0f;


        public float RecordedMaxFps { get; set; } = 144.0f;


        public float RecordedMaxCpuFan { get; set; } = 4000;
        public float RecordedMaxCpuPump { get; set; } = 5000;
        public float RecordedMaxGpuFan { get; set; } = 3500;
        public float RecordedMaxChassisFan { get; set; } = 3000;

        public bool MaxLimitTipShown { get; set; } = false;

        public bool AlertTempEnabled { get; set; } = true;
        public int AlertTempThreshold { get; set; } = 80;

        public bool WebServerEnabled { get; set; } = false;
        public int WebServerPort { get; set; } = 5000;
        public string WebServerPassword { get; set; } = "";

        public ThresholdsSet Thresholds { get; set; } = new ThresholdsSet();

        [JsonIgnore] public DateTime LastAlertTime { get; set; } = DateTime.MinValue;
        [JsonIgnore] public long SessionUploadBytes { get; set; } = 0;
        [JsonIgnore] public long SessionDownloadBytes { get; set; } = 0;
        [JsonIgnore] public DateTime LastAutoSaveTime { get; set; } = DateTime.MinValue;

        public Dictionary<string, string> GroupAliases { get; set; } = new Dictionary<string, string>();
        public List<MonitorItemConfig> MonitorItems { get; set; } = new List<MonitorItemConfig>();
        public List<PluginInstanceConfig> PluginInstances { get; set; } = new List<PluginInstanceConfig>();

        // User-configurable "My monitor": layout and window placement.
        public CustomMonitorSettings CustomMonitor { get; set; } = new CustomMonitorSettings();


        public struct TBStyle {
            public string Font; public float Size; public bool Bold;
            public int Gap; public int Inner; public int VOff;
        }


        [JsonIgnore]
        public static bool GlobalBlockSave
        {
            get => SettingsHelper.GlobalBlockSave;
            set => SettingsHelper.GlobalBlockSave = value;
        }


        private static Settings _instance = null!;


        public static Settings Load(bool forceReload = false)
        {

            if (_instance != null && !forceReload) return _instance;


            _instance = SettingsHelper.Load(forceReload);


            if (_instance.WebServerPassword == null)
            {
                _instance.WebServerPassword = "";
            }

            return _instance;
        }

        // Helper method to get taskbar style moved to SettingsHelper

        public Settings DeepClone()
        {
            var json = System.Text.Json.JsonSerializer.Serialize(this);
            return System.Text.Json.JsonSerializer.Deserialize<Settings>(json) ?? new Settings();
        }
    }

    public class MonitorItemConfig
    {

        private string _key = "";


        private static readonly ConcurrentDictionary<string, MonitorItemConfig> _protoCache = new ConcurrentDictionary<string, MonitorItemConfig>();

        // [Optimization] Cache keys to avoid string concatenation in hot paths
        [JsonIgnore] public string CachedPropLabelKey { get; private set; } = "";
        [JsonIgnore] public string CachedPropShortLabelKey { get; private set; } = "";
        [JsonIgnore] public string CachedUIGroup { get; private set; } = "";
        [JsonIgnore] public string CachedItemsKey { get; private set; } = ""; // Items.Key
        [JsonIgnore] public string CachedGroupsKey { get; private set; } = ""; // Groups.UIGroup
        [JsonIgnore] public string CachedDashColorKey { get; private set; } = "";
        [JsonIgnore] public string CachedDashUnitKey { get; private set; } = "";

        public string Key
        {
            get => _key;
            set
            {
                string k = UIUtils.Intern(value ?? "");
                if (_key == k) return;
                _key = k;


                if (_protoCache.TryGetValue(k, out var p))
                {
                    CachedPropLabelKey = p.CachedPropLabelKey;
                    CachedPropShortLabelKey = p.CachedPropShortLabelKey;
                    CachedItemsKey = p.CachedItemsKey;
                    CachedUIGroup = p.CachedUIGroup;
                    CachedGroupsKey = p.CachedGroupsKey;
                    CachedDashColorKey = p.CachedDashColorKey;
                    CachedDashUnitKey = p.CachedDashUnitKey;
                    return;
                }


                CachedPropLabelKey = UIUtils.Intern("PROP.Label." + _key);
                CachedPropShortLabelKey = UIUtils.Intern("PROP.ShortLabel." + _key);
                CachedItemsKey = UIUtils.Intern("Items." + _key);

                if (_key == "MEM.Load" || _key == "MOBO.Temp" || _key == "DISK.Temp" || _key == "CASE.Fan"|| _key == "FPS")
                    CachedUIGroup = "HOST";
                else if (_key.StartsWith("DASH."))
                {
                    CachedUIGroup = "DASH";
                    string sub = _key.Substring(5);
                    CachedDashColorKey = UIUtils.Intern(sub + ".Color");
                    CachedDashUnitKey = UIUtils.Intern(sub + ".Unit");
                }
                else
                    CachedUIGroup = UIUtils.Intern(_key.Split('.')[0]);

                CachedGroupsKey = UIUtils.Intern("Groups." + CachedUIGroup);


                _protoCache[k] = this;
            }
        }


        public string UserLabel { get; set; } = "";
        public string TaskbarLabel { get; set; } = "";


        [JsonIgnore]
        public string DynamicLabel { get; set; } = "";

        [JsonIgnore]
        public string DynamicTaskbarLabel { get; set; } = "";


        [JsonIgnore]
        public string DisplayLabel => !string.IsNullOrEmpty(UserLabel) ? UserLabel : DynamicLabel;

        [JsonIgnore]
        public string DisplayTaskbarLabel => !string.IsNullOrEmpty(TaskbarLabel) ? TaskbarLabel : DynamicTaskbarLabel;



        public string? UnitPanel { get; set; } = null;
        public string? UnitTaskbar { get; set; } = null;
        public bool VisibleInPanel { get; set; } = true;
        public bool VisibleInTaskbar { get; set; } = false;

        public int SortIndex { get; set; } = 0;

        public int TaskbarSortIndex { get; set; } = 0;





        [JsonIgnore]
        public string UIGroup
        {
            get
            {
                // [Optimization] Return cached value if available
                if (!string.IsNullOrEmpty(CachedUIGroup)) return CachedUIGroup;

                // Fallback for uninitialized state (should be rare)
                if (Key == "MEM.Load" ||
                    Key == "MOBO.Temp" ||
                    Key == "DISK.Temp" ||
                    Key == "CASE.Fan"||
                    Key == "FPS")
                {
                    return "HOST";
                }

                if (Key.StartsWith("DASH."))
                {
                    return "DASH";
                }

                return Key.Split('.')[0];
            }
        }
    }

    public class ThresholdsSet
    {
        public ValueRange Load { get; set; } = new ValueRange { Warn = 60, Crit = 85 };
        public ValueRange Temp { get; set; } = new ValueRange { Warn = 50, Crit = 70 };
        public ValueRange DiskIOMB { get; set; } = new ValueRange { Warn = 2, Crit = 8 };
        public ValueRange NetUpMB { get; set; } = new ValueRange { Warn = 1, Crit = 2 };
        public ValueRange NetDownMB { get; set; } = new ValueRange { Warn = 2, Crit = 8 };
        public ValueRange DataUpMB { get; set; } = new ValueRange { Warn = 512, Crit = 1024 };
        public ValueRange DataDownMB { get; set; } = new ValueRange { Warn = 2048, Crit = 5096 };
    }

    public class ValueRange
    {
        public double Warn { get; set; } = 0;
        public double Crit { get; set; } = 0;
    }

    public class PluginInstanceConfig
    {
        public string Id { get; set; } = "";
        public string TemplateId { get; set; } = "";
        public bool Enabled { get; set; } = false;
        public int CustomInterval { get; set; } = 0;


        public Dictionary<string, string> InputValues { get; set; } = new Dictionary<string, string>();



        public List<Dictionary<string, string>> Targets { get; set; } = new List<Dictionary<string, string>>();

        // [Optimization] Runtime key cache to avoid redundant string generation in PluginExecutor
        // Map: TargetIndex_OutputKey -> KeysBundle
        [JsonIgnore]
        public ConcurrentDictionary<string, PluginOutputKeys> KeyCache { get; } = new ConcurrentDictionary<string, PluginOutputKeys>();
    }
}
