using System;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.Services;
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring.src.UI.Wpf.Views
{
    public sealed class TrafficBarControl : FrameworkElement
    {
        public static readonly DependencyProperty TotalProperty =
            DependencyProperty.Register(nameof(Total), typeof(long), typeof(TrafficBarControl), new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty MaxTotalProperty =
            DependencyProperty.Register(nameof(MaxTotal), typeof(long), typeof(TrafficBarControl), new FrameworkPropertyMetadata(1L, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty UploadProperty =
            DependencyProperty.Register(nameof(Upload), typeof(long), typeof(TrafficBarControl), new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty DownloadProperty =
            DependencyProperty.Register(nameof(Download), typeof(long), typeof(TrafficBarControl), new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

        public long Total { get => (long)GetValue(TotalProperty); set => SetValue(TotalProperty, value); }
        public long MaxTotal { get => (long)GetValue(MaxTotalProperty); set => SetValue(MaxTotalProperty, value); }
        public long Upload { get => (long)GetValue(UploadProperty); set => SetValue(UploadProperty, value); }
        public long Download { get => (long)GetValue(DownloadProperty); set => SetValue(DownloadProperty, value); }

        private static MediaColor BarBg => SkinManager.Current.Hover;
        private static MediaColor UpColor => SkinManager.Current.ChartUp;
        private static MediaColor DownColor => SkinManager.Current.ChartDown;

        public TrafficBarControl()
        {
            Loaded += (_, __) => SkinManager.SkinChanged += OnSkinChanged;
            Unloaded += (_, __) => SkinManager.SkinChanged -= OnSkinChanged;
        }

        private void OnSkinChanged() => InvalidateVisual();

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            double left = 10, top = 7, right = 10, bottom = 7;
            var r = new Rect(left, top, Math.Max(0, ActualWidth - left - right), Math.Max(0, ActualHeight - top - bottom));
            if (r.Width <= 0 || r.Height <= 0) return;

            dc.DrawRectangle(new SolidColorBrush(BarBg), null, r);
            if (MaxTotal <= 0 || Total <= 0) return;

            double pct = Math.Sqrt(Total) / Math.Sqrt(MaxTotal);
            pct = Math.Min(1.0, Math.Max(0.0, pct));
            double w = r.Width * pct;
            if (w < 4 && pct > 0) w = 4;
            if (w > r.Width) w = r.Width;
            double upFrac = (double)Upload / Total;
            double wUp = w * upFrac;
            double wDown = w - wUp;
            if (wUp > 0) dc.DrawRectangle(new SolidColorBrush(UpColor), null, new Rect(r.X, r.Y, wUp, r.Height));
            if (wDown > 0) dc.DrawRectangle(new SolidColorBrush(DownColor), null, new Rect(r.X + wUp, r.Y, wDown, r.Height));
        }
    }
}
