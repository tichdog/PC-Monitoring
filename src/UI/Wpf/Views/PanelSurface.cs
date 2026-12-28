using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using MediaColor = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;

namespace PCMonitoring.src.UI.Wpf.Views
{
    /// <summary>
    /// WPF DrawingContext renderer for the monitoring panel (vertical and horizontal modes).
    /// </summary>
    public sealed class PanelSurface : FrameworkElement
    {
        private PanelSnapshot? _snapshot;
        private double _pixelsPerDip = 1.0;

        public PanelSnapshot? Snapshot => _snapshot;

        public void SetSnapshot(PanelSnapshot? snapshot)
        {
            _snapshot = snapshot;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_pixelsPerDip <= 0) _pixelsPerDip = 1.0;

            var snap = _snapshot;
            if (snap == null) return;

            if (snap.IsHorizontal)
            {
                if (snap.Horizontal != null) DrawHorizontal(dc, snap, snap.Horizontal);
            }
            else if (snap.Vertical != null)
            {
                DrawVertical(dc, snap, snap.Vertical);
            }
        }

        private void DrawVertical(DrawingContext dc, PanelSnapshot snap, VerticalLayoutResult layout)
        {
            var s = snap.Style;

            if (layout.ShowMainTitle && !string.IsNullOrEmpty(snap.MainTitle))
            {
                DrawText(dc, snap.MainTitle, s.TitleFont, s.TextTitle, layout.MainTitleRect, TextAlignment.Left, VerticalAlign.Center);
            }

            foreach (var placedGroup in layout.Groups)
            {
                var bounds = placedGroup.Bounds;
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    double radius = Math.Min(s.GroupRadius, Math.Min(bounds.Width, bounds.Height) / 2.0);
                    var skin = SkinManager.Current;
                    if (skin.Bevel)
                    {
                        var skCfg = skin.Config;
                        var groupBrush = SkinManager.GetSurfaceBrush("stone", s.GroupBackground, skCfg.PatternOpacity, skCfg.PatternPixelSize);
                        dc.DrawRoundedRectangle(groupBrush, null, bounds, radius, radius);
                        if (bounds.Width > 4 && bounds.Height > 4)
                        {
                            var borderPen = new Pen(ThemeWpf.GetBrush(skin.Border), 2);
                            var inner = new Rect(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2);
                            double br = Math.Max(0, Math.Min(radius, Math.Min(inner.Width, inner.Height) / 2.0) - 1);
                            dc.DrawRoundedRectangle(null, borderPen, inner, br, br);
                        }
                    }
                    else
                    {
                        dc.DrawRoundedRectangle(ThemeWpf.GetBrush(s.GroupBackground), null, bounds, radius, radius);
                    }
                }

                if (!placedGroup.HideTitle && placedGroup.TitleRect.Width > 0)
                {
                    DrawText(dc, placedGroup.Label, s.GroupFont, s.TextGroup, placedGroup.TitleRect, TextAlignment.Left, VerticalAlign.Center);
                }

                foreach (var pm in placedGroup.Items)
                {
                    var it = pm.Item;
                    switch (pm.Style)
                    {
                        case MetricRenderStyle.TwoColumn:
                            DrawTwoColumnItem(dc, snap, pm);
                            break;
                        case MetricRenderStyle.TextOnly:
                            DrawTextItem(dc, snap, pm);
                            break;
                        default:
                            DrawStandardItem(dc, snap, pm);
                            break;
                    }
                }
            }
        }

        private void DrawStandardItem(DrawingContext dc, PanelSnapshot snap, PlacedMetric pm)
        {
            var s = snap.Style;
            var it = pm.Item;
            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;
            string valText = it.GetFormattedText(false);
            MediaColor valColor = s.GetStateColor(it.CachedColorState, true);

            DrawText(dc, label, s.ItemFont, s.TextPrimary, pm.LabelRect, TextAlignment.Left, VerticalAlign.Center);
            DrawText(dc, valText, s.ValueFont, valColor, pm.ValueRect, TextAlignment.Right, VerticalAlign.Center);
            DrawBar(dc, s, pm);
        }

        private void DrawTwoColumnItem(DrawingContext dc, PanelSnapshot snap, PlacedMetric pm)
        {
            var s = snap.Style;
            var it = pm.Item;
            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;
            bool narrow = snap.Width < 240 * s.Scale;
            string valText = it.GetFormattedText(narrow);
            MediaColor valColor = s.GetStateColor(it.CachedColorState, true);

            DrawText(dc, label, s.ItemFont, s.TextPrimary, pm.LabelRect, TextAlignment.Center, VerticalAlign.Top);
            DrawText(dc, valText, s.ValueFont, valColor, pm.ValueRect, TextAlignment.Center, VerticalAlign.Bottom);
        }

        private void DrawTextItem(DrawingContext dc, PanelSnapshot snap, PlacedMetric pm)
        {
            var s = snap.Style;
            var it = pm.Item;
            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;
            string valText = it.GetFormattedText(false);
            MediaColor valColor = s.GetStateColor(it.CachedColorState, true);

            DrawText(dc, label, s.ItemFont, s.TextPrimary, pm.LabelRect, TextAlignment.Left, VerticalAlign.Center);
            DrawText(dc, valText, s.ItemFont, valColor, pm.ValueRect, TextAlignment.Right, VerticalAlign.Center);

            if (!pm.IsLast && pm.Bounds.Width > 10 && pm.Bounds.Height > 0)
            {
                var barColor = s.BarBackground;
                var sepColor = MediaColor.FromArgb(100, barColor.R, barColor.G, barColor.B);
                var pen = new Pen(ThemeWpf.GetBrush(sepColor), 1.0);
                double y = pm.Bounds.Bottom - 0.5;
                dc.DrawLine(pen, new Point(pm.Bounds.Left + 5, y), new Point(pm.Bounds.Right - 5, y));
            }
        }

        private void DrawBar(DrawingContext dc, PanelStyle s, PlacedMetric pm)
        {
            var rect = pm.BarRect;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            double radius = rect.Height / 2.0;
            dc.DrawRoundedRectangle(ThemeWpf.GetBrush(s.BarBackground), null, rect, radius, radius);

            double percent = pm.Item.CachedPercent;
            double w = rect.Width * percent;
            if (w < 1 && percent > 0) w = 1;
            if (w <= 0) return;
            w = Math.Min(w, rect.Width);

            var fg = new Rect(rect.X, rect.Y, w, rect.Height);
            double fgRadius = Math.Min(w / 2.0, rect.Height / 2.0);
            MediaColor color = s.GetStateColor(pm.Item.CachedColorState, false);
            dc.DrawRoundedRectangle(ThemeWpf.GetBrush(color), null, fg, fgRadius, fgRadius);
        }

        private void DrawHorizontal(DrawingContext dc, PanelSnapshot snap, HorizontalLayoutResult layout)
        {
            foreach (var col in layout.Columns)
            {
                if (col.Bounds.IsEmpty) continue;
                if (col.Top != null && !col.BoundsTop.IsEmpty)
                    DrawHorizontalItem(dc, snap.Style, col.Top, col.BoundsTop);
                if (col.Bottom != null && !col.BoundsBottom.IsEmpty)
                    DrawHorizontalItem(dc, snap.Style, col.Bottom, col.BoundsBottom);
            }
        }

        private void DrawHorizontalItem(DrawingContext dc, PanelStyle s, MetricItem it, Rect rc)
        {
            string value = it.GetFormattedText(true);
            MediaColor valColor = s.GetStateColor(it.CachedColorState, true);

            bool hideLabel = string.IsNullOrEmpty(it.ShortLabel) || it.ShortLabel == " ";
            if (hideLabel)
            {
                DrawText(dc, value, s.ItemFont, valColor, rc, TextAlignment.Left, VerticalAlign.Center);
                return;
            }

            string label = !string.IsNullOrEmpty(it.ShortLabel) ? it.ShortLabel : it.Label;
            if (string.IsNullOrEmpty(label)) label = it.Key;

            DrawText(dc, label, s.ItemFont, s.TextPrimary, rc, TextAlignment.Left, VerticalAlign.Center);
            DrawText(dc, value, s.ValueFont, valColor, rc, TextAlignment.Right, VerticalAlign.Center);
        }

        private enum VerticalAlign
        {
            Top,
            Center,
            Bottom
        }

        private void DrawText(DrawingContext dc, string? text, FontSpec font, MediaColor color, Rect rect, TextAlignment align, VerticalAlign vAlign)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;

            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                ThemeWpf.GetTypeface(font.Family, font.Bold),
                font.Size,
                ThemeWpf.GetBrush(color),
                _pixelsPerDip)
            {
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
                TextAlignment = align,
                MaxTextWidth = Math.Max(1, rect.Width)
            };

            double y = vAlign switch
            {
                VerticalAlign.Top => rect.Top,
                VerticalAlign.Bottom => rect.Bottom - ft.Height,
                _ => rect.Top + (rect.Height - ft.Height) / 2.0
            };

            dc.DrawText(ft, new Point(rect.Left, y));
        }
    }
}
