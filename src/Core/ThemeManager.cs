using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LiteMonitor.src.Core
{
    /// <summary>











    /// </summary>
    public class LayoutConfig
    {
        public int Width { get; set; } = 240;
        public float LayoutScale { get; set; } = 1.0f;
        public int RowHeight { get; set; } = 40;
        public int Padding { get; set; } = 12;

        public int CornerRadius { get; set; } = 12;
        public int GroupRadius { get; set; } = 10;

        public int GroupPadding { get; set; } = 8;
        public int GroupSpacing { get; set; } = 30;
        public int GroupBottom { get; set; } = 0;

        public int ItemGap { get; set; } = 6;
        public int GroupTitleOffset { get; set; } = 6;



        public void Scale(float s)
        {
            if (s <= 0f || Math.Abs(s - 1f) < 0.01f)
                return;

            Width = (int)(Width * s);
            RowHeight = (int)(RowHeight * s);
            Padding = (int)(Padding * s);
            CornerRadius = (int)(CornerRadius * s);
            GroupRadius = (int)(GroupRadius * s);
            GroupPadding = (int)(GroupPadding * s);
            GroupSpacing = (int)(GroupSpacing * s);
            GroupBottom = (int)(GroupBottom * s);
            GroupTitleOffset = (int)(GroupTitleOffset * s);
            ItemGap = (int)(ItemGap * s);
        }


    }

    /// <summary>






    /// </summary>
    public class FontConfig
    {
        public string Family { get; set; } = "Microsoft YaHei UI";
        public string ValueFamily { get; set; } = "Consolas";

        public double Title { get; set; } = 11.5;
        public double Group { get; set; } = 10.5;
        public double Item { get; set; } = 10.0;
        public double Value { get; set; } = 10.5;

        public bool Bold { get; set; } = true;
        public int ItemSize { get; internal set; }
    }

    /// <summary>

    /// </summary>
    public class ThresholdSet
    {
        public double Warn { get; set; } = 70;
        public double Crit { get; set; } = 90;
    }

    /// <summary>

    /// </summary>
    public class ThresholdConfig
    {
        public ThresholdSet Load { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet Temp { get; set; } = new() { Warn = 50, Crit = 70 };
        public ThresholdSet Vram { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet Mem { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet NetKBps { get; set; } = new() { Warn = 2048 * 1024, Crit = 8192 * 1024 };
    }

    /// <summary>

    /// - Background / GroupBackground
    /// - TextTitle / TextGroup / TextPrimary
    /// - ValueSafe / ValueWarn / ValueCrit
    /// - BarBackground / BarLow / BarMid / BarHigh
    /// </summary>
    public class ColorConfig
    {
        public string Background { get; set; } = "#202225";

        public string TextTitle { get; set; } = "#FFFFFF";
        public string TextGroup { get; set; } = "#B0B0B0";
        public string TextPrimary { get; set; } = "#EAEAEA";

        public string ValueSafe { get; set; } = "#66FF99";
        public string ValueWarn { get; set; } = "#FFD666";
        public string ValueCrit { get; set; } = "#FF6666";

        public string BarBackground { get; set; } = "#1C1C1C";
        public string BarLow { get; set; } = "#00C853";
        public string BarMid { get; set; } = "#FFAB00";
        public string BarHigh { get; set; } = "#D50000";

        public string GroupBackground { get; set; } = "#2B2D31";
    }

    /// <summary>


    /// </summary>
    public class Theme
    {
        public string Name { get; set; } = "Default";
        public int Version { get; set; } = 3;

        public LayoutConfig Layout { get; set; } = new();
        public FontConfig Font { get; set; } = new();
        public ThresholdConfig Thresholds { get; set; } = new();
        public ColorConfig Color { get; set; } = new();


        [JsonIgnore] public Font FontTitle = SystemFonts.CaptionFont;
        [JsonIgnore] public Font FontGroup = SystemFonts.CaptionFont;
        [JsonIgnore] public Font FontItem = SystemFonts.CaptionFont;
        [JsonIgnore] public Font FontValue = SystemFonts.CaptionFont;
        [JsonIgnore] public Font FontTaskbar = SystemFonts.CaptionFont;



        /// <summary>

        /// </summary>
        public void BuildFonts()
        {
            try
            {
                var style = Font.Bold ? FontStyle.Bold : FontStyle.Regular;
                FontTitle = new Font(Font.Family, (float)Font.Title, style);
                FontGroup = new Font(Font.Family, (float)Font.Group, style);
                FontItem = new Font(Font.Family, (float)Font.Item, style);

                var valueFamily = string.IsNullOrWhiteSpace(Font.ValueFamily) ? Font.Family : Font.ValueFamily;
                FontValue = new Font(valueFamily, (float)Font.Value, style);
            }
            catch
            {
                FontTitle = FontGroup = FontItem = FontValue = SystemFonts.CaptionFont;
            }
        }
        public void Scale(float dpiScale, float userScale)
        {
            Layout.LayoutScale = dpiScale * userScale;
            Layout.Scale(Layout.LayoutScale);

            var style = Font.Bold ? FontStyle.Bold : FontStyle.Regular;
            var valueFamily = string.IsNullOrWhiteSpace(Font.ValueFamily) ? Font.Family : Font.ValueFamily;
            float f = userScale <= 0 ? 1.0f : userScale;


            DisposeFonts();


            FontTitle = new Font(Font.Family, (float)Font.Title * f, style);
            FontGroup = new Font(Font.Family, (float)Font.Group * f, style);
            FontItem = new Font(Font.Family, (float)Font.Item * f, style);
            FontValue = new Font(valueFamily, (float)Font.Value * f, style);
        }
        public void DisposeFonts()
        {

            if (FontTitle != null && !FontTitle.IsSystemFont) FontTitle.Dispose();
            if (FontGroup != null && !FontGroup.IsSystemFont) FontGroup.Dispose();
            if (FontItem != null && !FontItem.IsSystemFont) FontItem.Dispose();
            if (FontValue != null && !FontValue.IsSystemFont) FontValue.Dispose();
        }

    }


    /// <summary>


    /// </summary>
    public static class ThemeManager
    {
        public static Theme Current { get; private set; } = new Theme();



        private static readonly Dictionary<string, Color> _colorCache = new(32);
        private static readonly object _lock = new object();

        public static string ThemeDir
        {
            get
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "resources/themes");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        /// <summary>

        /// </summary>
        public static IEnumerable<string> GetAvailableThemes()
        {
            try
            {
                return Directory.EnumerateFiles(ThemeDir, "*.json")
                                .Select(Path.GetFileNameWithoutExtension)
                                .OrderBy(n => n)
                                .ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>

        /// </summary>
        public static Theme Load(string name)
        {
            try
            {
                var path = Path.Combine(ThemeDir, $"{name}.json");
                if (!File.Exists(path))
                    throw new FileNotFoundException("Theme json not found", path);

                var json = File.ReadAllText(path);
                var theme = JsonSerializer.Deserialize<Theme>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    IgnoreReadOnlyProperties = true,
                    AllowTrailingCommas = true
                });

                if (theme == null)
                    throw new Exception("Theme parse failed.");

                if (theme.Font != null)
                {
                    theme.Font.Family = UIUtils.Intern(theme.Font.Family);
                    if (!string.IsNullOrEmpty(theme.Font.ValueFamily))
                    {
                        theme.Font.ValueFamily = UIUtils.Intern(theme.Font.ValueFamily);
                    }
                }

                theme.BuildFonts();

                Current = theme;
                Console.WriteLine($"[ThemeManager] Loaded theme: {theme.Name} (v{theme.Version})");

                return theme;
            }
            catch (Exception ex)
            {

                Console.WriteLine($"[ThemeManager] Load error: {ex.Message}");
                var fallback = new Theme();
                fallback.BuildFonts();
                Current = fallback;
                return fallback;
            }
        }




        public static Color ParseColor(string colorStr)
        {
            if (string.IsNullOrWhiteSpace(colorStr))
                return Color.Transparent;


            string key = UIUtils.Intern(colorStr);

            lock (_lock)
            {
                if (_colorCache.TryGetValue(key, out var cached))
                    return cached;
            }

            Color color;
            if (colorStr.StartsWith('#'))
            {
                ReadOnlySpan<char> hex = colorStr.AsSpan(1);
                try {
                    if (hex.Length == 6)
                    {
                        int r = Convert.ToInt32(hex.Slice(0, 2).ToString(), 16);
                        int g = Convert.ToInt32(hex.Slice(2, 2).ToString(), 16);
                        int b = Convert.ToInt32(hex.Slice(4, 2).ToString(), 16);
                        color = Color.FromArgb(r, g, b);
                    }
                    else if (hex.Length == 8)
                    {
                        int a = Convert.ToInt32(hex.Slice(0, 2).ToString(), 16);
                        int r = Convert.ToInt32(hex.Slice(2, 2).ToString(), 16);
                        int g = Convert.ToInt32(hex.Slice(4, 2).ToString(), 16);
                        int b = Convert.ToInt32(hex.Slice(6, 2).ToString(), 16);
                        color = Color.FromArgb(a, r, g, b);
                    }
                    else
                    {
                        color = Color.Transparent;
                    }
                } catch { color = Color.Transparent; }
            }
            else
            {
                color = Color.FromName(colorStr);
            }


            lock (_lock)
            {
                _colorCache[key] = color;
            }
            return color;
        }

        public static void ClearCaches()
        {
            lock (_lock)
            {
                _colorCache.Clear();

            }

            UIUtils.ClearBrushCache();
        }
    }
}