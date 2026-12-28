using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.Views;
using PCMonitoring.ThemeEditor;
using MediaColor = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace PCMonitoring.src.UI.Wpf.ViewModels
{
    public sealed class ThemeColorField : ObservableObject
    {
        private Theme? _theme;
        private readonly Func<Theme, string> _get;
        private readonly Action<Theme, string> _set;
        private readonly Action _onChanged;

        public string Label { get; }
        public string Hex
        {
            get => _theme == null ? "" : _get(_theme);
            set
            {
                if (_theme == null) return;
                _set(_theme, (value ?? "").Trim());
                OnPropertyChanged();
                OnPropertyChanged(nameof(PreviewBrush));
                _onChanged();
            }
        }
        public Brush PreviewBrush
        {
            get
            {
                try { return new SolidColorBrush(ThemeWpf.FromHex(Hex)); }
                catch { return Brushes.Transparent; }
            }
        }
        public RelayCommand PickCommand { get; }

        public ThemeColorField(string label, Func<Theme, string> get, Action<Theme, string> set, Action onChanged)
        {
            Label = label;
            _get = get;
            _set = set;
            _onChanged = onChanged;
            PickCommand = new RelayCommand(() =>
            {
                var hex = ColorEditorDialog.Edit(Hex);
                if (!string.IsNullOrEmpty(hex)) Hex = hex;
            });
        }

        public void BindTheme(Theme? theme)
        {
            _theme = theme;
            OnPropertyChanged(nameof(Hex));
            OnPropertyChanged(nameof(PreviewBrush));
        }
    }

    public sealed class ThemeEditorViewModel : ObservableObject
    {
        private static readonly Lazy<string[]> AllFonts = new(() =>
        {
            try { return System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(n => n).ToArray(); }
            catch { return new[] { "Microsoft YaHei UI" }; }
        });

        private readonly bool _loading;
        private Theme? _current;
        private string? _selectedTheme;

        public ObservableCollection<string> Themes { get; } = new();
        public ObservableCollection<ThemeColorField> ColorFields { get; } = new();
        public ObservableCollection<ThemeColorField> SkinColorFields { get; } = new();
        public string[] FontFamilies => AllFonts.Value;

        public static readonly string[] PatternValues = { "none", "dirt", "stone", "planks", "grid", "grass", "sandstone", "magma", "iron_ore" };
        public string[] PatternOptions { get; } = {
            LanguageManager.T("ThemeEditor.PatternNone"),
            LanguageManager.T("ThemeEditor.PatternDirt"),
            LanguageManager.T("ThemeEditor.PatternStone"),
            LanguageManager.T("ThemeEditor.PatternPlanks"),
            LanguageManager.T("ThemeEditor.PatternGrid"),
            LanguageManager.T("ThemeEditor.PatternGrass"),
            LanguageManager.T("ThemeEditor.PatternSandstone"),
            LanguageManager.T("ThemeEditor.PatternMagma"),
            LanguageManager.T("ThemeEditor.PatternIronOre")
        };
        public string[] SkinStyleOptions { get; } = {
            LanguageManager.T("ThemeEditor.SkinStyleModern"),
            LanguageManager.T("ThemeEditor.SkinStylePixel")
        };
        public Theme? Current => _current;
        public string? CurrentName { get; private set; }

        public event Action? ThemeChanged;

        public string? SelectedTheme
        {
            get => _selectedTheme;
            set
            {
                if (SetProperty(ref _selectedTheme, value) && !string.IsNullOrEmpty(value))
                {
                    LoadTheme(value);
                }
            }
        }

        public ThemeEditorViewModel()
        {
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorBackground"), t => t.Color.Background, (t, v) => t.Color.Background = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorGroupBackground"), t => t.Color.GroupBackground, (t, v) => t.Color.GroupBackground = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorTextTitle"), t => t.Color.TextTitle, (t, v) => t.Color.TextTitle = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorTextGroup"), t => t.Color.TextGroup, (t, v) => t.Color.TextGroup = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorTextPrimary"), t => t.Color.TextPrimary, (t, v) => t.Color.TextPrimary = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorValueSafe"), t => t.Color.ValueSafe, (t, v) => t.Color.ValueSafe = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorValueWarn"), t => t.Color.ValueWarn, (t, v) => t.Color.ValueWarn = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorValueCrit"), t => t.Color.ValueCrit, (t, v) => t.Color.ValueCrit = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorBarBackground"), t => t.Color.BarBackground, (t, v) => t.Color.BarBackground = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorBarLow"), t => t.Color.BarLow, (t, v) => t.Color.BarLow = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorBarMid"), t => t.Color.BarMid, (t, v) => t.Color.BarMid = v, NotifyPreview));
            ColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.ColorBarHigh"), t => t.Color.BarHigh, (t, v) => t.Color.BarHigh = v, NotifyPreview));

            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinWindowBackground"), t => t.Skin.WindowBackground, (t, v) => t.Skin.WindowBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinSidebarBackground"), t => t.Skin.SidebarBackground, (t, v) => t.Skin.SidebarBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinPanelBackground"), t => t.Skin.PanelBackground, (t, v) => t.Skin.PanelBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinElevatedBackground"), t => t.Skin.ElevatedBackground, (t, v) => t.Skin.ElevatedBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinGroupHeaderBackground"), t => t.Skin.GroupHeaderBackground, (t, v) => t.Skin.GroupHeaderBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinCardHeaderBackground"), t => t.Skin.CardHeaderBackground, (t, v) => t.Skin.CardHeaderBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinCardHeaderText"), t => t.Skin.CardHeaderText, (t, v) => t.Skin.CardHeaderText = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinBorder"), t => t.Skin.Border, (t, v) => t.Skin.Border = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinSubtleBorder"), t => t.Skin.SubtleBorder, (t, v) => t.Skin.SubtleBorder = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinButtonBackground"), t => t.Skin.ButtonBackground, (t, v) => t.Skin.ButtonBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinButtonHover"), t => t.Skin.ButtonHover, (t, v) => t.Skin.ButtonHover = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinButtonPressed"), t => t.Skin.ButtonPressed, (t, v) => t.Skin.ButtonPressed = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinButtonBorder"), t => t.Skin.ButtonBorder, (t, v) => t.Skin.ButtonBorder = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinButtonBorderHover"), t => t.Skin.ButtonBorderHover, (t, v) => t.Skin.ButtonBorderHover = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinAccent"), t => t.Skin.Accent, (t, v) => t.Skin.Accent = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinAccentHover"), t => t.Skin.AccentHover, (t, v) => t.Skin.AccentHover = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinAccentPressed"), t => t.Skin.AccentPressed, (t, v) => t.Skin.AccentPressed = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinAccentSoft"), t => t.Skin.AccentSoft, (t, v) => t.Skin.AccentSoft = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinTextMain"), t => t.Skin.TextMain, (t, v) => t.Skin.TextMain = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinTextSub"), t => t.Skin.TextSub, (t, v) => t.Skin.TextSub = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinTextMuted"), t => t.Skin.TextMuted, (t, v) => t.Skin.TextMuted = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinWarning"), t => t.Skin.Warning, (t, v) => t.Skin.Warning = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinDanger"), t => t.Skin.Danger, (t, v) => t.Skin.Danger = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinSuccess"), t => t.Skin.Success, (t, v) => t.Skin.Success = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinInputBackground"), t => t.Skin.InputBackground, (t, v) => t.Skin.InputBackground = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinInputBorder"), t => t.Skin.InputBorder, (t, v) => t.Skin.InputBorder = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinHover"), t => t.Skin.Hover, (t, v) => t.Skin.Hover = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinSelected"), t => t.Skin.Selected, (t, v) => t.Skin.Selected = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinChartUp"), t => t.Skin.ChartUp, (t, v) => t.Skin.ChartUp = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinChartDown"), t => t.Skin.ChartDown, (t, v) => t.Skin.ChartDown = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinChartGrid"), t => t.Skin.ChartGrid, (t, v) => t.Skin.ChartGrid = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinChartAxis"), t => t.Skin.ChartAxis, (t, v) => t.Skin.ChartAxis = v, NotifyPreview));
            SkinColorFields.Add(new ThemeColorField(LanguageManager.T("ThemeEditor.SkinScrollThumb"), t => t.Skin.ScrollThumb, (t, v) => t.Skin.ScrollThumb = v, NotifyPreview));
            string? active = null;
            try { active = Settings.Load().Skin; } catch { }
            RefreshList(active);
        }

        public void RefreshList(string? select = null)
        {
            Themes.Clear();
            foreach (var t in ThemeFileService.ListThemes()) Themes.Add(t);
            if (Themes.Count == 0) return;
            string target = !string.IsNullOrEmpty(select) && Themes.Contains(select!) ? select! : Themes[0];
            _selectedTheme = target;
            OnPropertyChanged(nameof(SelectedTheme));
            LoadTheme(target);
        }

        public void LoadTheme(string name)
        {
            try
            {
                _current = ThemeFileService.LoadTheme(name);
                CurrentName = name;
            }
            catch (Exception ex)
            {
                MessageBox.Show(LanguageManager.T("ThemeEditor.LoadError") + "\n" + ex.Message);
                return;
            }
            _current.Color ??= new ColorConfig();
            _current.Skin ??= new SkinConfig();
            SkinManager.Normalize(_current.Skin);
            foreach (var f in ColorFields) f.BindTheme(_current);
            foreach (var f in SkinColorFields) f.BindTheme(_current);
            OnPropertyChanged(string.Empty);
            NotifyPreview();
        }

        private void NotifyPreview()
        {
            SkinManager.Apply(_current);
            OnPropertyChanged(nameof(Current));
            ThemeChanged?.Invoke();
        }

        private static string FormatDouble(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private static bool TryDouble(string? s, out double v)
        {
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return true;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        private static bool TryInt(string? s, out int v)
        {
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out v)) return true;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
        }

        public string FontFamily
        {
            get => _current?.Font.Family ?? "";
            set { if (_current != null && !string.IsNullOrEmpty(value)) { _current.Font.Family = value; OnPropertyChanged(); NotifyPreview(); } }
        }
        public string ValueFontFamily
        {
            get => _current?.Font.ValueFamily ?? "";
            set { if (_current != null && !string.IsNullOrEmpty(value)) { _current.Font.ValueFamily = value; OnPropertyChanged(); NotifyPreview(); } }
        }
        public string TitleSizeText
        {
            get => _current == null ? "" : FormatDouble(_current.Font.Title);
            set { if (_current != null && TryDouble(value, out double v)) { _current.Font.Title = v; OnPropertyChanged(); NotifyPreview(); } }
        }
        public string GroupSizeText
        {
            get => _current == null ? "" : FormatDouble(_current.Font.Group);
            set { if (_current != null && TryDouble(value, out double v)) { _current.Font.Group = v; OnPropertyChanged(); NotifyPreview(); } }
        }
        public string ItemSizeText
        {
            get => _current == null ? "" : FormatDouble(_current.Font.Item);
            set { if (_current != null && TryDouble(value, out double v)) { _current.Font.Item = v; OnPropertyChanged(); NotifyPreview(); } }
        }
        public string ValueSizeText
        {
            get => _current == null ? "" : FormatDouble(_current.Font.Value);
            set { if (_current != null && TryDouble(value, out double v)) { _current.Font.Value = v; OnPropertyChanged(); NotifyPreview(); } }
        }
        public bool Bold
        {
            get => _current?.Font.Bold ?? false;
            set { if (_current != null) { _current.Font.Bold = value; OnPropertyChanged(); NotifyPreview(); } }
        }

        private string LayoutGet(Func<LayoutConfig, int> get) => _current == null ? "" : get(_current.Layout).ToString(CultureInfo.InvariantCulture);
        private void LayoutSet(Func<LayoutConfig, int> get, Action<LayoutConfig, int> set, string? value, string propName)
        {
            if (_current == null || !TryInt(value, out int v) || v < 0) return;
            set(_current.Layout, v);
            OnPropertyChanged(propName);
            NotifyPreview();
        }

        public string CornerRadiusText { get => LayoutGet(l => l.CornerRadius); set => LayoutSet(l => l.CornerRadius, (l, v) => l.CornerRadius = v, value, nameof(CornerRadiusText)); }
        public string RowHeightText { get => LayoutGet(l => l.RowHeight); set => LayoutSet(l => l.RowHeight, (l, v) => l.RowHeight = v, value, nameof(RowHeightText)); }
        public string PaddingText { get => LayoutGet(l => l.Padding); set => LayoutSet(l => l.Padding, (l, v) => l.Padding = v, value, nameof(PaddingText)); }
        public string GroupRadiusText { get => LayoutGet(l => l.GroupRadius); set => LayoutSet(l => l.GroupRadius, (l, v) => l.GroupRadius = v, value, nameof(GroupRadiusText)); }
        public string GroupPaddingText { get => LayoutGet(l => l.GroupPadding); set => LayoutSet(l => l.GroupPadding, (l, v) => l.GroupPadding = v, value, nameof(GroupPaddingText)); }
        public string GroupSpacingText { get => LayoutGet(l => l.GroupSpacing); set => LayoutSet(l => l.GroupSpacing, (l, v) => l.GroupSpacing = v, value, nameof(GroupSpacingText)); }
        public string GroupBottomText { get => LayoutGet(l => l.GroupBottom); set => LayoutSet(l => l.GroupBottom, (l, v) => l.GroupBottom = v, value, nameof(GroupBottomText)); }
        public string ItemGapText { get => LayoutGet(l => l.ItemGap); set => LayoutSet(l => l.ItemGap, (l, v) => l.ItemGap = v, value, nameof(ItemGapText)); }
        public string GroupTitleOffsetText { get => LayoutGet(l => l.GroupTitleOffset); set => LayoutSet(l => l.GroupTitleOffset, (l, v) => l.GroupTitleOffset = v, value, nameof(GroupTitleOffsetText)); }

        // ---- Shell skin editing ------------------------------------------------
        public int SkinStyleIndex
        {
            get => string.Equals(_current?.Skin?.Style, "pixel", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            set
            {
                if (_current == null || value < 0) return;
                ApplySkinStylePreset(value == 1);
                OnPropertyChanged(string.Empty);
                NotifyPreview();
            }
        }

        private void ApplySkinStylePreset(bool pixel)
        {
            if (_current == null) return;
            var sk = _current.Skin ??= new SkinConfig();
            if (pixel)
            {
                sk.Style = "pixel";
                sk.Bevel = true;
                sk.CornerRadius = 0;
                sk.CardCornerRadius = 0;
                sk.SmallCornerRadius = 0;
                sk.BorderThickness = 2;
                sk.ButtonBorderThickness = 2;
                sk.PatternPixelSize = 4;
                sk.PatternOpacity = 0.8;
                if (sk.WindowPattern == "none") sk.WindowPattern = "dirt";
                if (sk.PanelPattern == "none") sk.PanelPattern = "stone";
                if (sk.SidebarPattern == "none") sk.SidebarPattern = "planks";
                if (sk.ElevatedPattern == "none") sk.ElevatedPattern = "iron_ore";
                if (sk.CardHeaderPattern == "none") sk.CardHeaderPattern = "sandstone";
            }
            else
            {
                sk.Style = "modern";
                sk.Bevel = false;
                sk.CornerRadius = 10;
                sk.CardCornerRadius = 12;
                sk.SmallCornerRadius = 8;
                sk.BorderThickness = 1;
                sk.ButtonBorderThickness = 1;
                sk.WindowPattern = "none";
                sk.PanelPattern = "none";
                sk.SidebarPattern = "none";
                sk.ElevatedPattern = "none";
                sk.CardHeaderPattern = "none";
            }
        }

        private static int PatternIndex(string? value)
        {
            for (int i = 0; i < PatternValues.Length; i++)
                if (string.Equals(PatternValues[i], value, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        public int WindowPatternIndex
        {
            get => PatternIndex(_current?.Skin?.WindowPattern);
            set { if (_current != null && value >= 0 && value < PatternValues.Length) { _current.Skin.WindowPattern = PatternValues[value]; OnPropertyChanged(); NotifyPreview(); } }
        }
        public int PanelPatternIndex
        {
            get => PatternIndex(_current?.Skin?.PanelPattern);
            set { if (_current != null && value >= 0 && value < PatternValues.Length) { _current.Skin.PanelPattern = PatternValues[value]; OnPropertyChanged(); NotifyPreview(); } }
        }
        public int SidebarPatternIndex
        {
            get => PatternIndex(_current?.Skin?.SidebarPattern);
            set { if (_current != null && value >= 0 && value < PatternValues.Length) { _current.Skin.SidebarPattern = PatternValues[value]; OnPropertyChanged(); NotifyPreview(); } }
        }
        public int CardHeaderPatternIndex
        {
            get => PatternIndex(_current?.Skin?.CardHeaderPattern);
            set { if (_current != null && value >= 0 && value < PatternValues.Length) { _current.Skin.CardHeaderPattern = PatternValues[value]; OnPropertyChanged(); NotifyPreview(); } }
        }
        public int ElevatedPatternIndex
        {
            get => PatternIndex(_current?.Skin?.ElevatedPattern);
            set { if (_current != null && value >= 0 && value < PatternValues.Length) { _current.Skin.ElevatedPattern = PatternValues[value]; OnPropertyChanged(); NotifyPreview(); } }
        }
        public bool SkinBevel
        {
            get => _current?.Skin?.Bevel ?? false;
            set { if (_current != null) { _current.Skin.Bevel = value; OnPropertyChanged(); NotifyPreview(); } }
        }

        private string SkinIntGet(Func<SkinConfig, int> get) => _current == null ? "" : get(_current.Skin).ToString(CultureInfo.InvariantCulture);
        private void SkinIntSet(Func<SkinConfig, int> get, Action<SkinConfig, int> set, string? value, string propName)
        {
            if (_current == null || !TryInt(value, out int v) || v < 0) return;
            set(_current.Skin, v);
            OnPropertyChanged(propName);
            NotifyPreview();
        }

        public string SkinCornerRadiusText
        {
            get => SkinIntGet(s => s.CornerRadius);
            set => SkinIntSet(s => s.CornerRadius, (s, v) => s.CornerRadius = v, value, nameof(SkinCornerRadiusText));
        }
        public string SkinCardCornerRadiusText
        {
            get => SkinIntGet(s => s.CardCornerRadius);
            set => SkinIntSet(s => s.CardCornerRadius, (s, v) => s.CardCornerRadius = v, value, nameof(SkinCardCornerRadiusText));
        }
        public string SkinBorderThicknessText
        {
            get => SkinIntGet(s => s.BorderThickness);
            set => SkinIntSet(s => s.BorderThickness, (s, v) => s.BorderThickness = v, value, nameof(SkinBorderThicknessText));
        }
        public string SkinButtonBorderThicknessText
        {
            get => SkinIntGet(s => s.ButtonBorderThickness);
            set => SkinIntSet(s => s.ButtonBorderThickness, (s, v) => s.ButtonBorderThickness = v, value, nameof(SkinButtonBorderThicknessText));
        }

        public void NewTheme()
        {
            string? name = InputDialogWindow.Show(LanguageManager.T("ThemeEditor.NewPrompt"), "");
            if (string.IsNullOrWhiteSpace(name)) return;
            try { ThemeFileService.CreateTheme(name); RefreshList(name); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public void RenameTheme()
        {
            if (string.IsNullOrEmpty(CurrentName)) return;
            string? name = InputDialogWindow.Show(LanguageManager.T("ThemeEditor.RenamePrompt"), CurrentName);
            if (string.IsNullOrWhiteSpace(name)) return;
            try { ThemeFileService.RenameTheme(CurrentName, name); RefreshList(name); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public void CopyTheme()
        {
            if (string.IsNullOrEmpty(CurrentName)) return;
            string? name = InputDialogWindow.Show(LanguageManager.T("ThemeEditor.CopyPrompt"), CurrentName + "_copy");
            if (string.IsNullOrWhiteSpace(name)) return;
            try { ThemeFileService.DuplicateTheme(CurrentName, name); RefreshList(name); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public void DeleteTheme()
        {
            if (string.IsNullOrEmpty(CurrentName)) return;
            string msg = string.Format(LanguageManager.T("ThemeEditor.DeleteConfirm"), CurrentName);
            if (MessageBox.Show(msg, LanguageManager.T("ThemeEditor.DeleteTheme"), MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { ThemeFileService.DeleteTheme(CurrentName); RefreshList(); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        public void SaveTheme()
        {
            if (_current == null || string.IsNullOrEmpty(CurrentName)) return;
            try
            {
                ThemeFileService.SaveTheme(CurrentName, _current);
                string msg = string.Format(LanguageManager.T("ThemeEditor.SavedPrompt"), CurrentName);
                if (MessageBox.Show(msg, LanguageManager.T("Menu.OK"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    AppController.Current?.ApplyThemeFromEditor(CurrentName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(LanguageManager.T("ThemeEditor.SaveError") + "\n" + ex.Message, LanguageManager.T("Menu.SettingsPanel"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
