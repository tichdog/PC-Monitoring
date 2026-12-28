using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace LiteMonitor.src.Core
{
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

    public class ThresholdSet
    {
        public double Warn { get; set; } = 70;
        public double Crit { get; set; } = 90;
    }

    public class ThresholdConfig
    {
        public ThresholdSet Load { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet Temp { get; set; } = new() { Warn = 50, Crit = 70 };
        public ThresholdSet Vram { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet Mem { get; set; } = new() { Warn = 65, Crit = 85 };
        public ThresholdSet NetKBps { get; set; } = new() { Warn = 2048 * 1024, Crit = 8192 * 1024 };
    }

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

    public class Theme
    {
        public string Name { get; set; } = "Default";
        public int Version { get; set; } = 3;

        public LayoutConfig Layout { get; set; } = new();
        public FontConfig Font { get; set; } = new();
        public ThresholdConfig Thresholds { get; set; } = new();
        public ColorConfig Color { get; set; } = new();
    }

    public static class ThemeManager
    {
        public static Theme Current { get; private set; } = new Theme();

        private static readonly Dictionary<string, MediaColor> _colorCache = new(32);
        private static readonly object _lock = new();

        public static string ThemeDir
        {
            get
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "resources/themes");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static IEnumerable<string> GetAvailableThemes()
        {
            try
            {
                return Directory.EnumerateFiles(ThemeDir, "*.json")
                                .Select(Path.GetFileNameWithoutExtension)
                                .OrderBy(n => n)
                                .ToArray()!;
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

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
                theme.Layout ??= new LayoutConfig();
                theme.Font ??= new FontConfig();
                theme.Color ??= new ColorConfig();
                theme.Thresholds ??= new ThresholdConfig();

                Current = theme;
                return theme;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ThemeManager] Load error: {ex.Message}");
                var fallback = new Theme();
                Current = fallback;
                return fallback;
            }
        }

        private static bool TryParseHex(string hexStr, out MediaColor color)
        {
            color = Colors.Transparent;
            hexStr = hexStr.Trim();
            if (!hexStr.StartsWith('#')) return false;
            ReadOnlySpan<char> hex = hexStr.AsSpan(1);
            try
            {
                if (hex.Length == 6)
                {
                    byte r = byte.Parse(hex.Slice(0, 2), System.Globalization.NumberStyles.HexNumber);
                    byte g = byte.Parse(hex.Slice(2, 2), System.Globalization.NumberStyles.HexNumber);
                    byte b = byte.Parse(hex.Slice(4, 2), System.Globalization.NumberStyles.HexNumber);
                    color = MediaColor.FromRgb(r, g, b);
                    return true;
                }
                if (hex.Length == 8)
                {
                    byte a = byte.Parse(hex.Slice(0, 2), System.Globalization.NumberStyles.HexNumber);
                    byte r = byte.Parse(hex.Slice(2, 2), System.Globalization.NumberStyles.HexNumber);
                    byte g = byte.Parse(hex.Slice(4, 2), System.Globalization.NumberStyles.HexNumber);
                    byte b = byte.Parse(hex.Slice(6, 2), System.Globalization.NumberStyles.HexNumber);
                    color = MediaColor.FromArgb(a, r, g, b);
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static MediaColor ParseColor(string colorStr)
        {
            if (string.IsNullOrWhiteSpace(colorStr))
                return Colors.Transparent;

            string key = UIUtils.Intern(colorStr);
            lock (_lock)
            {
                if (_colorCache.TryGetValue(key, out var cached))
                    return cached;
            }

            MediaColor color;
            if (!TryParseHex(colorStr, out color))
            {
                try
                {
                    if (ColorConverter.ConvertFromString(colorStr) is MediaColor parsed)
                        color = parsed;
                    else
                        color = Colors.Transparent;
                }
                catch
                {
                    color = Colors.Transparent;
                }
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
            UIUtils.ClearStringPool();
        }
    }
}
