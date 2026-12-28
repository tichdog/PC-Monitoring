using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;

namespace PCMonitoring.src.UI.Wpf.Services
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

        private static readonly Dictionary<(string Pattern, uint Color, int Opacity, int Pixel), MediaBrush> SurfaceCache = new();

        // 16x16 pixel-art block patterns inspired by classic voxel textures.
        private static readonly string[] DirtMap =
        {
            "3443322214433322",
            "4554433323444332",
            "4554332223443321",
            "34533211gg223321",
            "2344321222233212",
            "1234433gg2343221",
            "1223443222343322",
            "2112332123443223",
            "2112223212334323",
            "3212332122333224",
            "4321123321223344",
            "4432212332112234",
            "4433222233211233",
            "3432223233221233",
            "2332212123322122",
            "1222112233213221"
        };

        private static readonly string[] GrassMap =
        {
            "4454543445544434",
            "3554434454443344",
            "4544345543445443",
            "5443454444554334",
            "4345543344445444",
            "4454434554344345",
            "3444554345455444",
            "4543344544344354",
            "4344455443445443",
            "5443444345544344",
            "4455443444454453",
            "3344545453344554",
            "4544443345454434",
            "4453345543445445",
            "3444554434454344",
            "5443444345445543"
        };

        private static readonly string[] StoneMap =
        {
            "3333444333332223",
            "3334455433333222",
            "3333455433333332",
            "2233344433333443",
            "2223333334444554",
            "1222333334445553",
            "2222344333445553",
            "3333445443334443",
            "3334555544333333",
            "3334555444332222",
            "2234444443322221",
            "1223333333222221",
            "1222333333333322",
            "2223444333444433",
            "2334554334555543",
            "3334554334555543"
        };

        private static readonly string[] IronOreMap =
        {
            "3444333322444333",
            "3454333abb244433",
            "3443322abcb24443",
            "2223322abb244322",
            "3322333332222333",
            "4432223333444332",
            "4432234443445443",
            "3322345543445543",
            "2222345432233222",
            "233322332abb2221",
            "34443222abcb2222",
            "45543222abb32223",
            "4554333332222343",
            "3444332233344443",
            "2233322344433443",
            "1222222333322332"
        };

        private static readonly string[] PlanksMap =
        {
            "5444554455445544",
            "4554455444554454",
            "3443344334433443",
            "2222222222222222",
            "4555445445554454",
            "4555444455554454",
            "3344333433443333",
            "2222222222222222",
            "5444554455445544",
            "4554455444554454",
            "3443344334433343",
            "2222222222222222",
            "4554455445554444",
            "4555444455554445",
            "3344334333444333",
            "2222222222222222"
        };

        private static readonly string[] MagmaMap =
        {
            "0oo000pp00oo000p",
            "0o1000ppo0o1000p",
            "000011ooo000011o",
            "pp00000mm000000p",
            "pp11000mm11oo00p",
            "0oo00pp0mm1oo00o",
            "0o100pp00mm00000",
            "0000pp000mm11000",
            "00ppoo000000oo00",
            "0ppoo100000o100m",
            "0000001100pp00mm",
            "pp000o100pp000oo",
            "pp000o10000001pp",
            "oo0000mm1100pppp",
            "0o1100mmo100pp00",
            "0oo000oo0000pp00"
        };

        private static readonly string[] SandstoneMap =
        {
            "4443455443445544",
            "3444455443445543",
            "3334444333444433",
            "3333444333444333",
            "4444554444455544",
            "5554565455555554",
            "3444554444444554",
            "3344444333334443",
            "3334454333344443",
            "4444555444455554",
            "5554565555555555",
            "4444454444444444",
            "3334444333344443",
            "3334443333334443",
            "4444554444455544",
            "4444554444445544"
        };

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
            cfg.CardHeaderPattern = NormalizePattern(cfg.CardHeaderPattern);
            cfg.ElevatedPattern = NormalizePattern(cfg.ElevatedPattern);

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

        public static MediaBrush GetSurfaceBrush(string pattern, MediaColor color, double opacity, int pixelSize)
        {
            pattern = NormalizePattern(pattern);
            int op = (int)Math.Round(Math.Clamp(opacity, 0.0, 1.5) * 100);
            uint packed = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
            var key = (pattern, packed, op, pixelSize);
            lock (SurfaceCache)
            {
                if (SurfaceCache.TryGetValue(key, out var cached)) return cached;
            }
            var brush = CreateSurfaceBrush(color, pattern, opacity, pixelSize);
            lock (SurfaceCache)
            {
                SurfaceCache[key] = brush;
            }
            return brush;
        }

        public static void Apply(Theme? theme)
        {
            var cfg = theme?.Skin ?? new SkinConfig();
            Normalize(cfg);
            var resolved = Build(cfg, out var values);
            Current = resolved;
            lock (SurfaceCache) SurfaceCache.Clear();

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
                "grass" => "grass",
                "sandstone" => "sandstone",
                "magma" => "magma",
                "iron_ore" => "iron_ore",
                _ => "none"
            };
        }

        private static ResolvedSkin Build(SkinConfig cfg, out Dictionary<string, object> values)
        {
            values = new Dictionary<string, object>(80);
            var def = Defaults;

            var windowBg = ParseColor(cfg.WindowBackground, def.WindowBackground);
            var sidebarBg = ParseColor(cfg.SidebarBackground, def.SidebarBackground);
            var panelBg = ParseColor(cfg.PanelBackground, def.PanelBackground);
            var elevatedBg = ParseColor(cfg.ElevatedBackground, def.ElevatedBackground);
            var groupHeaderBg = ParseColor(cfg.GroupHeaderBackground, def.GroupHeaderBackground);
            var cardHeaderBg = ParseColor(cfg.CardHeaderBackground, def.CardHeaderBackground);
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
            var cardHeaderText = ParseColor(cfg.CardHeaderText, def.CardHeaderText);

            var uiFont = MakeFontFamily(cfg.FontFamily, "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            var monoFont = MakeFontFamily(cfg.MonoFontFamily, "Cascadia Mono, Consolas, Microsoft YaHei UI");

            values["AppFontFamily"] = uiFont;
            values["MonoFontFamily"] = monoFont;

            var windowBrush = CreateSurfaceBrush(windowBg, cfg.WindowPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            var sidebarBrush = CreateSurfaceBrush(sidebarBg, cfg.SidebarPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            var panelBrush = CreateSurfaceBrush(panelBg, cfg.PanelPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            var elevatedBrush = CreateSurfaceBrush(elevatedBg, cfg.ElevatedPattern, cfg.PatternOpacity, cfg.PatternPixelSize);

            values["AppBackgroundBrush"] = windowBrush;
            values["SidebarBrush"] = sidebarBrush;
            values["CardBrush"] = panelBrush;
            values["CardElevatedBrush"] = elevatedBrush;
            values["MenuBackgroundBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(Blend(elevatedBg, inputBg, 0.55), "stone", 0.22, cfg.PatternPixelSize)
                : Solid(elevatedBg);
            values["GroupHeaderBrush"] = CreateSurfaceBrush(groupHeaderBg, cfg.PanelPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            values["BorderBrushLight"] = Solid(border);
            values["BorderSubtleBrush"] = Solid(subtleBorder);

            if (cardHeaderBg.A == 0)
                values["CardHeaderBrush"] = Solid(Colors.Transparent);
            else
                values["CardHeaderBrush"] = CreateSurfaceBrush(cardHeaderBg, cfg.CardHeaderPattern, cfg.PatternOpacity, cfg.PatternPixelSize);
            values["CardHeaderTextBrush"] = Solid(cardHeaderText);

            values["PrimaryBrush"] = Solid(accent);
            values["PrimaryHoverBrush"] = Solid(accentHover);
            values["PrimaryPressedBrush"] = Solid(accentPressed);
            values["AccentSoftBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(accentSoft, "grass", Math.Min(cfg.PatternOpacity, 0.65), cfg.PatternPixelSize)
                : Solid(accentSoft);
            values["PrimaryForegroundBrush"] = Solid(Colors.White);

            values["PrimaryButtonBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(accent, "grass", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(accent);
            values["PrimaryButtonHoverBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(accentHover, "grass", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(accentHover);
            values["PrimaryButtonPressedBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(accentPressed, "grass", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(accentPressed);
            values["PrimaryButtonBorderBrush"] = Solid(cfg.Bevel ? buttonBorder : accent);

            values["TextMainBrush"] = Solid(textMain);
            values["TextSubBrush"] = Solid(textSub);
            values["TextMutedBrush"] = Solid(textMuted);
            values["TextWarnBrush"] = Solid(warning);
            values["WarningSoftBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(Blend(windowBg, warning, 0.14), "magma", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(Blend(windowBg, warning, 0.16));
            values["TextCritBrush"] = Solid(danger);
            values["TextSuccessBrush"] = Solid(success);

            values["InputBackgroundBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(inputBg, "stone", Math.Min(cfg.PatternOpacity, 0.5), cfg.PatternPixelSize)
                : Solid(inputBg);
            values["InputBorderBrush"] = Solid(inputBorder);
            values["ProgressTrackBrush"] = Solid(Blend(inputBg, textMuted, 0.25));
            values["ChipBackgroundBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(buttonBg, "stone", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(Colors.Transparent);
            values["ChipBorderBrush"] = cfg.Bevel ? Solid(buttonBorder) : Solid(Colors.Transparent);
            values["ChipBorderThickness"] = new Thickness(cfg.Bevel ? Math.Max(1, cfg.ButtonBorderThickness - 1) : 0);
            values["HoverBrush"] = Solid(hover);
            values["SelectedBrush"] = Solid(selected);

            values["ButtonBackgroundBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(buttonBg, "stone", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(buttonBg);
            values["ButtonHoverBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(buttonHover, "stone", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(buttonHover);
            values["ButtonPressedBrush"] = cfg.Bevel
                ? CreateSurfaceBrush(buttonPressed, "stone", cfg.PatternOpacity, cfg.PatternPixelSize)
                : Solid(buttonPressed);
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
            values["SkinBevelLightBrush"] = Solid(MediaColor.FromArgb(118, 255, 255, 255));
            values["SkinBevelDarkBrush"] = Solid(MediaColor.FromArgb(125, 0, 0, 0));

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
                if (string.Equals(hex.Trim(), "transparent", StringComparison.OrdinalIgnoreCase) || hex.Trim() == "#00000000")
                    return Colors.Transparent;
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
            pattern = NormalizePattern(pattern);
            if (pattern == "none" || opacity <= 0.001)
                return Solid(baseColor);

            int px = Math.Clamp(pixelSize, 2, 16);
            const int cells = 16;
            int tile = cells * px;
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Solid(baseColor), null, new RectangleGeometry(new Rect(0, 0, tile, tile))));

            var buckets = new Dictionary<MediaColor, GeometryGroup>();
            void AddPx(int x, int y, MediaColor color, byte alpha = 255)
            {
                color = MediaColor.FromArgb(alpha, color.R, color.G, color.B);
                if (!buckets.TryGetValue(color, out var geo))
                {
                    geo = new GeometryGroup();
                    buckets[color] = geo;
                }
                geo.Children.Add(new RectangleGeometry(new Rect(x * px, y * px, px, px)));
            }

            for (int y = 0; y < cells; y++)
            {
                for (int x = 0; x < cells; x++)
                {
                    // Magma colors use their own hot palette.
                    if (pattern == "magma")
                    {
                        char mc = Cell(MagmaMap, x, y);
                        switch (mc)
                        {
                            case '0': AddPx(x, y, Shade(baseColor, -0.35)); break;
                            case '1': AddPx(x, y, Shade(baseColor, -0.15)); break;
                            case '2': AddPx(x, y, Shade(baseColor, 0.08)); break;
                            case 'm': AddPx(x, y, MediaColor.FromRgb(143, 58, 22)); break;
                            case 'o': AddPx(x, y, MediaColor.FromRgb(216, 102, 30)); break;
                            case 'p': AddPx(x, y, MediaColor.FromRgb(255, 158, 46)); break;
                            default: AddPx(x, y, baseColor); break;
                        }
                        continue;
                    }

                    if (pattern == "grid")
                    {
                        double delta = 0;
                        if (x == 0 || y == 0) delta = -0.22;
                        else if (x == 8 || y == 8) delta = 0.10;
                        if (Math.Abs(delta) > 0.001) AddPx(x, y, Shade(baseColor, delta * opacity));
                        continue;
                    }

                    string[]? map = pattern switch
                    {
                        "dirt" => DirtMap,
                        "stone" => StoneMap,
                        "grass" => GrassMap,
                        "sandstone" => SandstoneMap,
                        "iron_ore" => IronOreMap,
                        "planks" => PlanksMap,
                        _ => null
                    };
                    if (map == null) continue;
                    char ch = Cell(map, x, y);

                    if (pattern == "planks")
                    {
                        int board = y / 4;
                        int jointX = (board % 2 == 0) ? 5 : 11;
                        if (x == jointX && y % 4 != 0) ch = '1';
                    }

                    if (pattern == "iron_ore")
                    {
                        switch (ch)
                        {
                            case 'a': AddPx(x, y, MediaColor.FromRgb(176, 137, 93)); continue;
                            case 'b': AddPx(x, y, MediaColor.FromRgb(204, 167, 121)); continue;
                            case 'c': AddPx(x, y, MediaColor.FromRgb(220, 188, 143)); continue;
                        }
                    }

                    if (pattern == "dirt" && ch == 'g')
                    {
                        var speck = Blend(baseColor, MediaColor.FromRgb(123, 133, 136), 0.68);
                        AddPx(x, y, speck, (byte)Math.Clamp(baseColor.A * opacity, 0, 255));
                        continue;
                    }

                    double deltaValue = pattern switch
                    {
                        "dirt" => ch switch { '0' => -0.48, '1' => -0.32, '2' => -0.17, '3' => -0.02, '4' => 0.13, '5' => 0.27, '6' => 0.42, _ => 0 },
                        "grass" => ch switch { '2' => -0.30, '3' => -0.17, '4' => -0.03, '5' => 0.13, '6' => 0.30, _ => 0 },
                        "stone" => ch switch { '1' => -0.45, '2' => -0.28, '3' => -0.11, '4' => 0.04, '5' => 0.19, '6' => 0.36, _ => 0 },
                        "iron_ore" => ch switch { '1' => -0.45, '2' => -0.28, '3' => -0.11, '4' => 0.04, '5' => 0.19, '6' => 0.36, _ => 0 },
                        "planks" => ch switch { '1' => -0.48, '2' => -0.26, '3' => -0.09, '4' => 0.04, '5' => 0.15, '6' => 0.28, _ => 0 },
                        "sandstone" => ch switch { '1' => -0.30, '2' => -0.18, '3' => -0.10, '4' => -0.02, '5' => 0.08, '6' => 0.20, _ => 0 },
                        _ => 0
                    };

                    if (Math.Abs(deltaValue) > 0.005)
                        AddPx(x, y, Shade(baseColor, deltaValue * opacity));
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

        private static char Cell(string[] map, int x, int y)
        {
            if (y < 0 || y >= map.Length) return '3';
            string row = map[y];
            if (x < 0 || x >= row.Length) return '3';
            return row[x];
        }

        private static MediaColor Blend(MediaColor from, MediaColor to, double amount)
        {
            amount = Math.Clamp(amount, 0.0, 1.0);
            static byte Mix(byte a, byte b, double t) => (byte)Math.Clamp(a + (b - a) * t, 0, 255);
            return MediaColor.FromArgb(255, Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount));
        }

        private static MediaColor Shade(MediaColor color, double delta)
        {
            double factor = Math.Max(0.05, 1.0 + delta);
            byte Channel(byte c) => (byte)Math.Clamp(c * factor, 0, 255);
            return MediaColor.FromArgb(color.A, Channel(color.R), Channel(color.G), Channel(color.B));
        }
    }
}
