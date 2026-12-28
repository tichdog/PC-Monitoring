using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.SystemServices.InfoService;
using PCMonitoring.src.UI.Wpf.Services;
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring.src.UI.Wpf.ViewModels
{
    public sealed class CustomPaletteItem
    {
        public string Kind { get; init; } = CustomWidgetKinds.Metric;
        public string MetricKey { get; init; } = "";
        public string Title { get; init; } = "";
        public string CategoryKey { get; init; } = "";
        public string ToolTipText => string.IsNullOrEmpty(MetricKey) ? Title : MetricKey;
    }

    public sealed class CustomPaletteCategoryViewModel : ObservableObject
    {
        private bool _isExpanded;

        public string Key { get; }
        public string Title { get; }
        public ObservableCollection<CustomPaletteItem> Items { get; }
        public int Count => Items.Count;

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        public CustomPaletteCategoryViewModel(string key, string title, IEnumerable<CustomPaletteItem> items)
        {
            Key = key;
            Title = title;
            Items = new ObservableCollection<CustomPaletteItem>(items);
        }
    }

    /// <summary>
    /// One placed element on the custom monitor canvas. Keeps its config in sync with bindings
    /// and owns the live MetricItem used for value rendering.
    /// </summary>
    public sealed class CustomWidgetViewModel : ObservableObject
    {
        private static readonly string[] StyleKeys =
        {
            CustomWidgetStyles.Tile, CustomWidgetStyles.Big, CustomWidgetStyles.Compact, CustomWidgetStyles.Text
        };

        private readonly CustomMonitorViewModel _owner;
        private MetricItem? _metric;
        private PanelStyle? _style;

        private string _valueText = "";
        private double _percentValue;
        private bool _isSelected;
        private bool _isEditing;
        private bool _showResizeHandle;

        private Brush _valueBrush = Brushes.White;
        private Brush _barBrush = Brushes.White;
        private Brush _cardBrush = Brushes.Transparent;
        private Brush _cardBorderBrush = Brushes.Transparent;
        private Brush _titleBrush = Brushes.White;
        private Brush _barTrackBrush = Brushes.Transparent;

        public CustomWidgetConfig Config { get; }

        public CustomWidgetViewModel(CustomMonitorViewModel owner, CustomWidgetConfig config)
        {
            _owner = owner;
            Config = config;
        }

        public string Kind => Config.Kind;
        public string MetricKey => Config.MetricKey;
        public bool IsMetric => Kind == CustomWidgetKinds.Metric;
        public bool IsClock => Kind == CustomWidgetKinds.Clock;
        public bool IsDate => Kind == CustomWidgetKinds.Date;
        public bool IsLabelWidget => Kind == CustomWidgetKinds.Label;
        public bool IsCardWidget => !IsLabelWidget;
        public bool IsNumericMetric => IsMetric && !MetricKey.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase);
        public bool CanChooseStyle => IsMetric;
        public bool CanToggleTitle => IsMetric || IsClock || IsDate;
        public bool CanToggleBorder => IsCardWidget;
        public bool CanToggleBackground => IsCardWidget;
        public bool CanShowBar => IsNumericMetric && (Config.Style == CustomWidgetStyles.Tile || Config.Style == CustomWidgetStyles.Compact);

        public bool UsesTileLayout => IsMetric && Config.Style == CustomWidgetStyles.Tile;
        public bool UsesBigLayout => IsClock || IsDate || (IsMetric && Config.Style == CustomWidgetStyles.Big);
        public bool UsesPlainTextLayout => IsMetric && Config.Style == CustomWidgetStyles.Text;
        public bool UsesRowLayout => IsMetric && (Config.Style == CustomWidgetStyles.Compact || Config.Style == CustomWidgetStyles.Text);
        public bool HasBar => IsNumericMetric && Config.ShowBar &&
                             (Config.Style == CustomWidgetStyles.Tile || Config.Style == CustomWidgetStyles.Compact);

        /// <summary>Font size of the widget heading (title / label text). 0 override inherits the layout default.</summary>
        public double TitleFontSize
        {
            get
            {
                if (Config.TitleFontSize > 0) return Config.TitleFontSize;
                double baseSize = _owner.Layout.TitleFontSize;
                return IsLabelWidget ? baseSize * 1.4 : baseSize;
            }
        }

        /// <summary>Standalone text label uses the same effective title size getter.</summary>
        public double LabelFontSize => TitleFontSize;

        /// <summary>Value font size; per-element override wins over the layout/style default.</summary>
        public double ValueFontSize
        {
            get
            {
                if (Config.ValueFontSize > 0) return Config.ValueFontSize;
                double baseSize = _owner.Layout.ValueFontSize;
                if (IsClock) return baseSize * 1.25;
                if (IsDate) return baseSize * 0.8;
                if (!IsMetric) return baseSize;
                return Config.Style switch
                {
                    CustomWidgetStyles.Big => baseSize * 1.35,
                    CustomWidgetStyles.Compact => baseSize * 0.65,
                    CustomWidgetStyles.Text => baseSize * 0.65,
                    _ => baseSize
                };
            }
        }

        public bool HasValueFont => !IsLabelWidget;

        /// <summary>Per-element title font size shown/edited in the inspector (0 resets to inherited default).</summary>
        public int TitleFontSizeInput
        {
            get => (int)Math.Round(TitleFontSize);
            set
            {
                double v = value <= 0 ? 0 : CustomMonitorLayoutStore.ClampFontSize(value, CustomMonitorLayoutStore.DefaultTitleFontSize);
                if (Math.Abs(Config.TitleFontSize - v) < 0.01)
                {
                    OnPropertyChanged();
                    return;
                }
                Config.TitleFontSize = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TitleFontSize));
                OnPropertyChanged(nameof(LabelFontSize));
                _owner.Persist();
            }
        }

        /// <summary>Per-element value font size shown/edited in the inspector (0 resets to inherited default).</summary>
        public int ValueFontSizeInput
        {
            get => (int)Math.Round(ValueFontSize);
            set
            {
                double v = value <= 0 ? 0 : CustomMonitorLayoutStore.ClampFontSize(value, CustomMonitorLayoutStore.DefaultValueFontSize);
                if (Math.Abs(Config.ValueFontSize - v) < 0.01)
                {
                    OnPropertyChanged();
                    return;
                }
                Config.ValueFontSize = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ValueFontSize));
                _owner.Persist();
            }
        }

        public string Title
        {
            get => Config.Title ?? "";
            set
            {
                string v = value ?? "";
                if ((Config.Title ?? "") == v) return;
                Config.Title = v;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }

        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrEmpty(Config.Title)) return Config.Title;
                if (IsMetric)
                {
                    string label = _metric?.Label ?? "";
                    return string.IsNullOrEmpty(label) ? MetricKey : label;
                }
                if (IsClock) return LanguageManager.T("CustomMonitor.DefaultClockTitle");
                if (IsDate) return LanguageManager.T("CustomMonitor.DefaultDateTitle");
                return Config.Title ?? "";
            }
        }

        public bool ShowTitle
        {
            get => Config.ShowTitle;
            set
            {
                if (Config.ShowTitle == value) return;
                Config.ShowTitle = value;
                OnPropertyChanged();
                _owner.Persist();
            }
        }

        public bool ShowBar
        {
            get => Config.ShowBar;
            set
            {
                if (Config.ShowBar == value) return;
                Config.ShowBar = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasBar));
                _owner.Persist();
            }
        }

        public bool ShowBorder
        {
            get => Config.ShowBorder;
            set
            {
                if (Config.ShowBorder == value) return;
                Config.ShowBorder = value;
                OnPropertyChanged();
                _owner.Persist();
            }
        }

        public bool ShowBackground
        {
            get => Config.ShowBackground;
            set
            {
                if (Config.ShowBackground == value) return;
                Config.ShowBackground = value;
                OnPropertyChanged();
                _owner.Persist();
            }
        }

        public int SelectedStyleIndex
        {
            get
            {
                int idx = Array.IndexOf(StyleKeys, Config.Style);
                return idx < 0 ? 0 : idx;
            }
            set
            {
                if (value < 0 || value >= StyleKeys.Length) return;
                string style = StyleKeys[value];
                if (Config.Style == style) return;
                Config.Style = style;
                NotifyStyleChanged();
                _owner.Persist();
            }
        }

        public string[] StyleOptions => new[]
        {
            LanguageManager.T("CustomMonitor.StyleTile"),
            LanguageManager.T("CustomMonitor.StyleBig"),
            LanguageManager.T("CustomMonitor.StyleCompact"),
            LanguageManager.T("CustomMonitor.StyleText")
        };

        public double X => Config.X;
        public double Y => Config.Y;
        public double Width => Config.Width;
        public double Height => Config.Height;

        public bool IsSelected
        {
            get => _isSelected;
            internal set => SetProperty(ref _isSelected, value);
        }

        public bool IsEditing
        {
            get => _isEditing;
            internal set => SetProperty(ref _isEditing, value);
        }

        /// <summary>Shown only when this widget is the single selected element (resize grip).</summary>
        public bool ShowResizeHandle
        {
            get => _showResizeHandle;
            internal set => SetProperty(ref _showResizeHandle, value);
        }

        public string ValueText
        {
            get => _valueText;
            private set => SetProperty(ref _valueText, value ?? "");
        }

        public double PercentValue
        {
            get => _percentValue;
            private set => SetProperty(ref _percentValue, Math.Clamp(value, 0.0, 100.0));
        }

        public Brush ValueBrush { get => _valueBrush; private set => SetProperty(ref _valueBrush, value); }
        public Brush BarBrush { get => _barBrush; private set => SetProperty(ref _barBrush, value); }
        public Brush CardBrush { get => _cardBrush; private set => SetProperty(ref _cardBrush, value); }
        public Brush CardBorderBrush { get => _cardBorderBrush; private set => SetProperty(ref _cardBorderBrush, value); }
        public Brush TitleBrush { get => _titleBrush; private set => SetProperty(ref _titleBrush, value); }
        public Brush BarTrackBrush { get => _barTrackBrush; private set => SetProperty(ref _barTrackBrush, value); }

        internal void SetBounds(double x, double y, double width, double height)
        {
            bool xChanged = Math.Abs(Config.X - x) > 0.001;
            bool yChanged = Math.Abs(Config.Y - y) > 0.001;
            bool wChanged = Math.Abs(Config.Width - width) > 0.001;
            bool hChanged = Math.Abs(Config.Height - height) > 0.001;

            Config.X = x;
            Config.Y = y;
            Config.Width = width;
            Config.Height = height;

            if (xChanged) OnPropertyChanged(nameof(X));
            if (yChanged) OnPropertyChanged(nameof(Y));
            if (wChanged) OnPropertyChanged(nameof(Width));
            if (hChanged) OnPropertyChanged(nameof(Height));
        }

        public void MoveTo(double x, double y) => _owner.MoveWidget(this, x, y);
        public void MoveSelectionTo(double x, double y) => _owner.MoveSelectionTo(x, y);
        public void EndSelectionDrag() => _owner.EndSelectionDrag();
        public void ResizeBy(double deltaWidth, double deltaHeight) => _owner.ResizeWidget(this, Width + deltaWidth, Height + deltaHeight);
        public void ResizeTo(double width, double height) => _owner.ResizeWidget(this, width, height);

        internal void EnsureMetric(MonitorItemConfig cfg)
        {
            if (!IsMetric) return;
            if (_metric == null)
            {
                _metric = new MetricItem
                {
                    Key = cfg.Key,
                    BoundConfig = cfg,
                    Label = CustomMonitorCatalog.ResolveDisplayLabel(cfg)
                };
            }
            else
            {
                if (!string.Equals(_metric.Key, cfg.Key, StringComparison.Ordinal))
                    _metric.Key = cfg.Key;
                _metric.BoundConfig = cfg;
                _metric.Label = CustomMonitorCatalog.ResolveDisplayLabel(cfg);
            }
            OnPropertyChanged(nameof(DisplayTitle));
        }

        internal void PrimeValue(HardwareMonitor? mon)
        {
            if (!IsMetric || _metric == null) return;
            if (MetricKey.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase)) return;
            var source = mon ?? HardwareMonitor.Instance;
            float? val = source?.Get(MetricKey);
            if (val.HasValue)
            {
                _metric.Value = val.Value;
                _metric.DisplayValue = val.Value;
            }
        }

        internal void UpdateValue(HardwareMonitor? mon, double animationSpeed)
        {
            if (!IsMetric || _metric == null) return;

            string key = MetricKey;
            if (key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
            {
                string dashKey = key.Substring(5);
                if (dashKey.Equals("IP", StringComparison.OrdinalIgnoreCase))
                {
                    string? cachedIp = (mon ?? HardwareMonitor.Instance)?.GetNetworkIP();
                    if (!string.IsNullOrEmpty(cachedIp) && cachedIp != "?")
                        InfoService.Instance.InjectIP(cachedIp);
                }
                _metric.TextValue = InfoService.Instance.GetValue(dashKey);
                _metric.Value = null;
            }
            else
            {
                var source = mon ?? HardwareMonitor.Instance;
                if (source != null)
                {
                    float? val = source.Get(key);
                    _metric.Value = val;
                    _metric.TickSmooth(animationSpeed);
                }
            }

            ValueText = _metric.GetFormattedText(false);
            PercentValue = _metric.CachedPercent * 100.0;
            RefreshStateBrushes();
        }

        internal void SetSpecialText(string text)
        {
            ValueText = text;
        }

        internal void InvalidateValueCache()
        {
            _metric?.InvalidateFormatCache();
        }

        public void ApplyStyle(PanelStyle style)
        {
            _style = style;
            CardBrush = ThemeWpf.GetBrush(style.GroupBackground);
            var border = style.TextGroup;
            border.A = 70;
            CardBorderBrush = ThemeWpf.GetBrush(border);
            TitleBrush = ThemeWpf.GetBrush(style.TextPrimary);
            BarTrackBrush = ThemeWpf.GetBrush(style.BarBackground);
            RefreshStateBrushes();
        }

        private void RefreshStateBrushes()
        {
            if (_style == null) return;
            int state = _metric?.CachedColorState ?? 0;
            ValueBrush = ThemeWpf.GetBrush(_style.GetStateColor(state, true));
            BarBrush = ThemeWpf.GetBrush(_style.GetStateColor(state, false));
        }

        public void RefreshLanguage()
        {
            if (IsMetric)
            {
                var cfg = _owner.ResolveConfig(MetricKey);
                EnsureMetric(cfg);
            }
            else
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
            OnPropertyChanged(nameof(StyleOptions));
            OnPropertyChanged(nameof(SelectedStyleIndex));
            NotifyStyleChanged();
        }

        private void NotifyStyleChanged()
        {
            OnPropertyChanged(nameof(SelectedStyleIndex));
            OnPropertyChanged(nameof(UsesTileLayout));
            OnPropertyChanged(nameof(UsesBigLayout));
            OnPropertyChanged(nameof(UsesPlainTextLayout));
            OnPropertyChanged(nameof(UsesRowLayout));
            OnPropertyChanged(nameof(HasBar));
            OnPropertyChanged(nameof(CanShowBar));
            OnPropertyChanged(nameof(ValueFontSize));
            OnPropertyChanged(nameof(ValueFontSizeInput));
        }

        internal void NotifyFontSizesChanged()
        {
            OnPropertyChanged(nameof(TitleFontSize));
            OnPropertyChanged(nameof(LabelFontSize));
            OnPropertyChanged(nameof(ValueFontSize));
            OnPropertyChanged(nameof(TitleFontSizeInput));
            OnPropertyChanged(nameof(ValueFontSizeInput));
        }
    }

    /// <summary>
    /// Drives the custom monitor window: palette categories, canvas widgets, JSON layouts and live values.
    /// </summary>
    public sealed class CustomMonitorViewModel : ObservableObject
    {
        private sealed class PaletteCategoryDef
        {
            public string Key { get; }
            public List<CustomPaletteItem> Items { get; }
            public PaletteCategoryDef(string key, List<CustomPaletteItem> items)
            {
                Key = key;
                Items = items;
            }
        }

        private readonly Settings _cfg;
        private readonly PanelController? _panel;
        private readonly Dictionary<string, bool> _expandedStates = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CultureInfo> _cultureCache = new(StringComparer.OrdinalIgnoreCase);

        private List<PaletteCategoryDef> _catalog = new();
        private bool _paletteFiltering;
        private readonly List<CustomWidgetViewModel> _selectedWidgets = new();
        private Dictionary<CustomWidgetViewModel, (double X, double Y)>? _dragStartPositions;
        private CustomWidgetViewModel? _dragAnchor;
        private (double X, double Y) _dragAnchorStart;
        private bool _isEditMode;
        private string _searchText = "";
        private string _statusMessage = "";
        private Brush _canvasBackgroundBrush = Brushes.Transparent;
        private Brush _canvasHintBrush = Brushes.Gray;
        private Brush _gridBrush = Brushes.Transparent;
        private bool _canvasBackgroundVisible = true;

        public CustomMonitorLayout Layout { get; private set; }
        public ObservableCollection<CustomWidgetViewModel> Widgets { get; } = new();
        public ObservableCollection<CustomPaletteCategoryViewModel> Categories { get; } = new();

        public event Action? CanvasSizeChanged;

        public bool IsEditMode => _isEditMode;
        public bool IsEmpty => Widgets.Count == 0;
        public bool HasSelection => _selectedWidgets.Count > 0;
        public bool HasSingleSelection => _selectedWidgets.Count == 1;
        public bool HasMultiSelection => _selectedWidgets.Count > 1;
        public int SelectedCount => _selectedWidgets.Count;
        public string MultiSelectionText => string.Format(LanguageManager.T("CustomMonitor.SelectedCount"), _selectedWidgets.Count);
        public string ElementsCountText => string.Format(LanguageManager.T("CustomMonitor.ElementsCount"), Widgets.Count);
        public CustomWidgetViewModel? SelectedWidget => _selectedWidgets.Count == 1 ? _selectedWidgets[0] : null;
        public IReadOnlyList<CustomWidgetViewModel> SelectedWidgets => _selectedWidgets;

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value ?? "");
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                string v = value ?? "";
                if (_searchText == v) return;
                _searchText = v;
                OnPropertyChanged();
                RebuildPalette();
            }
        }

        public bool SnapToGrid
        {
            get => Layout.SnapToGrid;
            set
            {
                if (Layout.SnapToGrid == value) return;
                Layout.SnapToGrid = value;
                OnPropertyChanged();
                Persist();
            }
        }

        public int CanvasWidth
        {
            get => (int)Math.Round(Layout.Width);
            set => SetCanvasSize(value, CanvasHeight);
        }

        public int CanvasHeight
        {
            get => (int)Math.Round(Layout.Height);
            set => SetCanvasSize(CanvasWidth, value);
        }

        public int TitleFontSize
        {
            get => (int)Math.Round(Layout.TitleFontSize);
            set
            {
                double v = CustomMonitorLayoutStore.ClampFontSize(value, CustomMonitorLayoutStore.DefaultTitleFontSize);
                if (Math.Abs(Layout.TitleFontSize - v) < 0.01) { OnPropertyChanged(); return; }
                Layout.TitleFontSize = v;
                foreach (var widget in Widgets) widget.NotifyFontSizesChanged();
                OnPropertyChanged();
                Persist();
            }
        }

        public int ValueFontSize
        {
            get => (int)Math.Round(Layout.ValueFontSize);
            set
            {
                double v = CustomMonitorLayoutStore.ClampFontSize(value, CustomMonitorLayoutStore.DefaultValueFontSize);
                if (Math.Abs(Layout.ValueFontSize - v) < 0.01) { OnPropertyChanged(); return; }
                Layout.ValueFontSize = v;
                foreach (var widget in Widgets) widget.NotifyFontSizesChanged();
                OnPropertyChanged();
                Persist();
            }
        }

        public Brush CanvasBackgroundBrush
        {
            get => _canvasBackgroundBrush;
            private set => SetProperty(ref _canvasBackgroundBrush, value);
        }

        public Brush CanvasHintBrush
        {
            get => _canvasHintBrush;
            private set => SetProperty(ref _canvasHintBrush, value);
        }

        public Brush GridBrush
        {
            get => _gridBrush;
            private set => SetProperty(ref _gridBrush, value);
        }

        // ----- Localized window strings (bound in XAML so language changes apply live) -----
        private static string Tr(string key) => LanguageManager.T("CustomMonitor." + key);
        public string UiTitle => Tr("Title");
        public string UiEditBadge => Tr("EditBadge");
        public string UiConfigure => Tr("Configure");
        public string UiDone => Tr("Done");
        public string UiSave => Tr("Save");
        public string UiLoad => Tr("Load");
        public string UiClear => Tr("Clear");
        public string UiHide => Tr("Hide");
        public string UiOptions => Tr("Options");
        public string UiPaletteTitle => Tr("PaletteTitle");
        public string UiPaletteHint => Tr("PaletteHint");
        public string UiSearchPlaceholder => Tr("SearchPlaceholder");
        public string UiProperties => Tr("Properties");
        public string UiFieldTitle => Tr("FieldTitle");
        public string UiFieldStyle => Tr("FieldStyle");
        public string UiShowTitle => Tr("ShowTitle");
        public string UiShowBar => Tr("ShowBar");
        public string UiDelete => Tr("Delete");
        public string UiDuplicate => Tr("Duplicate");
        public string UiSnapToGrid => Tr("SnapToGrid");
        public string UiCanvasLabel => Tr("CanvasLabel");
        public string UiCanvasWidthTip => Tr("CanvasWidthTip");
        public string UiCanvasHeightTip => Tr("CanvasHeightTip");
        public string UiFontTitle => Tr("FontTitle");
        public string UiFontValue => Tr("FontValue");
        public string UiFontTitleTip => Tr("FontTitleTip");
        public string UiFontValueTip => Tr("FontValueTip");
        public string UiShowTitleTip => Tr("ShowTitleTip");
        public string UiShowBarTip => Tr("ShowBarTip");
        public string UiShowBorder => Tr("ShowBorder");
        public string UiShowBorderTip => Tr("ShowBorderTip");
        public string UiShowBackground => Tr("ShowBackground");
        public string UiShowBackgroundTip => Tr("ShowBackgroundTip");
        public string UiTitleSize => Tr("TitleSize");
        public string UiValueSize => Tr("ValueSize");
        public string UiTitleSizeTip => Tr("TitleSizeTip");
        public string UiValueSizeTip => Tr("ValueSizeTip");
        public string UiMultiSelectionHint => Tr("MultiSelectionHint");
        public string UiCropToContent => Tr("CropToContent");
        public string EmptyHint => IsEditMode ? Tr("EmptyEditHint") : Tr("EmptyViewHint");

        public CustomMonitorViewModel(Settings cfg, PanelController? panel)
        {
            _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
            _panel = panel;

            _cfg.CustomMonitor ??= new CustomMonitorSettings();
            if (_cfg.CustomMonitor.Layout == null)
                _cfg.CustomMonitor.Layout = CustomMonitorLayoutStore.CreateDefaultLayout();
            else
                _cfg.CustomMonitor.Layout = CustomMonitorLayoutStore.Normalize(_cfg.CustomMonitor.Layout);

            Layout = _cfg.CustomMonitor.Layout;
            _cfg.CustomMonitor.Layout = Layout;

            RebuildPalette();
            LoadWidgetsFromLayout();
            RefreshTheme();
            UpdateMetrics();
            UpdateSpecialWidgets();
        }

        private PanelStyle CurrentPanelStyle()
        {
            return _panel?.Style ?? PanelStyle.FromTheme(ThemeManager.Current, _cfg.UIScale);
        }

        internal MonitorItemConfig ResolveConfig(string key)
        {
            string k = (key ?? "").Trim();
            var live = _cfg.MonitorItems.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
            return live ?? new MonitorItemConfig { Key = k };
        }

        internal void Persist()
        {
            _cfg.CustomMonitor.Layout = Layout;
            _cfg.Save();
        }

        // -----------------------------------------------------------------
        // Palette
        // -----------------------------------------------------------------
        private List<PaletteCategoryDef> BuildCatalog()
        {
            var groups = new Dictionary<string, List<CustomPaletteItem>>(StringComparer.OrdinalIgnoreCase);
            var discoveredOrder = new List<string>();

            var items = _cfg.MonitorItems
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Key))
                .OrderBy(x => x.SortIndex)
                .ToList();

            foreach (var cfgItem in items)
            {
                string cat = CustomMonitorCatalog.GetCategoryKey(cfgItem);
                if (!groups.TryGetValue(cat, out var list))
                {
                    list = new List<CustomPaletteItem>();
                    groups[cat] = list;
                    discoveredOrder.Add(cat);
                }
                if (list.Any(i => i.Kind == CustomWidgetKinds.Metric &&
                                  i.MetricKey.Equals(cfgItem.Key, StringComparison.OrdinalIgnoreCase)))
                    continue;
                list.Add(new CustomPaletteItem
                {
                    Kind = CustomWidgetKinds.Metric,
                    MetricKey = cfgItem.Key,
                    Title = CustomMonitorCatalog.ResolveDisplayLabel(cfgItem),
                    CategoryKey = cat
                });
            }

            var result = new List<PaletteCategoryDef>();
            foreach (string key in CustomMonitorCatalog.CategoryOrder)
            {
                if (!groups.TryGetValue(key, out var list)) continue;
                result.Add(new PaletteCategoryDef(key, list));
                groups.Remove(key);
            }
            foreach (string key in discoveredOrder)
            {
                if (!groups.TryGetValue(key, out var list)) continue;
                result.Add(new PaletteCategoryDef(key, list));
                groups.Remove(key);
            }

            var elements = new List<CustomPaletteItem>
            {
                new() { Kind = CustomWidgetKinds.Clock, Title = Tr("WidgetClock"), CategoryKey = CustomMonitorCatalog.CategoryElements },
                new() { Kind = CustomWidgetKinds.Date, Title = Tr("WidgetDate"), CategoryKey = CustomMonitorCatalog.CategoryElements },
                new() { Kind = CustomWidgetKinds.Label, Title = Tr("WidgetLabel"), CategoryKey = CustomMonitorCatalog.CategoryElements }
            };
            result.Add(new PaletteCategoryDef(CustomMonitorCatalog.CategoryElements, elements));
            return result;
        }

        private void CaptureExpandedStates()
        {
            foreach (var category in Categories)
                _expandedStates[category.Key] = category.IsExpanded;
        }

        private void RebuildPalette()
        {
            if (!_paletteFiltering) CaptureExpandedStates();
            _catalog = BuildCatalog();

            string filter = (_searchText ?? "").Trim();
            bool filtering = filter.Length > 0;

            Categories.Clear();
            foreach (var def in _catalog)
            {
                string title = CustomMonitorCatalog.GetCategoryTitle(def.Key);
                List<CustomPaletteItem> items = def.Items;
                if (filtering)
                {
                    items = def.Items.Where(i =>
                        i.Title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (i.MetricKey.Length > 0 && i.MetricKey.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    if (items.Count == 0) continue;
                }

                var cat = new CustomPaletteCategoryViewModel(def.Key, title, items);
                bool defaultExpanded = def.Key.Equals("CPU", StringComparison.OrdinalIgnoreCase) ||
                                       def.Key.Equals(CustomMonitorCatalog.CategoryElements, StringComparison.OrdinalIgnoreCase);
                cat.IsExpanded = filtering || (_expandedStates.TryGetValue(def.Key, out bool wasExpanded) ? wasExpanded : defaultExpanded);
                string key = def.Key;
                cat.PropertyChanged += (_, args) =>
                {
                    if (!_paletteFiltering && args.PropertyName == nameof(CustomPaletteCategoryViewModel.IsExpanded))
                        _expandedStates[key] = cat.IsExpanded;
                };
                Categories.Add(cat);
            }
            _paletteFiltering = filtering;
        }

        // -----------------------------------------------------------------
        // Widgets / layout
        // -----------------------------------------------------------------
        private CustomWidgetViewModel CreateWidgetVm(CustomWidgetConfig config)
        {
            var vm = new CustomWidgetViewModel(this, config);
            if (config.Kind == CustomWidgetKinds.Metric)
            {
                vm.EnsureMetric(ResolveConfig(config.MetricKey));
                vm.PrimeValue(_panel?.Mon);
            }
            vm.ApplyStyle(CurrentPanelStyle());
            vm.IsEditing = IsEditMode;
            UpdateWidgetValue(vm);
            return vm;
        }

        private void UpdateWidgetValue(CustomWidgetViewModel widget)
        {
            if (widget.IsMetric)
                widget.UpdateValue(_panel?.Mon, _cfg.AnimationSpeed);
        }

        private void LoadWidgetsFromLayout()
        {
            _selectedWidgets.Clear();
            Widgets.Clear();
            foreach (var cfgWidget in Layout.Widgets)
            {
                var vm = CreateWidgetVm(cfgWidget);
                Widgets.Add(vm);
            }
            UpdateSelectionFlags();
            NotifySelectionChanged();
            NotifyWidgetCountChanged();
        }

        private void NotifyWidgetCountChanged()
        {
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(ElementsCountText));
        }

        public CustomWidgetViewModel? AddWidget(CustomPaletteItem? item, double? centerX = null, double? centerY = null)
        {
            if (item == null) return null;

            string kind = CustomMonitorLayoutStore.NormalizeKind(item.Kind);
            string metricKey = kind == CustomWidgetKinds.Metric ? (item.MetricKey ?? "").Trim() : "";
            if (kind == CustomWidgetKinds.Metric && metricKey.Length == 0) return null;

            var config = new CustomWidgetConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = kind,
                MetricKey = metricKey,
                Title = kind == CustomWidgetKinds.Label ? Tr("DefaultLabelText") : "",
                Style = CustomWidgetStyles.Tile,
                ShowTitle = true,
                ShowBar = true
            };

            switch (kind)
            {
                case CustomWidgetKinds.Clock:
                    config.Width = 200;
                    config.Height = 104;
                    break;
                case CustomWidgetKinds.Date:
                    config.Width = 260;
                    config.Height = 104;
                    break;
                case CustomWidgetKinds.Label:
                    config.Width = 220;
                    config.Height = 48;
                    break;
                default:
                    config.Width = CustomMonitorLayoutStore.DefaultWidgetWidth;
                    config.Height = CustomMonitorLayoutStore.DefaultWidgetHeight;
                    break;
            }

            double x;
            double y;
            if (centerX.HasValue && centerY.HasValue)
            {
                x = centerX.Value - config.Width / 2.0;
                y = centerY.Value - config.Height / 2.0;
            }
            else
            {
                int step = Widgets.Count % 8;
                x = 10 + step * 20;
                y = 10 + step * 20;
            }

            x = ClampX(x, config.Width);
            y = ClampY(y, config.Height);
            if (Layout.SnapToGrid)
            {
                x = ClampX(Snap(x), config.Width);
                y = ClampY(Snap(y), config.Height);
            }
            config.X = x;
            config.Y = y;

            Layout.Widgets.Add(config);
            var vm = CreateWidgetVm(config);
            Widgets.Add(vm);
            SelectWidget(vm);
            NotifyWidgetCountChanged();
            Persist();
            return vm;
        }

        public CustomWidgetViewModel? DuplicateWidget(CustomWidgetViewModel? source)
        {
            if (source == null) return null;
            var c = source.Config;
            double nx = c.X + 20 <= Layout.Width - c.Width ? c.X + 20 : Math.Max(0, c.X - 20);
            double ny = c.Y + 20 <= Layout.Height - c.Height ? c.Y + 20 : Math.Max(0, c.Y - 20);

            var copy = CloneWidgetConfig(c, nx, ny);
            Layout.Widgets.Add(copy);
            var vm = CreateWidgetVm(copy);
            Widgets.Add(vm);
            SelectWidget(vm);
            NotifyWidgetCountChanged();
            Persist();
            return vm;
        }

        private CustomWidgetConfig CloneWidgetConfig(CustomWidgetConfig c, double x, double y)
        {
            var copy = new CustomWidgetConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = c.Kind,
                MetricKey = c.MetricKey,
                Title = c.Title,
                Style = c.Style,
                ShowTitle = c.ShowTitle,
                ShowBar = c.ShowBar,
                ShowBorder = c.ShowBorder,
                ShowBackground = c.ShowBackground,
                TitleFontSize = c.TitleFontSize,
                ValueFontSize = c.ValueFontSize,
                X = ClampX(x, c.Width),
                Y = ClampY(y, c.Height),
                Width = c.Width,
                Height = c.Height
            };
            if (Layout.SnapToGrid)
            {
                copy.X = ClampX(Snap(copy.X), copy.Width);
                copy.Y = ClampY(Snap(copy.Y), copy.Height);
            }
            return copy;
        }

        public void RemoveWidget(CustomWidgetViewModel? widget)
        {
            if (widget == null) return;
            if (!Widgets.Remove(widget)) return;
            Layout.Widgets.Remove(widget.Config);
            _selectedWidgets.Remove(widget);
            UpdateSelectionFlags();
            NotifySelectionChanged();
            NotifyWidgetCountChanged();
            Persist();
        }

        public void RemoveSelected()
        {
            if (_selectedWidgets.Count == 0) return;
            var toRemove = _selectedWidgets.ToList();
            _selectedWidgets.Clear();
            foreach (var widget in toRemove)
            {
                Widgets.Remove(widget);
                Layout.Widgets.Remove(widget.Config);
            }
            UpdateSelectionFlags();
            NotifySelectionChanged();
            NotifyWidgetCountChanged();
            Persist();
        }

        public void DuplicateSelected()
        {
            if (_selectedWidgets.Count == 0) return;
            if (_selectedWidgets.Count == 1)
            {
                DuplicateWidget(_selectedWidgets[0]);
                return;
            }

            var sources = _selectedWidgets.ToList();
            double offsetX = sources.Any(s => s.X + 20 + s.Width > Layout.Width) ? -20 : 20;
            double offsetY = sources.Any(s => s.Y + 20 + s.Height > Layout.Height) ? -20 : 20;
            if (sources.Any(s => s.X + offsetX < 0)) offsetX = 0;
            if (sources.Any(s => s.Y + offsetY < 0)) offsetY = 0;

            var copies = new List<CustomWidgetViewModel>();
            foreach (var source in sources)
            {
                var copy = CloneWidgetConfig(source.Config, source.X + offsetX, source.Y + offsetY);
                Layout.Widgets.Add(copy);
                var vm = CreateWidgetVm(copy);
                Widgets.Add(vm);
                copies.Add(vm);
            }

            _selectedWidgets.Clear();
            _selectedWidgets.AddRange(copies);
            UpdateSelectionFlags();
            NotifySelectionChanged();
            NotifyWidgetCountChanged();
            Persist();
        }

        public void ClearLayout()
        {
            _selectedWidgets.Clear();
            UpdateSelectionFlags();
            NotifySelectionChanged();
            Widgets.Clear();
            Layout.Widgets.Clear();
            NotifyWidgetCountChanged();
            Persist();
        }

        public void ResetToDefaultLayout()
        {
            ApplyLayout(CustomMonitorLayoutStore.CreateDefaultLayout());
        }

        public void ApplyLayout(CustomMonitorLayout layout)
        {
            Layout = CustomMonitorLayoutStore.Normalize(layout);
            _cfg.CustomMonitor.Layout = Layout;
            LoadWidgetsFromLayout();
            RefreshTheme();
            UpdateMetrics();
            UpdateSpecialWidgets();

            OnPropertyChanged(nameof(CanvasWidth));
            OnPropertyChanged(nameof(CanvasHeight));
            OnPropertyChanged(nameof(TitleFontSize));
            OnPropertyChanged(nameof(ValueFontSize));
            OnPropertyChanged(nameof(SnapToGrid));
            OnPropertyChanged(nameof(ElementsCountText));
            Persist();
            CanvasSizeChanged?.Invoke();
        }

        public void SaveLayoutToFile(string path)
        {
            CustomMonitorLayoutStore.SaveFile(path, Layout);
        }

        public void LoadLayoutFromFile(string path)
        {
            ApplyLayout(CustomMonitorLayoutStore.LoadFile(path));
        }

        /// <summary>
        /// Updates the canvas size without persisting or notifying listeners (used while resizing the window).
        /// </summary>
        internal bool SetCanvasSizeLive(int width, int height)
        {
            int w = Math.Clamp(width, (int)CustomMonitorLayoutStore.MinCanvasWidth, (int)CustomMonitorLayoutStore.MaxCanvasWidth);
            int h = Math.Clamp(height, (int)CustomMonitorLayoutStore.MinCanvasHeight, (int)CustomMonitorLayoutStore.MaxCanvasHeight);
            if (Math.Abs(Layout.Width - w) < 0.5 && Math.Abs(Layout.Height - h) < 0.5) return false;

            Layout.Width = w;
            Layout.Height = h;
            foreach (var widget in Widgets) ClampWidgetToCanvas(widget);

            OnPropertyChanged(nameof(CanvasWidth));
            OnPropertyChanged(nameof(CanvasHeight));
            return true;
        }

        public void SetCanvasSize(int width, int height)
        {
            int minW = (int)CustomMonitorLayoutStore.MinCanvasWidth;
            int minH = (int)CustomMonitorLayoutStore.MinCanvasHeight;
            if (TryGetContentBounds(out double contentRight, out double contentBottom))
            {
                minW = Math.Max(minW, (int)Math.Ceiling(contentRight));
                minH = Math.Max(minH, (int)Math.Ceiling(contentBottom));
            }
            int hardMaxW = (int)CustomMonitorLayoutStore.MaxCanvasWidth;
            int hardMaxH = (int)CustomMonitorLayoutStore.MaxCanvasHeight;
            int w = Math.Clamp(width, Math.Min(minW, hardMaxW), hardMaxW);
            int h = Math.Clamp(height, Math.Min(minH, hardMaxH), hardMaxH);

            if (SetCanvasSizeLive(w, h))
            {
                Persist();
                CanvasSizeChanged?.Invoke();
            }
            else
            {
                OnPropertyChanged(nameof(CanvasWidth));
                OnPropertyChanged(nameof(CanvasHeight));
            }
        }

        /// <summary>
        /// Returns the right/bottom edges of the occupied rectangle (at least 0).
        /// Used to prevent shrinking the window/canvas below the placed elements.
        /// </summary>
        public bool TryGetContentBounds(out double contentRight, out double contentBottom)
        {
            contentRight = 0;
            contentBottom = 0;
            if (Widgets.Count == 0) return false;
            foreach (var widget in Widgets)
            {
                contentRight = Math.Max(contentRight, widget.X + widget.Width);
                contentBottom = Math.Max(contentBottom, widget.Y + widget.Height);
            }
            return true;
        }

        /// <summary>
        /// Applies a canvas size preset and reflows widgets into rows that fit the new width,
        /// so preset changes never produce overlapping elements.
        /// </summary>
        public void ApplySizePresetLayout(int width, int height, int maxWidth = (int)CustomMonitorLayoutStore.MaxCanvasWidth, int maxHeight = (int)CustomMonitorLayoutStore.MaxCanvasHeight)
        {
            int hardMaxW = Math.Clamp(maxWidth, (int)CustomMonitorLayoutStore.MinCanvasWidth, (int)CustomMonitorLayoutStore.MaxCanvasWidth);
            int hardMaxH = Math.Clamp(maxHeight, (int)CustomMonitorLayoutStore.MinCanvasHeight, (int)CustomMonitorLayoutStore.MaxCanvasHeight);
            int targetW = Math.Clamp(width, (int)CustomMonitorLayoutStore.MinCanvasWidth, hardMaxW);
            int targetH = Math.Clamp(height, (int)CustomMonitorLayoutStore.MinCanvasHeight, hardMaxH);

            if (Widgets.Count == 0)
            {
                Layout.Width = targetW;
                Layout.Height = targetH;
                OnPropertyChanged(nameof(CanvasWidth));
                OnPropertyChanged(nameof(CanvasHeight));
                Persist();
                CanvasSizeChanged?.Invoke();
                return;
            }

            const double padding = 0;
            const double gap = 10;
            var ordered = Widgets.OrderBy(w => w.Y).ThenBy(w => w.X).ToList();
            double innerW = Math.Max(1, targetW - padding * 2);
            double maxWidgetWidth = ordered.Max(w => w.Width);
            double maxMinWidth = ordered.Max(w => CustomMonitorLayoutStore.GetMinWidth(w.Kind));
            int preserveCols = Math.Max(1, (int)Math.Floor((innerW + gap) / (maxWidgetWidth + gap)));
            int allowedCols = Math.Max(1, (int)Math.Floor((innerW + gap) / (maxMinWidth + gap)));

            ((double X, double Y, double W, double H)[] Positions, double RequiredH) Build(int cols)
            {
                double slotW = cols <= 1 ? innerW : (innerW - gap * (cols - 1)) / cols;
                var positions = new (double X, double Y, double W, double H)[ordered.Count];
                double y = padding;
                for (int rowStart = 0; rowStart < ordered.Count; rowStart += cols)
                {
                    double rowH = 0;
                    for (int c = 0; c < cols && rowStart + c < ordered.Count; c++)
                    {
                        var widget = ordered[rowStart + c];
                        double minW = Math.Min(CustomMonitorLayoutStore.GetMinWidth(widget.Kind), slotW);
                        double w = Math.Max(minW, Math.Min(widget.Width, slotW));
                        double x = padding + c * (slotW + gap);
                        positions[rowStart + c] = (x, y, w, widget.Height);
                        rowH = Math.Max(rowH, widget.Height);
                    }
                    y += rowH + gap;
                }
                return (positions, y - gap + padding);
            }

            var chosen = Build(preserveCols);
            if (chosen.RequiredH > hardMaxH)
            {
                // Only when a single-width grid cannot fit even the available monitor height
                // (e.g. 8 tiles in a narrow window on a small screen), fall back to denser columns.
                for (int cols = preserveCols + 1; cols <= allowedCols; cols++)
                {
                    var candidate = Build(cols);
                    if (candidate.RequiredH < chosen.RequiredH)
                        chosen = candidate;
                }
            }

            int finalH = (int)Math.Clamp(Math.Ceiling(Math.Max(targetH, chosen.RequiredH)),
                CustomMonitorLayoutStore.MinCanvasHeight, hardMaxH);
            Layout.Width = targetW;
            Layout.Height = finalH;
            for (int i = 0; i < ordered.Count; i++)
            {
                var p = chosen.Positions[i];
                ordered[i].SetBounds(p.X, p.Y, p.W, p.H);
            }
            foreach (var widget in Widgets) ClampWidgetToCanvas(widget);

            OnPropertyChanged(nameof(CanvasWidth));
            OnPropertyChanged(nameof(CanvasHeight));
            Persist();
            CanvasSizeChanged?.Invoke();
        }

        private void ClampWidgetToCanvas(CustomWidgetViewModel widget)
        {
            double nw = Math.Min(widget.Width, Layout.Width);
            double nh = Math.Min(widget.Height, Layout.Height);
            double nx = Math.Clamp(widget.X, 0, Math.Max(0, Layout.Width - nw));
            double ny = Math.Clamp(widget.Y, 0, Math.Max(0, Layout.Height - nh));
            widget.SetBounds(nx, ny, nw, nh);
        }

        /// <summary>
        /// Trims empty canvas space around the placed widgets and shifts widgets so the layout is
        /// tightly cropped to their bounding box (no extra outer margins). Returns true when changed.
        /// </summary>
        public bool FitCanvasToContent(double padding = 0)
        {
            if (Widgets.Count == 0) return false;
            if (padding < 0) padding = 0;

            double minX = Widgets.Min(w => w.X);
            double minY = Widgets.Min(w => w.Y);
            double maxX = Widgets.Max(w => w.X + w.Width);
            double maxY = Widgets.Max(w => w.Y + w.Height);
            double contentW = Math.Max(1, maxX - minX);
            double contentH = Math.Max(1, maxY - minY);

            // No grid rounding here: even a few pixels of rounding would look like a margin.
            double targetW = Math.Ceiling(contentW + padding * 2);
            double targetH = Math.Ceiling(contentH + padding * 2);

            int iw = Math.Clamp((int)Math.Round(targetW), (int)CustomMonitorLayoutStore.MinCanvasWidth, (int)CustomMonitorLayoutStore.MaxCanvasWidth);
            int ih = Math.Clamp((int)Math.Round(targetH), (int)CustomMonitorLayoutStore.MinCanvasHeight, (int)CustomMonitorLayoutStore.MaxCanvasHeight);

            double offsetX = padding - minX;
            double offsetY = padding - minY;

            bool changed = Math.Abs(Layout.Width - iw) > 0.5 ||
                           Math.Abs(Layout.Height - ih) > 0.5 ||
                           Math.Abs(offsetX) > 0.01 ||
                           Math.Abs(offsetY) > 0.01;
            if (!changed) return false;

            Layout.Width = iw;
            Layout.Height = ih;
            foreach (var widget in Widgets)
            {
                double nw = Math.Min(widget.Width, iw);
                double nh = Math.Min(widget.Height, ih);
                double nx = Math.Clamp(widget.X + offsetX, 0, Math.Max(0, iw - nw));
                double ny = Math.Clamp(widget.Y + offsetY, 0, Math.Max(0, ih - nh));
                widget.SetBounds(nx, ny, nw, nh);
            }

            OnPropertyChanged(nameof(CanvasWidth));
            OnPropertyChanged(nameof(CanvasHeight));
            Persist();
            CanvasSizeChanged?.Invoke();
            return true;
        }

        private double ClampX(double x, double width) => Math.Clamp(x, 0, Math.Max(0, Layout.Width - width));
        private double ClampY(double y, double height) => Math.Clamp(y, 0, Math.Max(0, Layout.Height - height));

        private double Snap(double value)
        {
            int g = Math.Max(1, Layout.GridSize);
            return Math.Round(value / g) * g;
        }

        internal void MoveWidget(CustomWidgetViewModel widget, double x, double y)
        {
            x = ClampX(x, widget.Width);
            y = ClampY(y, widget.Height);
            if (Layout.SnapToGrid)
            {
                x = ClampX(Snap(x), widget.Width);
                y = ClampY(Snap(y), widget.Height);
            }
            widget.SetBounds(x, y, widget.Width, widget.Height);
        }

        // ----- Group drag (used by the canvas for single and multi selection) -----
        public void BeginSelectionDrag(CustomWidgetViewModel anchor)
        {
            if (!anchor.IsSelected) SelectWidget(anchor);
            _dragAnchor = anchor;
            _dragAnchorStart = (anchor.X, anchor.Y);
            _dragStartPositions = _selectedWidgets.ToDictionary(w => w, w => (w.X, w.Y));
        }

        public void MoveSelectionTo(double anchorX, double anchorY)
        {
            if (_dragStartPositions == null || _dragAnchor == null || _dragStartPositions.Count == 0) return;

            double desiredX = anchorX;
            double desiredY = anchorY;
            if (Layout.SnapToGrid)
            {
                desiredX = Snap(desiredX);
                desiredY = Snap(desiredY);
            }

            double dx = desiredX - _dragAnchorStart.X;
            double dy = desiredY - _dragAnchorStart.Y;
            double minDx = double.NegativeInfinity;
            double maxDx = double.PositiveInfinity;
            double minDy = double.NegativeInfinity;
            double maxDy = double.PositiveInfinity;
            foreach (var kv in _dragStartPositions)
            {
                var widget = kv.Key;
                var (sx, sy) = kv.Value;
                minDx = Math.Max(minDx, -sx);
                maxDx = Math.Min(maxDx, Layout.Width - widget.Width - sx);
                minDy = Math.Max(minDy, -sy);
                maxDy = Math.Min(maxDy, Layout.Height - widget.Height - sy);
            }
            dx = minDx > maxDx ? 0 : Math.Clamp(dx, minDx, maxDx);
            dy = minDy > maxDy ? 0 : Math.Clamp(dy, minDy, maxDy);

            foreach (var kv in _dragStartPositions)
            {
                var widget = kv.Key;
                var (sx, sy) = kv.Value;
                widget.SetBounds(sx + dx, sy + dy, widget.Width, widget.Height);
            }
        }

        public void EndSelectionDrag()
        {
            _dragStartPositions = null;
            _dragAnchor = null;
        }

        internal void ResizeWidget(CustomWidgetViewModel widget, double width, double height)
        {
            double minW = CustomMonitorLayoutStore.GetMinWidth(widget.Kind);
            double minH = CustomMonitorLayoutStore.GetMinHeight(widget.Kind);
            double maxW = Math.Max(1, Layout.Width - widget.X);
            double maxH = Math.Max(1, Layout.Height - widget.Y);

            width = Math.Clamp(width, Math.Min(minW, maxW), maxW);
            height = Math.Clamp(height, Math.Min(minH, maxH), maxH);
            if (Layout.SnapToGrid)
            {
                width = Math.Clamp(Snap(width), Math.Min(minW, maxW), maxW);
                height = Math.Clamp(Snap(height), Math.Min(minH, maxH), maxH);
            }
            widget.SetBounds(widget.X, widget.Y, width, height);
        }

        public void CommitChanges()
        {
            EndSelectionDrag();
            Persist();
        }

        // -----------------------------------------------------------------
        // Selection / edit mode
        // -----------------------------------------------------------------
        private void UpdateSelectionFlags()
        {
            bool single = _selectedWidgets.Count == 1;
            foreach (var widget in Widgets)
            {
                bool selected = _selectedWidgets.Contains(widget);
                widget.IsSelected = selected;
                widget.ShowResizeHandle = selected && single;
            }
        }

        private void NotifySelectionChanged()
        {
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(HasSingleSelection));
            OnPropertyChanged(nameof(HasMultiSelection));
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(SelectedWidget));
            OnPropertyChanged(nameof(MultiSelectionText));
        }

        public void SelectWidget(CustomWidgetViewModel? widget)
        {
            if (widget == null)
            {
                if (_selectedWidgets.Count == 0) return;
                _selectedWidgets.Clear();
            }
            else
            {
                if (_selectedWidgets.Count == 1 && ReferenceEquals(_selectedWidgets[0], widget)) return;
                _selectedWidgets.Clear();
                _selectedWidgets.Add(widget);
            }
            UpdateSelectionFlags();
            NotifySelectionChanged();
        }

        public void ClearSelection() => SelectWidget(null);

        public void ToggleWidgetSelection(CustomWidgetViewModel widget)
        {
            if (widget == null || !Widgets.Contains(widget)) return;
            if (_selectedWidgets.Contains(widget))
                _selectedWidgets.Remove(widget);
            else
                _selectedWidgets.Add(widget);
            UpdateSelectionFlags();
            NotifySelectionChanged();
        }

        public void SelectWidgetsInRect(Rect rect, bool additive)
        {
            if (!additive) _selectedWidgets.Clear();
            if (rect.Width > 0 && rect.Height > 0)
            {
                foreach (var widget in Widgets)
                {
                    var bounds = new Rect(widget.X, widget.Y, widget.Width, widget.Height);
                    if (bounds.IntersectsWith(rect) && !_selectedWidgets.Contains(widget))
                        _selectedWidgets.Add(widget);
                }
            }
            UpdateSelectionFlags();
            NotifySelectionChanged();
        }

        public void SetEditMode(bool editMode)
        {
            if (_isEditMode == editMode) return;
            _isEditMode = editMode;
            if (!editMode) SelectWidget(null);
            foreach (var widget in Widgets) widget.IsEditing = editMode;
            OnPropertyChanged(nameof(IsEditMode));
            OnPropertyChanged(nameof(EmptyHint));
        }

        // -----------------------------------------------------------------
        // Live data / theme / language
        // -----------------------------------------------------------------
        public void UpdateMetrics()
        {
            foreach (var widget in Widgets)
                UpdateWidgetValue(widget);
        }

        public void UpdateSpecialWidgets()
        {
            if (Widgets.Count == 0) return;
            bool hasClock = false;
            bool hasDate = false;
            foreach (var widget in Widgets)
            {
                if (widget.IsClock) hasClock = true;
                else if (widget.IsDate) hasDate = true;
                if (hasClock && hasDate) break;
            }
            if (!hasClock && !hasDate) return;

            DateTime now = DateTime.Now;
            string time = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string date = "";
            bool dateReady = false;

            foreach (var widget in Widgets)
            {
                if (widget.IsClock)
                {
                    widget.SetSpecialText(time);
                }
                else if (widget.IsDate)
                {
                    if (!dateReady)
                    {
                        date = now.ToString("dddd, d MMMM", GetUiCulture());
                        dateReady = true;
                    }
                    widget.SetSpecialText(date);
                }
            }
        }

        private CultureInfo GetUiCulture()
        {
            string lang = (_cfg.Language ?? "").Trim().ToLowerInvariant();
            if (_cultureCache.TryGetValue(lang, out var cached)) return cached;

            string cultureName = lang switch
            {
                "ru" => "ru-RU",
                "en" => "en-US",
                "de" => "de-DE",
                "es" => "es-ES",
                "fr" => "fr-FR",
                "ja" => "ja-JP",
                "ko" => "ko-KR",
                "zh" => "zh-CN",
                "zh-tw" => "zh-TW",
                _ => ""
            };

            CultureInfo culture;
            try
            {
                culture = string.IsNullOrEmpty(cultureName) ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(cultureName);
            }
            catch
            {
                culture = CultureInfo.CurrentCulture;
            }
            _cultureCache[lang] = culture;
            return culture;
        }

        public void RefreshTheme()
        {
            var style = CurrentPanelStyle();
            CanvasBackgroundBrush = _canvasBackgroundVisible ? ThemeWpf.GetBrush(style.Background) : Brushes.Transparent;
            CanvasHintBrush = ThemeWpf.GetBrush(style.TextGroup);
            GridBrush = CreateGridBrush(style.TextGroup, Math.Max(1, Layout.GridSize));
            foreach (var widget in Widgets) widget.ApplyStyle(style);
        }

        /// <summary>Shows or hides the solid panel background behind the canvas (transparent monitor mode).</summary>
        public void SetCanvasBackgroundVisible(bool visible)
        {
            if (_canvasBackgroundVisible == visible) return;
            _canvasBackgroundVisible = visible;
            RefreshTheme();
        }

        private static Brush CreateGridBrush(MediaColor color, int step)
        {
            int s = Math.Max(4, step);
            var dotColor = MediaColor.FromArgb(75, color.R, color.G, color.B);
            var dotBrush = new SolidColorBrush(dotColor);
            dotBrush.Freeze();
            var geometry = new RectangleGeometry(new Rect(0, 0, 1.25, 1.25));
            geometry.Freeze();
            var drawing = new GeometryDrawing(dotBrush, null, geometry);
            drawing.Freeze();
            var brush = new DrawingBrush(drawing)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, s, s),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, s, s),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None
            };
            brush.Freeze();
            return brush;
        }

        public void RefreshLanguage()
        {
            RefreshCatalog();
            RefreshTheme();
            foreach (var widget in Widgets) widget.InvalidateValueCache();
            UpdateSpecialWidgets();
            UpdateMetrics();
            OnPropertyChanged(string.Empty);
        }

        public void RefreshFromSettings()
        {
            RefreshCatalog();
            RefreshTheme();
            foreach (var widget in Widgets) widget.InvalidateValueCache();
            UpdateMetrics();
            UpdateSpecialWidgets();
        }

        private void RefreshCatalog()
        {
            foreach (var widget in Widgets) widget.RefreshLanguage();
            RebuildPalette();
            OnPropertyChanged(nameof(ElementsCountText));
            OnPropertyChanged(nameof(EmptyHint));
        }
    }
}
