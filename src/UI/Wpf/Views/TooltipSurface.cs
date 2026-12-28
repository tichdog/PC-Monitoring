using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;

namespace PCMonitoring.src.UI.Wpf.Views
{
    public sealed class TooltipSurface : FrameworkElement
    {
        private const int PADDING_X = 10;
        private const int PADDING_Y = 8;
        private const int ROW_HEIGHT = 22;
        private const int GROUP_GAP = 4;

        private List<GroupLayoutInfo>? _groups;
        private PanelStyle? _style;
        private FontSpec _font = new();
        private double _scale = 1.0;
        private double _width;
        private double _pixelsPerDip = 1.0;

        public double ContentWidth { get; private set; } = 100;
        public double ContentHeight { get; private set; } = 40;

        public void SetData(List<GroupLayoutInfo>? groups, PanelStyle? style, double widthDip, double scale, bool isBold)
        {
            _groups = groups;
            _style = style;
            _width = Math.Max(40, widthDip);
            _scale = scale <= 0 ? 1.0 : scale;

            if (style != null)
            {
                double size = Math.Max(8 * 96.0 / 72.0 * _scale, style.ItemFont.Size - 0.5 * 96.0 / 72.0 * _scale);
                _font = new FontSpec
                {
                    Family = style.ItemFont.Family,
                    Size = size,
                    Bold = isBold,
                    LineHeight = Math.Ceiling(size * 1.32)
                };
            }

            int totalLines = 0;
            int groupCount = 0;
            if (groups != null)
            {
                groupCount = groups.Count;
                foreach (var g in groups) totalLines += g.Items.Count;
            }

            double paddingY = PADDING_Y * _scale;
            double rowHeight = ROW_HEIGHT * _scale;
            double groupGap = GROUP_GAP * _scale;
            int totalGaps = Math.Max(0, groupCount - 1);
            double contentHeight = totalLines * rowHeight + totalGaps * (groupGap * 2 + 1);
            ContentWidth = _width;
            ContentHeight = Math.Max(1, paddingY * 2 + contentHeight);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_pixelsPerDip <= 0) _pixelsPerDip = 1;

            var style = _style;
            var groups = _groups;
            if (style == null) return;

            MediaColor bg = style.GroupBackground;
            MediaColor border = style.BarBackground;
            var skin = SkinManager.Current;
            MediaBrush bgBrush = ThemeWpf.GetBrush(bg);
            MediaBrush borderBrush = ThemeWpf.GetBrush(border);
            double borderWidth = 1;
            if (skin.Bevel)
            {
                var cfg = skin.Config;
                bgBrush = SkinManager.GetSurfaceBrush("stone", bg, cfg.PatternOpacity, cfg.PatternPixelSize);
                borderBrush = ThemeWpf.GetBrush(skin.Border);
                borderWidth = 2;
            }
            dc.DrawRectangle(bgBrush, null, new Rect(0, 0, ContentWidth, ContentHeight));
            var borderPen = new Pen(borderBrush, borderWidth);
            dc.DrawRectangle(null, borderPen, new Rect(borderWidth / 2, borderWidth / 2, Math.Max(1, ContentWidth - borderWidth), Math.Max(1, ContentHeight - borderWidth)));

            if (groups == null) return;

            double paddingX = PADDING_X * _scale;
            double paddingY = PADDING_Y * _scale;
            double rowHeight = ROW_HEIGHT * _scale;
            double groupGap = GROUP_GAP * _scale;
            double currentY = paddingY;
            double contentWidth = Math.Max(1, ContentWidth - paddingX * 2);

            for (int gi = 0; gi < groups.Count; gi++)
            {
                var group = groups[gi];
                if (gi > 0)
                {
                    currentY += groupGap;
                    dc.DrawLine(new Pen(ThemeWpf.GetBrush(border), 1), new Point(paddingX, currentY), new Point(ContentWidth - paddingX, currentY));
                    currentY += 1 + groupGap;
                }

                foreach (var item in group.Items)
                {
                    string label = string.IsNullOrEmpty(item.Label) ? item.Key : item.Label;
                    string valText = item.GetFormattedText(false);
                    MediaColor valColor = style.GetStateColor(item.CachedColorState, true);
                    var rect = new Rect(paddingX, currentY, contentWidth, rowHeight);
                    DrawText(dc, label, style.TextPrimary, rect, TextAlignment.Left);
                    DrawText(dc, valText, valColor, rect, TextAlignment.Right);
                    currentY += rowHeight;
                }
            }
        }

        private void DrawText(DrawingContext dc, string? text, MediaColor color, Rect rect, TextAlignment align)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0) return;
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                ThemeWpf.GetTypeface(_font.Family, _font.Bold),
                _font.Size,
                ThemeWpf.GetBrush(color),
                _pixelsPerDip)
            {
                MaxLineCount = 1,
                Trimming = TextTrimming.None,
                TextAlignment = align,
                MaxTextWidth = Math.Max(1, rect.Width)
            };
            double y = rect.Top + (rect.Height - ft.Height) / 2.0;
            dc.DrawText(ft, new Point(rect.Left, y));
        }
    }
}
