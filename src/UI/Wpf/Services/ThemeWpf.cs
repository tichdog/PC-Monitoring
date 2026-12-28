using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.ViewModels;
using MediaColor = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Brushes = System.Windows.Media.Brushes;
using FlowDirection = System.Windows.FlowDirection;

namespace PCMonitoring.src.UI.Wpf.Services
{
    public sealed class FontSpec
    {
        public string Family { get; init; } = "Microsoft YaHei UI";
        public double Size { get; init; } = 13.0;
        public bool Bold { get; init; } = false;
        public double LineHeight { get; init; } = 17.0;
    }

    /// <summary>
    /// Theme values scaled to WPF device-independent units for the current UIScale.
    /// DPI scaling itself is handled by WPF, so only the user scale is applied here.
    /// </summary>
    public sealed class PanelStyle
    {
        public Theme Theme { get; init; } = new();
        public double Scale { get; init; } = 1.0;

        public double Padding { get; init; }
        public double RowHeight { get; init; }
        public double CornerRadius { get; init; }
        public double GroupRadius { get; init; }
        public double GroupPadding { get; init; }
        public double GroupSpacing { get; init; }
        public double GroupBottom { get; init; }
        public double ItemGap { get; init; }
        public double GroupTitleOffset { get; init; }

        public FontSpec TitleFont { get; init; } = new();
        public FontSpec GroupFont { get; init; } = new();
        public FontSpec ItemFont { get; init; } = new();
        public FontSpec ValueFont { get; init; } = new();

        public MediaColor Background { get; init; }
        public MediaColor TextTitle { get; init; }
        public MediaColor TextGroup { get; init; }
        public MediaColor TextPrimary { get; init; }
        public MediaColor ValueSafe { get; init; }
        public MediaColor ValueWarn { get; init; }
        public MediaColor ValueCrit { get; init; }
        public MediaColor BarBackground { get; init; }
        public MediaColor BarLow { get; init; }
        public MediaColor BarMid { get; init; }
        public MediaColor BarHigh { get; init; }
        public MediaColor GroupBackground { get; init; }

        public MediaColor GetStateColor(int state, bool isValueText)
        {
            if (state == MetricUtils.STATE_CRIT) return isValueText ? ValueCrit : BarHigh;
            if (state == MetricUtils.STATE_WARN) return isValueText ? ValueWarn : BarMid;
            return isValueText ? ValueSafe : BarLow;
        }

        public PanelStyle WithScaledFonts(double factor)
        {
            if (factor <= 0.05) factor = 0.05;
            FontSpec ScaleFont(FontSpec f)
            {
                double size = Math.Max(4.0, f.Size * factor);
                return new FontSpec
                {
                    Family = f.Family,
                    Size = size,
                    Bold = f.Bold,
                    LineHeight = Math.Ceiling(size * 1.32)
                };
            }

            return new PanelStyle
            {
                Theme = Theme,
                Scale = Scale,
                Padding = Padding,
                RowHeight = RowHeight,
                CornerRadius = CornerRadius,
                GroupRadius = GroupRadius,
                GroupPadding = GroupPadding,
                GroupSpacing = GroupSpacing,
                GroupBottom = GroupBottom,
                ItemGap = ItemGap,
                GroupTitleOffset = GroupTitleOffset,
                TitleFont = ScaleFont(TitleFont),
                GroupFont = ScaleFont(GroupFont),
                ItemFont = ScaleFont(ItemFont),
                ValueFont = ScaleFont(ValueFont),
                Background = Background,
                TextTitle = TextTitle,
                TextGroup = TextGroup,
                TextPrimary = TextPrimary,
                ValueSafe = ValueSafe,
                ValueWarn = ValueWarn,
                ValueCrit = ValueCrit,
                BarBackground = BarBackground,
                BarLow = BarLow,
                BarMid = BarMid,
                BarHigh = BarHigh,
                GroupBackground = GroupBackground
            };
        }

        public PanelStyle WithTaskbarFont(FontSpec font)
        {
            return new PanelStyle
            {
                Theme = Theme,
                Scale = Scale,
                Padding = Padding,
                RowHeight = RowHeight,
                CornerRadius = CornerRadius,
                GroupRadius = GroupRadius,
                GroupPadding = GroupPadding,
                GroupSpacing = GroupSpacing,
                GroupBottom = GroupBottom,
                ItemGap = ItemGap,
                GroupTitleOffset = GroupTitleOffset,
                TitleFont = TitleFont,
                GroupFont = GroupFont,
                ItemFont = font,
                ValueFont = font,
                Background = Background,
                TextTitle = TextTitle,
                TextGroup = TextGroup,
                TextPrimary = TextPrimary,
                ValueSafe = ValueSafe,
                ValueWarn = ValueWarn,
                ValueCrit = ValueCrit,
                BarBackground = BarBackground,
                BarLow = BarLow,
                BarMid = BarMid,
                BarHigh = BarHigh,
                GroupBackground = GroupBackground
            };
        }

        public static PanelStyle FromTheme(Theme theme, double userScale)
        {
            if (userScale <= 0.05) userScale = 1.0;
            double s = userScale;
            var layout = theme.Layout;
            var font = theme.Font;
            var color = theme.Color;

            FontSpec MakeFont(string? family, double pt, bool bold)
            {
                double sizeDip = Math.Max(4.0, pt * 96.0 / 72.0 * s);
                string fam = string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family!;
                return new FontSpec
                {
                    Family = fam,
                    Size = sizeDip,
                    Bold = bold,
                    LineHeight = Math.Ceiling(sizeDip * 1.32)
                };
            }

            string valueFamily = string.IsNullOrWhiteSpace(font.ValueFamily) ? font.Family : font.ValueFamily;

            return new PanelStyle
            {
                Theme = theme,
                Scale = s,
                Padding = layout.Padding * s,
                RowHeight = layout.RowHeight * s,
                CornerRadius = layout.CornerRadius * s,
                GroupRadius = layout.GroupRadius * s,
                GroupPadding = layout.GroupPadding * s,
                GroupSpacing = layout.GroupSpacing * s,
                GroupBottom = layout.GroupBottom * s,
                ItemGap = layout.ItemGap * s,
                GroupTitleOffset = layout.GroupTitleOffset * s,
                TitleFont = MakeFont(font.Family, font.Title, font.Bold),
                GroupFont = MakeFont(font.Family, font.Group, font.Bold),
                ItemFont = MakeFont(font.Family, font.Item, font.Bold),
                ValueFont = MakeFont(valueFamily, font.Value, font.Bold),
                Background = ThemeWpf.FromHex(color.Background),
                TextTitle = ThemeWpf.FromHex(color.TextTitle),
                TextGroup = ThemeWpf.FromHex(color.TextGroup),
                TextPrimary = ThemeWpf.FromHex(color.TextPrimary),
                ValueSafe = ThemeWpf.FromHex(color.ValueSafe),
                ValueWarn = ThemeWpf.FromHex(color.ValueWarn),
                ValueCrit = ThemeWpf.FromHex(color.ValueCrit),
                BarBackground = ThemeWpf.FromHex(color.BarBackground),
                BarLow = ThemeWpf.FromHex(color.BarLow),
                BarMid = ThemeWpf.FromHex(color.BarMid),
                BarHigh = ThemeWpf.FromHex(color.BarHigh),
                GroupBackground = ThemeWpf.FromHex(color.GroupBackground)
            };
        }
    }

    public static class ThemeWpf
    {
        private static readonly Dictionary<MediaColor, SolidColorBrush> _brushCache = new();
        private static readonly Dictionary<(string, bool), Typeface> _typefaceCache = new();
        private static readonly object _lock = new();

        public static MediaColor FromHex(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Colors.Transparent;
            try
            {
                return ThemeManager.ParseColor(hex);
            }
            catch
            {
                return Colors.Transparent;
            }
        }

        public static SolidColorBrush GetBrush(MediaColor color)
        {
            lock (_lock)
            {
                if (_brushCache.TryGetValue(color, out var brush)) return brush;
                brush = new SolidColorBrush(color);
                brush.Freeze();
                _brushCache[color] = brush;
                return brush;
            }
        }

        public static SolidColorBrush GetBrush(string? hex) => GetBrush(FromHex(hex));

        public static Typeface GetTypeface(string family, bool bold)
        {
            var key = (family ?? "Segoe UI", bold);
            lock (_lock)
            {
                if (_typefaceCache.TryGetValue(key, out var tf)) return tf;
                var fallback = new FontFamily(family ?? "Segoe UI");
                tf = new Typeface(fallback, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                _typefaceCache[key] = tf;
                return tf;
            }
        }

        public static void ClearCache()
        {
            lock (_lock)
            {
                _brushCache.Clear();
                _typefaceCache.Clear();
            }
        }
    }

    public sealed class WpfTextMeasurer : ITextMeasurer
    {
        public double MeasureText(string? text, FontSpec font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                ThemeWpf.GetTypeface(font.Family, font.Bold),
                font.Size,
                Brushes.White,
                1.0);
            return ft.WidthIncludingTrailingWhitespace;
        }

        public double LineHeight(FontSpec font) => font.LineHeight;
    }
}
