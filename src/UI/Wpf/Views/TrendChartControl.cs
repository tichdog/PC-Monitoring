using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.Services;
using MediaColor = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace PCMonitoring.src.UI.Wpf.Views
{
    public sealed class TrendChartPoint
    {
        public DateTime Time { get; set; }
        public float Avg { get; set; }
        public float Max { get; set; }
        public float Min { get; set; }
        public int Count { get; set; }
    }

    public sealed class TrendChartSeries
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string Unit { get; set; } = "";
        public MediaColor Color { get; set; }
        public List<TrendChartPoint> Points { get; set; } = new();
    }

    public sealed class TrendChartControl : FrameworkElement
    {
        private static MediaColor GridColor => SkinManager.Current.ChartGrid;
        private static MediaColor AxisColor => SkinManager.Current.ChartAxis;
        private static MediaColor TextColor => SkinManager.Current.TextMain;
        private static MediaColor DimTextColor => SkinManager.Current.TextSub;
        private static MediaColor TooltipBack
        {
            get
            {
                var c = SkinManager.Current.ElevatedBackground;
                return MediaColor.FromArgb(245, c.R, c.G, c.B);
            }
        }
        private static MediaColor BackColor => SkinManager.Current.InputBackground;
        private static MediaColor ThresholdColor => SkinManager.Current.Danger;

        private List<TrendChartSeries> _series = new();
        private readonly HashSet<string> _hiddenKeys = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Key, Rect Bounds)> _legendHits = new();
        private DateTime? _hoverTime;
        private string? _highlightKey;
        private int _legendRows = 1;
        private double _pixelsPerDip = 1.0;

        public TrendChartControl()
        {
            Loaded += (_, __) => SkinManager.SkinChanged += OnSkinChanged;
            Unloaded += (_, __) => SkinManager.SkinChanged -= OnSkinChanged;
        }

        private void OnSkinChanged() => InvalidateVisual();

        public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(
            nameof(Series), typeof(IEnumerable<TrendChartSeries>), typeof(TrendChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSeriesChanged));

        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
            nameof(Title), typeof(string), typeof(TrendChartControl),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
            nameof(EmptyText), typeof(string), typeof(TrendChartControl),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ThresholdProperty = DependencyProperty.Register(
            nameof(Threshold), typeof(double?), typeof(TrendChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty HighlightedKeyProperty = DependencyProperty.Register(
            nameof(HighlightedKey), typeof(string), typeof(TrendChartControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnHighlightChanged));

        public IEnumerable<TrendChartSeries>? Series
        {
            get => (IEnumerable<TrendChartSeries>?)GetValue(SeriesProperty);
            set => SetValue(SeriesProperty, value);
        }
        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public string EmptyText { get => (string)GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }
        public double? Threshold { get => (double?)GetValue(ThresholdProperty); set => SetValue(ThresholdProperty, value); }
        public string? HighlightedKey { get => (string?)GetValue(HighlightedKeyProperty); set => SetValue(HighlightedKeyProperty, value); }

        private static void OnSeriesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var c = (TrendChartControl)d;
            c._series = (e.NewValue as IEnumerable<TrendChartSeries>)?.Where(s => s.Points.Count > 0).ToList() ?? new List<TrendChartSeries>();
            c._hiddenKeys.RemoveWhere(k => !c._series.Any(s => s.Key.Equals(k, StringComparison.OrdinalIgnoreCase)));
            c._hoverTime = null;
            c.InvalidateVisual();
        }

        private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var c = (TrendChartControl)d;
            string? key = e.NewValue as string;
            if (!string.IsNullOrWhiteSpace(key))
            {
                c._hiddenKeys.Remove(key);
                c._highlightKey = key;
            }
            else
            {
                c._highlightKey = null;
            }
            c.InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var pos = e.GetPosition(this);
            string? legendKey = HitTestLegend(pos);
            if (legendKey == null) return;
            bool isHidden = _hiddenKeys.Contains(legendKey);
            if (!isHidden && GetVisibleSeries().Count <= 1) return;

            if (isHidden) _hiddenKeys.Remove(legendKey);
            else
            {
                _hiddenKeys.Add(legendKey);
                if (_highlightKey != null && _highlightKey.Equals(legendKey, StringComparison.OrdinalIgnoreCase))
                    _highlightKey = null;
            }
            _hoverTime = null;
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var pos = e.GetPosition(this);
            if (HitTestLegend(pos) != null)
            {
                Cursor = Cursors.Hand;
                if (_hoverTime.HasValue) { _hoverTime = null; InvalidateVisual(); }
                return;
            }

            Cursor = Cursors.Arrow;
            var visibleSeries = GetVisibleSeries();
            var plot = GetPlotRect();
            if (!plot.Contains(pos) || visibleSeries.Count == 0)
            {
                if (_hoverTime.HasValue) { _hoverTime = null; InvalidateVisual(); }
                return;
            }

            var times = GetAllTimes();
            if (times.Count == 0) return;
            DateTime minTime = times.First();
            DateTime maxTime = times.Last();
            double span = Math.Max(1, (maxTime - minTime).TotalSeconds);
            double cursorSeconds = ((pos.X - plot.Left) / Math.Max(1, plot.Width)) * span;
            DateTime cursorTime = minTime.AddSeconds(cursorSeconds);
            DateTime nearest = times.OrderBy(t => Math.Abs((t - cursorTime).TotalSeconds)).First();
            if (_hoverTime != nearest)
            {
                _hoverTime = nearest;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            Cursor = Cursors.Arrow;
            if (_hoverTime.HasValue) { _hoverTime = null; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_pixelsPerDip <= 0) _pixelsPerDip = 1;

            double radius = Math.Min(11, Math.Max(0, SkinManager.Current.Config.CardCornerRadius - 1));
            dc.DrawRoundedRectangle(new SolidColorBrush(BackColor), null,
                new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);

            if (_series.Count == 0)
            {
                DrawTitleAndLegend(dc);
                DrawEmptyText(dc);
                return;
            }

            DrawTitleAndLegend(dc);
            var visibleSeries = GetVisibleSeries();
            if (visibleSeries.Count == 0)
            {
                DrawEmptyText(dc);
                return;
            }

            var plot = GetPlotRect();
            var range = GetValueRange();
            var times = GetAllTimes();
            if (times.Count == 0)
            {
                DrawEmptyText(dc);
                return;
            }

            DateTime minTime = times.First();
            DateTime maxTime = times.Last();
            if (minTime == maxTime) maxTime = minTime.AddMinutes(1);

            DrawGrid(dc, plot, range.Min, range.Max, minTime, maxTime);
            DrawThreshold(dc, plot, range.Min, range.Max);
            DrawLines(dc, plot, range.Min, range.Max, minTime, maxTime);
            DrawHover(dc, plot, range.Min, range.Max, minTime, maxTime);
        }

        private Rect GetPlotRect()
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double left = w < 520 ? 46 : 54;
            double right = w < 520 ? 12 : 22;
            double bottom = h < 280 ? 32 : 42;
            double top = 48 + Math.Max(0, _legendRows - 1) * 22;
            return new Rect(left, top, Math.Max(80, w - left - right), Math.Max(80, h - top - bottom));
        }

        private void DrawEmptyText(DrawingContext dc)
        {
            var ft = MakeText(EmptyText ?? "", 12, DimTextColor, false);
            dc.DrawText(ft, new Point((ActualWidth - ft.Width) / 2, (ActualHeight - ft.Height) / 2));
        }

        private void DrawTitleAndLegend(DrawingContext dc)
        {
            _legendHits.Clear();
            if (!string.IsNullOrEmpty(Title))
            {
                var ft = MakeText(Title, 13, TextColor, true);
                dc.DrawText(ft, new Point(16, 10));
            }

            double maxRight = Math.Max(180, ActualWidth - 16);
            double x = Math.Max(160, MakeText(Title ?? "", 13, TextColor, true).Width + 30);
            double y = 13;
            double rowHeight = 22;
            int rows = 1;

            foreach (var s in _series)
            {
                var ft = MakeText(s.Label ?? "", 12, DimTextColor, false);
                double textWidth = ft.Width;
                double itemWidth = Math.Min(170, Math.Max(82, textWidth + 48));
                if (x + itemWidth > maxRight && x > 16)
                {
                    x = 16;
                    y += rowHeight;
                    rows++;
                }

                bool hidden = _hiddenKeys.Contains(s.Key);
                bool highlighted = IsHighlighted(s);
                var lineColor = hidden ? MediaColor.FromArgb(80, s.Color.R, s.Color.G, s.Color.B) : s.Color;
                var textColor = hidden ? MediaColor.FromArgb(105, DimTextColor.R, DimTextColor.G, DimTextColor.B)
                    : (highlighted ? TextColor : DimTextColor);

                var pen = new Pen(new SolidColorBrush(lineColor), hidden ? 1 : 2);
                if (hidden) pen.DashStyle = DashStyles.Dot;
                dc.DrawLine(pen, new Point(x, y + 9), new Point(x + 18, y + 9));

                var tft = MakeText(s.Label ?? "", 12, textColor, false, itemWidth - 28);
                dc.DrawText(tft, new Point(x + 24, y - 2));

                if (highlighted)
                {
                    var border = new Pen(new SolidColorBrush(MediaColor.FromArgb(120, s.Color.R, s.Color.G, s.Color.B)), 1);
                    dc.DrawRectangle(null, border, new Rect(x - 4, y - 3, itemWidth, rowHeight - 2));
                }

                _legendHits.Add((s.Key, new Rect(x - 6, y - 5, itemWidth + 4, rowHeight)));
                x += itemWidth + 6;
            }
            _legendRows = Math.Max(1, rows);
        }

        private void DrawGrid(DrawingContext dc, Rect plot, double minValue, double maxValue, DateTime minTime, DateTime maxTime)
        {
            var gridPen = new Pen(new SolidColorBrush(GridColor), 1);
            var axisPen = new Pen(new SolidColorBrush(AxisColor), 1);
            dc.DrawRectangle(null, axisPen, plot);

            int ySteps = plot.Height < 180 ? 3 : 4;
            for (int i = 0; i <= ySteps; i++)
            {
                double y = plot.Top + plot.Height * i / ySteps;
                dc.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                double value = maxValue - (maxValue - minValue) * i / ySteps;
                string text = FormatAxisValue(value);
                var ft = MakeText(text, 11, DimTextColor, false);
                dc.DrawText(ft, new Point(plot.Left - ft.Width - 6, y - ft.Height / 2));
            }

            int xSteps = plot.Width < 360 ? 2 : 4;
            for (int i = 0; i <= xSteps; i++)
            {
                double x = plot.Left + plot.Width * i / xSteps;
                dc.DrawLine(gridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                DateTime t = minTime.AddSeconds((maxTime - minTime).TotalSeconds * i / xSteps);
                string label = FormatTimeLabel(t, maxTime - minTime);
                var ft = MakeText(label, 11, DimTextColor, false);
                dc.DrawText(ft, new Point(x - ft.Width / 2, plot.Bottom + 8));
            }
        }

        private void DrawThreshold(DrawingContext dc, Rect plot, double minValue, double maxValue)
        {
            if (!Threshold.HasValue || Threshold.Value < minValue || Threshold.Value > maxValue) return;
            double y = ValueToY((float)Threshold.Value, plot, (float)minValue, (float)maxValue);
            var pen = new Pen(new SolidColorBrush(MediaColor.FromArgb(200, ThresholdColor.R, ThresholdColor.G, ThresholdColor.B)), 1) { DashStyle = DashStyles.Dash };
            dc.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
        }

        private void DrawLines(DrawingContext dc, Rect plot, double minValue, double maxValue, DateTime minTime, DateTime maxTime)
        {
            bool hasHighlight = !string.IsNullOrEmpty(_highlightKey);
            var ordered = GetVisibleSeries().OrderBy(s => IsHighlighted(s) ? 1 : 0).ToList();
            foreach (var s in ordered)
            {
                if (s.Points.Count == 0) continue;
                var points = s.Points.OrderBy(p => p.Time)
                    .Select(p => new Point(TimeToX(p.Time, plot, minTime, maxTime), ValueToY(p.Avg, plot, (float)minValue, (float)maxValue)))
                    .ToArray();

                bool highlighted = IsHighlighted(s);
                MediaColor color = hasHighlight && !highlighted ? MediaColor.FromArgb(95, s.Color.R, s.Color.G, s.Color.B) : s.Color;
                double width = highlighted ? 3 : 2;
                if (points.Length == 1)
                {
                    double r = highlighted ? 4 : 3;
                    dc.DrawEllipse(new SolidColorBrush(color), null, points[0], r, r);
                }
                else
                {
                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(points[0], false, false);
                        ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(color), width), geo);
                }
            }
        }

        private void DrawHover(DrawingContext dc, Rect plot, double minValue, double maxValue, DateTime minTime, DateTime maxTime)
        {
            if (!_hoverTime.HasValue) return;
            double x = TimeToX(_hoverTime.Value, plot, minTime, maxTime);
            dc.DrawLine(new Pen(new SolidColorBrush(MediaColor.FromArgb(150, 200, 215, 235)), 1),
                new Point(x, plot.Top), new Point(x, plot.Bottom));

            var rows = new List<string> { _hoverTime.Value.ToString("MM-dd HH:mm") };
            foreach (var s in GetVisibleSeries())
            {
                var p = s.Points.FirstOrDefault(item => item.Time == _hoverTime.Value);
                if (p == null) continue;
                rows.Add($"{s.Label}: {FormatValue(p.Avg, s.Unit)}");
            }
            if (rows.Count <= 1) return;

            var texts = rows.Select(r => MakeText(r, 11, TextColor, false)).ToList();
            double rowHeight = 16 + 6;
            double width = texts.Max(t => t.Width) + 18;
            double height = rows.Count * rowHeight + 10;
            double left = Math.Min(Math.Max(plot.Left + 8, x + 12), plot.Right - width - 8);
            double top = plot.Top + 8;

            var bg = new SolidColorBrush(TooltipBack);
            var border = new Pen(new SolidColorBrush(SkinManager.Current.Border), 1);
            dc.DrawRoundedRectangle(bg, border, new Rect(left, top, width, height), 8, 8);
            for (int i = 0; i < texts.Count; i++)
                dc.DrawText(texts[i], new Point(left + 9, top + 6 + i * rowHeight));
        }

        private FormattedText MakeText(string text, double size, MediaColor color, bool bold, double maxWidth = 0)
        {
            var ft = new FormattedText(
                text ?? "",
                CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                ThemeWpf.GetTypeface(SkinManager.Current.UiFont.Source, bold),
                size,
                new SolidColorBrush(color),
                _pixelsPerDip);
            if (maxWidth > 0)
            {
                ft.MaxLineCount = 1;
                ft.Trimming = TextTrimming.CharacterEllipsis;
                ft.MaxTextWidth = Math.Max(1, maxWidth);
            }
            return ft;
        }

        private (float Min, float Max) GetValueRange()
        {
            var values = GetVisibleSeries().SelectMany(s => s.Points.SelectMany(p => new[] { p.Min, p.Avg, p.Max })).ToList();
            if (Threshold.HasValue) values.Add((float)Threshold.Value);
            if (values.Count == 0) return (0, 100);
            float min = values.Min();
            float max = values.Max();
            if (Math.Abs(max - min) < 0.01f) { max += 1; min -= 1; }
            float padding = Math.Max(1, (max - min) * 0.12f);
            min = Math.Max(0, min - padding);
            max += padding;
            return (min, max);
        }

        private List<DateTime> GetAllTimes()
            => GetVisibleSeries().SelectMany(s => s.Points.Select(p => p.Time)).Distinct().OrderBy(t => t).ToList();

        private List<TrendChartSeries> GetVisibleSeries()
            => _series.Where(s => !_hiddenKeys.Contains(s.Key)).ToList();

        private bool IsHighlighted(TrendChartSeries s)
            => _highlightKey != null && s.Key.Equals(_highlightKey, StringComparison.OrdinalIgnoreCase);

        private string? HitTestLegend(Point p)
        {
            foreach (var (key, bounds) in _legendHits)
                if (bounds.Contains(p)) return key;
            return null;
        }

        private static double TimeToX(DateTime time, Rect plot, DateTime minTime, DateTime maxTime)
        {
            double span = Math.Max(1, (maxTime - minTime).TotalSeconds);
            double pos = (time - minTime).TotalSeconds / span;
            return plot.Left + plot.Width * pos;
        }

        private static double ValueToY(float value, Rect plot, float minValue, float maxValue)
        {
            float span = Math.Max(0.0001f, maxValue - minValue);
            float pos = (value - minValue) / span;
            return plot.Bottom - plot.Height * pos;
        }

        private static string FormatAxisValue(double value)
        {
            if (value >= 100) return value.ToString("0");
            if (value >= 10) return value.ToString("0.#");
            return value.ToString("0.##");
        }

        private static string FormatValue(float value, string unit)
        {
            string val = value >= 100 ? value.ToString("0") : value.ToString("0.#");
            return string.IsNullOrEmpty(unit) ? val : val + unit;
        }

        private static string FormatTimeLabel(DateTime time, TimeSpan span)
            => span.TotalDays >= 2 ? time.ToString("MM-dd HH:mm") : time.ToString("HH:mm");
    }
}
