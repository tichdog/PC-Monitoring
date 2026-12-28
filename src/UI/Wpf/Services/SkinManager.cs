using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using LiteMonitor.src.Core;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;

namespace LiteMonitor.src.UI.Wpf.Services
{
    public sealed class ResolvedSkin
    {
        public SkinConfig Config { get; init; } = new();

        public MediaColor WindowBackground { get; init; }
        public MediaColor SidebarBackground { get; init; }
        public MediaColor PanelBackground { get; init; }
        public MediaColor ElevatedBackground { get; init; }
        public MediaColor Border { get; init; }
        public MediaColor TextMain { get; init; }
        public MediaColor TextSub { get; init; }
        public MediaColor TextMuted { get; init; }
        public MediaColor Warning { get; init; }
        public MediaColor Danger { get; init; }
        public MediaColor Success { get; init; }
        public MediaColor InputBackground { get; init; }
        public MediaColor InputBorder { get; init; }
        public MediaColor Hover { get; init; }
        public MediaColor Selected { get; init; }
        public MediaColor Accent { get; init; }
        public MediaColor AccentSoft { get; init; }
        public MediaColor ChartUp { get; init; }
        public MediaColor ChartDown { get; init; }
        public MediaColor ChartGrid { get; init; }
        public MediaColor ChartAxis { get; init; }

        public FontFamily UiFont { get; init; } = new("Segoe UI");
        public FontFamily MonoFont { get; init; } = new("Consolas");

        public bool PreferDarkTitleBar { get; init; } = true;
        public bool Bevel { get; init; }
    }

    /// <summary>
    /// Resolves a theme's skin into live WPF resources and updates all dynamic
    /// shell brushes/shapes at runtime.
    /// </summary>
    public static class SkinManager
    {
        private static readonly SkinConfig Defaults = new();

        public static ResolvedSkin Current { get; private set; } = Build(new SkinConfig(), out _);

        public static event Action? SkinChanged;

        public static void Normalize(SkinConfig? cfg)
        {
            if (cfg == null) return;

            var def = new SkinConfig();
            foreach (var prop in typeof(SkinConfig).GetProperties())
            {
                if (prop.PropertyType != typeof(string) || !prop.CanRead || !prop.CanWrite) continue;
                var value = prop.GetValue(cfg) as string;
                if (string.IsNullOrWhiteSpace(value))
                    prop.SetValue(cfg, prop.GetValue(def));
            }

            cfg.Style = string.Equals(cfg.Style, "pixel", StringComparison.OrdinalIgnoreCase) ? "pixel" : "modern";
            cfg.WindowPattern = NormalizePattern(cfg.WindowPattern);
            cfg.PanelPattern = NormalizePattern(cfg.PanelPattern);
            cfg.SidebarPattern = NormalizePattern(cfg.SidebarPattern);

            cfg.PatternOpacity = Math.Clamp(cfg.PatternOpacity, 0.0, 1.5);
            cfg.PatternPixelSize = Math.Clamp(cfg.PatternPixelSize, 2, 16);
            cfg.CornerRadius = Math.Clamp(cfg.CornerRadius, 0, 32);
            cfg.CardCornerRadius = Math.Clamp(cfg.CardCornerRadius, 0, 32);
            cfg.SmallCornerRadius = Math.Clamp(cfg.SmallCornerRadius, 0, 24);
            cfg.BorderThickness = Math.Clamp(cfg.BorderThickness, 0, 6);
            cfg.ButtonBorderThickness = Math.Clamp(cfg.ButtonBorderThickness, 0, 6);
        }

        public static MediaBrush CreatePanelBackgroundBrush(MediaColor baseColor)
        {
            var cfg = Current.Config;
            return CreateSurfaceBrush(baseColor, cfg.WindowPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
        }

        public static void Apply(Theme? theme)
        {
            var cfg = theme?.Skin ?? new SkinConfig();
            Normalize(cfg);
            var resolved = Build(cfg, out var values);
            Current = resolved;

            var app = Application.Current;
            if (app != null)
            {
                foreach (var kv in values)
                    app.Resources[kv.Key] = kv.Value;

                try
                {
                    foreach (Window window in app.Windows)
                        WindowThemeHelper.Refresh(window);
                }
                catch { }
            }

            SkinChanged?.Invoke();
        }

        private static string NormalizePattern(string? pattern)
        {
            return (pattern ?? "").Trim().ToLowerInvariant() switch
            {
                "dirt" => "dirt",
                "stone" => "stone",
                "planks" => "planks",
                "grid" => "grid",
                _ => "none"
            };
        }

        private static ResolvedSkin Build(SkinConfig cfg, out Dictionary<string, object> values)
        {
            values = new Dictionary<string, object>(64);
            var def = Defaults;

            var windowBg = ParseColor(cfg.WindowBackground, def.WindowBackground);
            var sidebarBg = ParseColor(cfg.SidebarBackground, def.SidebarBackground);
            var panelBg = ParseColor(cfg.PanelBackground, def.PanelBackground);
            var elevatedBg = ParseColor(cfg.ElevatedBackground, def.ElevatedBackground);
            var groupHeaderBg = ParseColor(cfg.GroupHeaderBackground, def.GroupHeaderBackground);
            var border = ParseColor(cfg.Border, def.Border);
            var subtleBorder = ParseColor(cfg.SubtleBorder, def.SubtleBorder);
            var buttonBg = ParseColor(cfg.ButtonBackground, def.ButtonBackground);
            var buttonHover = ParseColor(cfg.ButtonHover, def.ButtonHover);
            var buttonPressed = ParseColor(cfg.ButtonPressed, def.ButtonPressed);
            var buttonBorder = ParseColor(cfg.ButtonBorder, def.ButtonBorder);
            var buttonBorderHover = ParseColor(cfg.ButtonBorderHover, def.ButtonBorderHover);
            var accent = ParseColor(cfg.Accent, def.Accent);
            var accentHover = ParseColor(cfg.AccentHover, def.AccentHover);
            var accentPressed = ParseColor(cfg.AccentPressed, def.AccentPressed);
            var accentSoft = ParseColor(cfg.AccentSoft, def.AccentSoft);
            var textMain = ParseColor(cfg.TextMain, def.TextMain);
            var textSub = ParseColor(cfg.TextSub, def.TextSub);
            var textMuted = ParseColor(cfg.TextMuted, def.TextMuted);
            var warning = ParseColor(cfg.Warning, def.Warning);
            var danger = ParseColor(cfg.Danger, def.Danger);
            var success = ParseColor(cfg.Success, def.Success);
            var inputBg = ParseColor(cfg.InputBackground, def.InputBackground);
            var inputBorder = ParseColor(cfg.InputBorder, def.InputBorder);
            var hover = ParseColor(cfg.Hover, def.Hover);
            var selected = ParseColor(cfg.Selected, def.Selected);
            var chartUp = ParseColor(cfg.ChartUp, def.ChartUp);
            var chartDown = ParseColor(cfg.ChartDown, def.ChartDown);
            var chartGrid = ParseColor(cfg.ChartGrid, def.ChartGrid);
            var chartAxis = ParseColor(cfg.ChartAxis, def.ChartAxis);
            var scrollThumb = ParseColor(cfg.ScrollThumb, def.ScrollThumb);

            var uiFont = MakeFontFamily(cfg.FontFamily, "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            var monoFont = MakeFontFamily(cfg.MonoFontFamily, "Cascadia Mono, Consolas, Microsoft YaHei UI");

            values["AppFontFamily"] = uiFont;
            values["MonoFontFamily"] = monoFont;

            var windowBrush = CreateSurfaceBrush(windowBg, cfg.WindowPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            var sidebarBrush = CreateSurfaceBrush(sidebarBg, cfg.SidebarPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            var panelBrush = CreateSurfaceBrush(panelBg, cfg.PanelPattern, cfg.PatternOpacity, cfg.PatternPixelSize);

            values["AppBackgroundBrush"] = windowBrush;
            values["SidebarBrush"] = sidebarBrush;
            values["CardBrush"] = panelBrush;
            values["CardElevatedBrush"] = Solid(elevatedBg);
            values["GroupHeaderBrush"] = Solid(groupHeaderBg);
            values["BorderBrushLight"] = Solid(border);
            values["BorderSubtleBrush"] = Solid(subtleBorder);

            values["PrimaryBrush"] = Solid(accent);
            values["PrimaryHoverBrush"] = Solid(accentHover);
            values["PrimaryPressedBrush"] = Solid(accentPressed);
            values["AccentSoftBrush"] = Solid(accentSoft);
            values["PrimaryForegroundBrush"] = Solid(Colors.White);

            values["TextMainBrush"] = Solid(textMain);
            values["TextSubBrush"] = Solid(textSub);
            values["TextMutedBrush"] = Solid(textMuted);
            values["TextWarnBrush"] = Solid(warning);
            values["WarningSoftBrush"] = Solid(Blend(windowBg, warning, 0.16));
            values["TextCritBrush"] = Solid(danger);
            values["TextSuccessBrush"] = Solid(success);

            values["InputBackgroundBrush"] = Solid(inputBg);
            values["InputBorderBrush"] = Solid(inputBorder);
            values["HoverBrush"] = Solid(hover);
            values["SelectedBrush"] = Solid(selected);

            values["ButtonBackgroundBrush"] = Solid(buttonBg);
            values["ButtonHoverBrush"] = Solid(buttonHover);
            values["ButtonPressedBrush"] = Solid(buttonPressed);
            values["ButtonBorderBrush"] = Solid(buttonBorder);
            values["ButtonBorderHoverBrush"] = Solid(buttonBorderHover);
            values["ScrollThumbBrush"] = Solid(scrollThumb);

            values["DarkBackgroundBrush"] = windowBrush;
            values["DarkPanelBrush"] = panelBrush;
            values["DarkBorderBrush"] = Solid(border);
            values["DarkTextBrush"] = Solid(textMain);
            values["DarkTextDimBrush"] = Solid(textSub);

            values["ChartUpBrush"] = Solid(chartUp);
            values["ChartDownBrush"] = Solid(chartDown);
            values["ChartGridBrush"] = Solid(chartGrid);
            values["ChartAxisBrush"] = Solid(chartAxis);

            // Shape tokens
            int cr = cfg.CornerRadius;
            int ccr = cfg.CardCornerRadius;
            int scr = cfg.SmallCornerRadius;
            values["SkinButtonCornerRadius"] = new CornerRadius(Math.Max(0, cr - 2));
            values["SkinCardCornerRadius"] = new CornerRadius(ccr);
            values["SkinCardTopCornerRadius"] = new CornerRadius(ccr, ccr, 0, 0);
            values["SkinInputCornerRadius"] = new CornerRadius(Math.Max(0, cr - 2));
            values["SkinListCornerRadius"] = new CornerRadius(Math.Max(0, cr - 3));
            values["SkinMenuCornerRadius"] = new CornerRadius(cr);
            values["SkinNavIndicatorCornerRadius"] = new CornerRadius(cr > 0 ? 1.5 : 0);
            values["SkinCheckCornerRadius"] = new CornerRadius(Math.Max(0, scr - 3));
            values["SkinToggleCornerRadius"] = new CornerRadius(scr > 0 ? scr + 3 : 0);
            values["SkinToggleKnobCornerRadius"] = new CornerRadius(scr);
            values["SkinScrollCornerRadius"] = new CornerRadius(cr > 0 ? 4 : 0);
            values["SkinPillCornerRadius"] = new CornerRadius(cr >= 4 ? cr / 2 : 0);
            values["SkinWindowCornerRadius"] = new CornerRadius(ccr > 0 ? ccr + 4 : 0);

            var borderThickness = new Thickness(Math.Clamp(cfg.BorderThickness, 0, 6));
            values["SkinBorderThickness"] = borderThickness;
            values["SkinCardBorderThickness"] = borderThickness;
            values["SkinInputBorderThickness"] = borderThickness;
            values["SkinListBorderThickness"] = borderThickness;
            values["SkinButtonBorderThickness"] = new Thickness(Math.Clamp(cfg.ButtonBorderThickness, 0, 6));

            // Bevel tokens (used by pixel/Minecraft-style skins)
            values["SkinBevelVisibility"] = cfg.Bevel ? Visibility.Visible : Visibility.Collapsed;
            values["SkinBevelLightThickness"] = new Thickness(2, 2, 0, 0);
            values["SkinBevelDarkThickness"] = new Thickness(0, 0, 2, 2);
            values["SkinBevelInset"] = new Thickness(Math.Max(2, cfg.ButtonBorderThickness));
            values["SkinBevelLightBrush"] = Solid(MediaColor.FromArgb(110, 255, 255, 255));
            values["SkinBevelDarkBrush"] = Solid(MediaColor.FromArgb(115, 0, 0, 0));

            double luminance = 0.2126 * windowBg.R / 255.0 + 0.7152 * windowBg.G / 255.0 + 0.0722 * windowBg.B / 255.0;

            return new ResolvedSkin
            {
                Config = cfg,
                WindowBackground = windowBg,
                SidebarBackground = sidebarBg,
                PanelBackground = panelBg,
                ElevatedBackground = elevatedBg,
                Border = border,
                TextMain = textMain,
                TextSub = textSub,
                TextMuted = textMuted,
                Warning = warning,
                Danger = danger,
                Success = success,
                InputBackground = inputBg,
                InputBorder = inputBorder,
                Hover = hover,
                Selected = selected,
                Accent = accent,
                AccentSoft = accentSoft,
                ChartUp = chartUp,
                ChartDown = chartDown,
                ChartGrid = chartGrid,
                ChartAxis = chartAxis,
                UiFont = uiFont,
                MonoFont = monoFont,
                PreferDarkTitleBar = luminance < 0.55,
                Bevel = cfg.Bevel
            };
        }

        private static MediaColor ParseColor(string? hex, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var c = ThemeManager.ParseColor(hex.Trim());
                if (c.A > 0) return c;
            }
            return ThemeManager.ParseColor(fallback);
        }

        private static FontFamily MakeFontFamily(string? value, string fallback)
        {
            try
            {
                var family = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
                return new FontFamily(family);
            }
            catch
            {
                return new FontFamily(fallback);
            }
        }

        private static SolidColorBrush Solid(MediaColor color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static MediaBrush CreateSurfaceBrush(MediaColor baseColor, string pattern, double opacity, int pixelSize)
        {
            if (string.Equals(pattern, "none", StringComparison.OrdinalIgnoreCase) || opacity <= 0.001)
                return Solid(baseColor);

            int px = Math.Clamp(pixelSize, 2, 16);
            const int cells = 16;
            int tile = cells * px;

            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Solid(baseColor), null, new RectangleGeometry(new Rect(0, 0, tile, tile))));

            var buckets = new Dictionary<MediaColor, GeometryGroup>();
            void AddPixel(int x, int y, double delta)
            {
                if (Math.Abs(delta) < 0.01) return;
                var color = Shade(baseColor, delta * opacity);
                if (!buckets.TryGetValue(color, out var geo))
                {
                    geo = new GeometryGroup();
                    buckets[color] = geo;
                }
                geo.Children.Add(new RectangleGeometry(new Rect(x * px, y * px, px, px)));
            }

            string pat = NormalizePattern(pattern);
            for (int y = 0; y < cells; y++)
            {
                for (int x = 0; x < cells; x++)
                {
                    switch (pat)
                    {
                        case "dirt":
                        {
                            int h = Math.Abs(Hash(x, y, 17)) & 7;
                            double delta = h switch
                            {
                                0 => 0.18,
                                1 => -0.16,
                                2 => 0.10,
                                3 => -0.22,
                                4 => 0.06,
                                5 => -0.09,
                                6 => 0.22,
                                _ => 0.0
                            };
                            AddPixel(x, y, delta);
                            break;
                        }
                        case "stone":
                        {
                            int h = Math.Abs(Hash(x / 2, y / 2, 31)) & 7;
                            double delta = h switch
                            {
                                0 => 0.11,
                                1 => -0.10,
                                2 => 0.06,
                                3 => -0.14,
                                4 => 0.04,
                                5 => -0.06,
                                6 => 0.08,
                                _ => 0.0
                            };
                            if ((Math.Abs(Hash(x, y, 7)) % 29) == 0) delta -= 0.12;
                            AddPixel(x, y, delta);
                            break;
                        }
                        case "planks":
                        {
                            if (y % 4 == 0)
                            {
                                AddPixel(x, y, -0.34);
                            }
                            else if (x == (((y / 4) & 1) == 0 ? 0 : 8))
                            {
                                AddPixel(x, y, -0.28);
                            }
                            else
                            {
                                int h = Math.Abs(Hash(y / 4, 0, 53)) & 3;
                                double delta = h == 0 ? 0.08 : h == 1 ? -0.06 : h == 2 ? 0.03 : -0.02;
                                if ((Math.Abs(Hash(x, y, 97)) % 13) == 0) delta += 0.07;
                                AddPixel(x, y, delta);
                            }
                            break;
                        }
                        case "grid":
                        {
                            if (x == 0 || y == 0) AddPixel(x, y, -0.24);
                            else if (x == 8 || y == 8) AddPixel(x, y, 0.09);
                            break;
                        }
                    }
                }
            }

            foreach (var kv in buckets)
                group.Children.Add(new GeometryDrawing(Solid(kv.Key), null, kv.Value));

            group.Freeze();
            var drawingBrush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, tile, tile),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, tile, tile),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill
            };
            drawingBrush.Freeze();
            return drawingBrush;
        }

        private static MediaColor Blend(MediaColor from, MediaColor to, double amount)
        {
            amount = Math.Clamp(amount, 0.0, 1.0);
            static byte Mix(byte a, byte b, double t) => (byte)Math.Clamp(a + (b - a) * t, 0, 255);
            return MediaColor.FromArgb(255, Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount));
        }

        private static MediaColor Shade(MediaColor color, double delta)
        {
            byte Channel(byte c)
            {
                if (delta >= 0)
                    return (byte)Math.Clamp(c + (255 - c) * delta, 0, 255);
                return (byte)Math.Clamp(c * (1.0 + delta), 0, 255);
            }

            return MediaColor.FromArgb(color.A, Channel(color.R), Channel(color.G), Channel(color.B));
        }

        private static int Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (int)(h ^ (h >> 16));
            }
        }
    }
}
