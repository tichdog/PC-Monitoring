using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.Views;
using LiteMonitor.ThemeEditor;
using MediaColor = System.Windows.Media.Color;
using MessageBox = System.Windows.MessageBox;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace LiteMonitor.src.UI.Wpf.ViewModels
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
        public string[] FontFamilies => AllFonts.Value;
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
            RefreshList();
        }

        public void RefreshList(string? select = null)
        {
            Themes.Clear();
            foreach (var t in ThemeFileService.ListThemes()) Themes.Add(t);
            if (Themes.Count == 0) return;
            string target = select ?? Themes[0];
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
            foreach (var f in ColorFields) f.BindTheme(_current);
            OnPropertyChanged(string.Empty);
            NotifyPreview();
        }

        private void NotifyPreview()
        {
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
