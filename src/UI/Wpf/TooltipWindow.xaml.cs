using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;

namespace PCMonitoring
{
    public partial class TooltipWindow : Window
    {
        private IntPtr _hwnd;

        public TooltipWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, __) => _hwnd = new WindowInteropHelper(this).Handle;
        }

        public void SetData(List<GroupLayoutInfo>? groups, PanelStyle? style, double opacity, double widthDip, double scale, bool isBold)
        {
            Opacity = Math.Clamp(opacity, 0.1, 1.0);
            Surface.SetData(groups, style, widthDip, scale, isBold);
            Width = Math.Max(1, Surface.ContentWidth);
            Height = Math.Max(1, Surface.ContentHeight);
        }

        public void UpdatePosition(NativeMethods.RECT targetRect, NativeMethods.POINT cursor, double dpiScale)
        {
            if (dpiScale <= 0) dpiScale = 1.0;
            var monitor = MonitorHelper.GetMonitorFromRect(targetRect);
            var workArea = monitor.WorkArea;

            int w = Math.Max(1, (int)Math.Round(Width * dpiScale));
            int h = Math.Max(1, (int)Math.Round(Height * dpiScale));
            bool isVerticalTaskbar = targetRect.Height > targetRect.Width;

            int x, y;
            if (isVerticalTaskbar)
            {
                y = cursor.Y - h / 2;
                bool isRightSide = (targetRect.Left + targetRect.Width / 2) > (workArea.Left + workArea.Width / 2);
                if (isRightSide)
                {
                    x = targetRect.Left - w - (int)(4 * dpiScale);
                    if (x < workArea.Left) x = workArea.Left + 4;
                }
                else
                {
                    x = targetRect.Right + (int)(4 * dpiScale);
                    if (x + w > workArea.Right) x = workArea.Right - w - 4;
                }
                if (y < workArea.Top) y = workArea.Top + 4;
                if (y + h > workArea.Bottom) y = workArea.Bottom - h - 4;
            }
            else
            {
                x = cursor.X - w / 2;
                y = targetRect.Top - h - (int)(4 * dpiScale);
                if (x < workArea.Left) x = workArea.Left + 4;
                if (x + w > workArea.Right) x = workArea.Right - w - 4;

                bool isBottomSide = targetRect.Top > (workArea.Top + workArea.Height / 2);
                if (isBottomSide)
                {
                    if (y < workArea.Top) y = workArea.Top + 2;
                    if (y + h > workArea.Bottom) y = workArea.Bottom - h - 2;
                }
                else
                {
                    y = targetRect.Bottom + (int)(4 * dpiScale);
                    if (y + h > workArea.Bottom) y = workArea.Bottom - h - 2;
                }
            }

            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd != IntPtr.Zero)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        public void ShowAt()
        {
            if (!IsVisible) Show();
        }
    }
}
