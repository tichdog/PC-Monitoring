using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.Core
{
    /// <summary>
    /// Persistent state of the user-configurable "My monitor" window.
    /// Stored inside settings.json; the layout itself can also be exported/imported as JSON.
    /// </summary>
    public sealed class CustomMonitorSettings
    {
        public bool Visible { get; set; } = false;
        public bool ShowHeader { get; set; } = true;
        public bool ShowWindowBackground { get; set; } = true;
        public AppPoint Position { get; set; } = new AppPoint(-1, -1);
        public string ScreenDevice { get; set; } = "";
        public CustomMonitorLayout? Layout { get; set; }
    }

    public static class CustomWidgetKinds
    {
        public const string Metric = "metric";
        public const string Clock = "clock";
        public const string Date = "date";
        public const string Label = "label";
    }

    public static class CustomWidgetStyles
    {
        public const string Tile = "tile";
        public const string Big = "big";
        public const string Compact = "compact";
        public const string Text = "text";
    }

    public sealed class CustomMonitorLayout
    {
        public int Version { get; set; } = CustomMonitorLayoutStore.CurrentVersion;
        public string Name { get; set; } = "";
        public double Width { get; set; } = CustomMonitorLayoutStore.DefaultWidth;
        public double Height { get; set; } = CustomMonitorLayoutStore.DefaultHeight;
        public double TitleFontSize { get; set; } = CustomMonitorLayoutStore.DefaultTitleFontSize;
        public double ValueFontSize { get; set; } = CustomMonitorLayoutStore.DefaultValueFontSize;
        public bool SnapToGrid { get; set; } = true;
        public int GridSize { get; set; } = 10;
        public List<CustomWidgetConfig> Widgets { get; set; } = new List<CustomWidgetConfig>();
    }

    public sealed class CustomWidgetConfig
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = CustomWidgetKinds.Metric;
        public string MetricKey { get; set; } = "";
        public string Title { get; set; } = "";
        public string Style { get; set; } = CustomWidgetStyles.Tile;
        public bool ShowTitle { get; set; } = true;
        public bool ShowBar { get; set; } = true;
        public bool ShowBorder { get; set; } = true;
        public bool ShowBackground { get; set; } = true;
        // Per-element font overrides; 0 means "use layout default for the current style".
        public double TitleFontSize { get; set; } = 0;
        public double ValueFontSize { get; set; } = 0;
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; } = 180;
        public double Height { get; set; } = 100;
    }

    /// <summary>
    /// Serialization, validation and default layout for the custom monitor canvas.
    /// </summary>
    public static class CustomMonitorLayoutStore
    {
        public const int CurrentVersion = 1;
        public const double DefaultWidth = 750;
        public const double DefaultHeight = 210;
        public const double MinCanvasWidth = 130;
        public const double MinCanvasHeight = 46;
        public const double MaxCanvasWidth = 2400;
        public const double MaxCanvasHeight = 1600;
        public const double DefaultWidgetWidth = 180;
        public const double DefaultWidgetHeight = 100;
        public const double MinGridSize = 4;
        public const double MaxGridSize = 50;
        public const double DefaultTitleFontSize = 12;
        public const double DefaultValueFontSize = 24;
        public const double MinFontSize = 8;
        public const double MaxFontSize = 72;

        public static readonly JsonSerializerOptions FileJsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static CustomMonitorLayout CreateDefaultLayout()
        {
            var layout = new CustomMonitorLayout
            {
                Version = CurrentVersion,
                Name = "",
                Width = DefaultWidth,
                Height = DefaultHeight,
                TitleFontSize = DefaultTitleFontSize,
                ValueFontSize = DefaultValueFontSize,
                SnapToGrid = true,
                GridSize = 10
            };

            string[] keys = { "CPU.Load", "CPU.Temp", "GPU.Load", "GPU.Temp", "MEM.Load", "GPU.VRAM", "NET.Down", "NET.Up" };
            double[] xs = { 0, 190, 380, 570 };
            double[] ys = { 0, 110 };
            for (int i = 0; i < keys.Length; i++)
            {
                layout.Widgets.Add(new CustomWidgetConfig
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Kind = CustomWidgetKinds.Metric,
                    MetricKey = keys[i],
                    Style = CustomWidgetStyles.Tile,
                    ShowTitle = true,
                    ShowBar = true,
                    X = xs[i % xs.Length],
                    Y = ys[i / xs.Length],
                    Width = 180,
                    Height = 100
                });
            }
            return layout;
        }

        public static CustomMonitorLayout Normalize(CustomMonitorLayout? layout)
        {
            var l = layout ?? CreateDefaultLayout();
            l.Name ??= "";
            l.Widgets ??= new List<CustomWidgetConfig>();
            if (l.Version <= 0) l.Version = CurrentVersion;

            double width = double.IsFinite(l.Width) && l.Width > 0 ? l.Width : DefaultWidth;
            double height = double.IsFinite(l.Height) && l.Height > 0 ? l.Height : DefaultHeight;
            l.Width = Math.Clamp(width, MinCanvasWidth, MaxCanvasWidth);
            l.Height = Math.Clamp(height, MinCanvasHeight, MaxCanvasHeight);

            if (l.GridSize <= 0) l.GridSize = 10;
            l.GridSize = (int)Math.Clamp(l.GridSize, MinGridSize, MaxGridSize);

            l.TitleFontSize = ClampFontSize(l.TitleFontSize, DefaultTitleFontSize);
            l.ValueFontSize = ClampFontSize(l.ValueFontSize, DefaultValueFontSize);

            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var clean = new List<CustomWidgetConfig>();
            foreach (var w in l.Widgets)
            {
                if (w == null) continue;

                w.Kind = NormalizeKind(w.Kind);
                w.MetricKey = (w.MetricKey ?? "").Trim();
                if (w.Kind == CustomWidgetKinds.Metric && w.MetricKey.Length == 0) continue;
                if (w.Kind != CustomWidgetKinds.Metric) w.MetricKey = "";

                w.Title ??= "";
                w.Style = NormalizeStyle(w.Style, w.Kind);
                w.TitleFontSize = NormalizeFontOverride(w.TitleFontSize);
                w.ValueFontSize = NormalizeFontOverride(w.ValueFontSize);

                if (string.IsNullOrWhiteSpace(w.Id) || usedIds.Contains(w.Id))
                    w.Id = Guid.NewGuid().ToString("N");
                usedIds.Add(w.Id);

                double minW = GetMinWidth(w.Kind);
                double minH = GetMinHeight(w.Kind);
                double ww = double.IsFinite(w.Width) && w.Width > 0 ? w.Width : DefaultWidgetWidth;
                double wh = double.IsFinite(w.Height) && w.Height > 0 ? w.Height : DefaultWidgetHeight;
                w.Width = Math.Clamp(ww, minW, l.Width);
                w.Height = Math.Clamp(wh, minH, l.Height);

                w.X = double.IsFinite(w.X) ? w.X : 0;
                w.Y = double.IsFinite(w.Y) ? w.Y : 0;
                w.X = Math.Clamp(w.X, 0, Math.Max(0, l.Width - w.Width));
                w.Y = Math.Clamp(w.Y, 0, Math.Max(0, l.Height - w.Height));

                clean.Add(w);
            }
            l.Widgets = clean;
            return l;
        }

        public static double GetMinWidth(string kind) => kind switch
        {
            CustomWidgetKinds.Label => 80,
            CustomWidgetKinds.Date => 140,
            _ => 110
        };

        public static double GetMinHeight(string kind) => kind == CustomWidgetKinds.Label ? 28 : 46;

        public static double ClampFontSize(double value, double fallback)
        {
            if (!double.IsFinite(value) || value <= 0) return fallback;
            return Math.Clamp(value, MinFontSize, MaxFontSize);
        }

        public static double NormalizeFontOverride(double value)
        {
            if (!double.IsFinite(value) || value <= 0) return 0;
            return Math.Clamp(value, MinFontSize, MaxFontSize);
        }

        public static string NormalizeKind(string? kind)
        {
            if (string.IsNullOrWhiteSpace(kind)) return CustomWidgetKinds.Metric;
            return kind!.Trim().ToLowerInvariant() switch
            {
                CustomWidgetKinds.Clock => CustomWidgetKinds.Clock,
                CustomWidgetKinds.Date => CustomWidgetKinds.Date,
                CustomWidgetKinds.Label => CustomWidgetKinds.Label,
                _ => CustomWidgetKinds.Metric
            };
        }

        public static string NormalizeStyle(string? style, string kind)
        {
            if (kind != CustomWidgetKinds.Metric) return CustomWidgetStyles.Tile;
            if (string.IsNullOrWhiteSpace(style)) return CustomWidgetStyles.Tile;
            return style!.Trim().ToLowerInvariant() switch
            {
                CustomWidgetStyles.Big => CustomWidgetStyles.Big,
                CustomWidgetStyles.Compact => CustomWidgetStyles.Compact,
                CustomWidgetStyles.Text => CustomWidgetStyles.Text,
                CustomWidgetStyles.Tile => CustomWidgetStyles.Tile,
                _ => CustomWidgetStyles.Tile
            };
        }

        public static string Serialize(CustomMonitorLayout layout)
        {
            return JsonSerializer.Serialize(Normalize(layout), FileJsonOptions);
        }

        public static CustomMonitorLayout Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Layout JSON is empty.");
            var layout = JsonSerializer.Deserialize<CustomMonitorLayout>(json, FileJsonOptions)
                         ?? throw new InvalidDataException("Layout JSON is invalid.");
            return Normalize(layout);
        }

        public static void SaveFile(string path, CustomMonitorLayout layout)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is empty.", nameof(path));
            string fullPath = Path.GetFullPath(path);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(fullPath, Serialize(layout), new UTF8Encoding(false));
        }

        public static CustomMonitorLayout LoadFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is empty.", nameof(path));
            if (!File.Exists(path)) throw new FileNotFoundException("Layout file not found.", path);
            return Deserialize(File.ReadAllText(path));
        }
    }

    /// <summary>
    /// Maps monitor items to palette categories and resolves their display names.
    /// </summary>
    public static class CustomMonitorCatalog
    {
        public const string CategoryPlugins = "PLUGINS";
        public const string CategoryElements = "ELEMENTS";

        public static readonly string[] CategoryOrder =
        {
            "CPU", "GPU", "HOST", "DISK", "NET", "DATA", "BAT", "DASH", CategoryPlugins
        };

        private static bool IsBuiltinSummaryKey(string key)
        {
            return key.Equals("DASH.HOST", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("DASH.Time", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("DASH.IP", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("DASH.Uptime", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetCategoryKey(MonitorItemConfig cfg)
        {
            if (cfg == null) return CategoryPlugins;
            string key = cfg.Key ?? "";
            if (key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
                return IsBuiltinSummaryKey(key) ? "DASH" : CategoryPlugins;
            string group = cfg.UIGroup;
            return string.IsNullOrWhiteSpace(group) ? CategoryPlugins : group;
        }

        public static string GetCategoryTitle(string categoryKey)
        {
            if (string.IsNullOrEmpty(categoryKey)) return "";
            if (categoryKey.Equals(CategoryPlugins, StringComparison.OrdinalIgnoreCase))
                return LanguageManager.T("CustomMonitor.CategoryPlugins");
            if (categoryKey.Equals(CategoryElements, StringComparison.OrdinalIgnoreCase))
                return LanguageManager.T("CustomMonitor.CategoryElements");
            string localized = LanguageManager.T(UIUtils.Intern("Groups." + categoryKey));
            if (string.IsNullOrWhiteSpace(localized) ||
                localized.Equals("Groups." + categoryKey, StringComparison.OrdinalIgnoreCase))
                return categoryKey;
            return localized;
        }

        public static string ResolveDisplayLabel(MonitorItemConfig item)
        {
            if (item == null) return "";
            string resolved = MetricLabelResolver.ResolveLabel(item);
            if (!string.IsNullOrEmpty(resolved)) return resolved;

            string def = LanguageManager.T(UIUtils.Intern("Items." + item.Key));
            if (!string.IsNullOrEmpty(def) &&
                !def.Equals(item.Key, StringComparison.OrdinalIgnoreCase) &&
                !def.StartsWith("Items.", StringComparison.OrdinalIgnoreCase))
                return def;

            if (!string.IsNullOrEmpty(item.DynamicLabel)) return item.DynamicLabel;
            return item.Key;
        }
    }
}
