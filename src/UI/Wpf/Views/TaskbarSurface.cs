using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using MediaColor = System.Windows.Media.Color;
using Point = System.Windows.Point;
using AppSettings = PCMonitoring.Settings;

namespace PCMonitoring.src.UI.Wpf.Views
{
    public sealed class TaskbarPaintStyle
    {
        public FontSpec Font { get; init; } = new();
        public bool UseCustomColors { get; init; }
        public MediaColor LabelColor { get; init; }
        public MediaColor SafeColor { get; init; }
        public MediaColor WarnColor { get; init; }
        public MediaColor CritColor { get; init; }

        public static TaskbarPaintStyle Create(AppSettings cfg, double userScale)
        {
            var s = cfg.GetStyle();
            double sizeDip = Math.Max(6.0, s.Size * 96.0 / 72.0 * userScale);
            var font = new FontSpec
            {
                Family = string.IsNullOrWhiteSpace(s.Font) ? "Microsoft YaHei UI" : s.Font,
                Size = sizeDip,
                Bold = s.Bold,
                LineHeight = Math.Ceiling(sizeDip * 1.32)
            };

            if (cfg.TaskbarCustomStyle)
            {
                try
                {
                    var label = ThemeWpf.FromHex(cfg.TaskbarColorLabel);
                    var safe = ThemeWpf.FromHex(cfg.TaskbarColorSafe);
                    var warn = ThemeWpf.FromHex(cfg.TaskbarColorWarn);
                    var crit = ThemeWpf.FromHex(cfg.TaskbarColorCrit);
                    if (label.A == 0 || safe.A == 0 || warn.A == 0 || crit.A == 0)
                        throw new FormatException();
                    return new TaskbarPaintStyle
                    {
                        Font = font,
                        UseCustomColors = true,
                        LabelColor = label,
                        SafeColor = safe,
                        WarnColor = warn,
                        CritColor = crit
                    };
                }
                catch
                {
                    // fall back to system light/dark palette
                }
            }

            return new TaskbarPaintStyle
            {
                Font = font,
                UseCustomColors = false
            };
        }
    }

    public sealed class TaskbarSnapshot
    {
        public bool Vertical { get; init; }
        public HorizontalLayoutResult Layout { get; init; } = null!;
        public TaskbarPaintStyle Paint { get; init; } = null!;
        public bool LightTheme { get; init; }
        public double Width { get; init; }
        public double Height { get; init; }
    }

    public sealed class TaskbarSurface : FrameworkElement
    {
        private static readonly MediaColor LabelLight = MediaColor.FromRgb(20, 20, 20);
        private static readonly MediaColor SafeLight = MediaColor.FromRgb(0x00, 0x80, 0x40);
        private static readonly MediaColor WarnLight = MediaColor.FromRgb(0xB5, 0x75, 0x00);
        private static readonly MediaColor CritLight = MediaColor.FromRgb(0xC0, 0x30, 0x30);

        private static readonly MediaColor LabelDark = Colors.White;
        private static readonly MediaColor SafeDark = MediaColor.FromRgb(0x66, 0xFF, 0x99);
        private static readonly MediaColor WarnDark = MediaColor.FromRgb(0xFF, 0xD6, 0x66);
        private static readonly MediaColor CritDark = MediaColor.FromRgb(0xFF, 0x66, 0x66);

        private TaskbarSnapshot? _snapshot;
        private double _pixelsPerDip = 1.0;

        public TaskbarSnapshot? Snapshot => _snapshot;

        public void SetSnapshot(TaskbarSnapshot? snapshot)
        {
            _snapshot = snapshot;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (_pixelsPerDip <= 0) _pixelsPerDip = 1;

            var snap = _snapshot;
            if (snap == null) return;

            foreach (var col in snap.Layout.Columns)
            {
                if (col.Top != null)
                {
                    Rect rc = !col.BoundsTop.IsEmpty ? col.BoundsTop : col.Bounds;
                    if (!rc.IsEmpty) DrawItem(dc, snap, col.Top, rc);
                }
                if (col.Bottom != null && !col.BoundsBottom.IsEmpty)
                {
                    DrawItem(dc, snap, col.Bottom, col.BoundsBottom);
                }
            }
        }

        private void DrawItem(DrawingContext dc, TaskbarSnapshot snap, MetricItem item, Rect rc)
        {
            if (rc.Width <= 0 || rc.Height <= 0) return;
            string label = item.ShortLabel;
            bool hideLabel = string.IsNullOrEmpty(label) || label == " ";
            if (!hideLabel)
            {
                if (string.IsNullOrEmpty(label)) label = item.Label;
                if (string.IsNullOrEmpty(label)) label = item.Key;
            }

            string value = item.GetFormattedText(true);
            var paint = snap.Paint;
            MediaColor labelColor;
            MediaColor valueColor;
            if (paint.UseCustomColors)
            {
                labelColor = paint.LabelColor;
                valueColor = item.CachedColorState == MetricUtils.STATE_CRIT ? paint.CritColor
                    : item.CachedColorState == MetricUtils.STATE_WARN ? paint.WarnColor
                    : paint.SafeColor;
            }
            else
            {
                labelColor = snap.LightTheme ? LabelLight : LabelDark;
                valueColor = item.CachedColorState == MetricUtils.STATE_CRIT ? (snap.LightTheme ? CritLight : CritDark)
                    : item.CachedColorState == MetricUtils.STATE_WARN ? (snap.LightTheme ? WarnLight : WarnDark)
                    : (snap.LightTheme ? SafeLight : SafeDark);
            }

            if (hideLabel)
            {
                DrawText(dc, value, paint.Font, valueColor, rc, TextAlignment.Left);
                return;
            }

            DrawText(dc, label, paint.Font, labelColor, rc, TextAlignment.Left);
            DrawText(dc, value, paint.Font, valueColor, rc, TextAlignment.Right);
        }

        private void DrawText(DrawingContext dc, string? text, FontSpec font, MediaColor color, Rect rect, TextAlignment align)
        {
            if (string.IsNullOrEmpty(text)) return;
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                ThemeWpf.GetTypeface(font.Family, font.Bold),
                font.Size,
                ThemeWpf.GetBrush(color),
                _pixelsPerDip);
            if (align == TextAlignment.Right)
            {
                ft.MaxTextWidth = Math.Max(1, rect.Width);
                ft.TextAlignment = TextAlignment.Right;
            }
            else if (align == TextAlignment.Center)
            {
                ft.MaxTextWidth = Math.Max(1, rect.Width);
                ft.TextAlignment = TextAlignment.Center;
            }
            double y = rect.Top + (rect.Height - ft.Height) / 2.0;
            dc.DrawText(ft, new Point(rect.Left, y));
        }
    }
}
