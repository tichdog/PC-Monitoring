using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.ViewModels;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;

namespace PCMonitoring.src.UI.Wpf.Services
{
    public sealed class TaskbarTooltipController : IDisposable
    {
        private const int HOVER_DELAY_MS = 400;
        private const int POLLING_INTERVAL_MS = 500;

        private readonly Settings _cfg;
        private readonly PanelController _panel;
        private readonly Func<NativeMethods.RECT> _windowRectProvider;
        private readonly Func<double> _dpiProvider;
        private readonly Func<bool> _isMenuOpen;

        private TooltipWindow? _tooltipWindow;
        private DispatcherTimer? _hoverTimer;
        private DispatcherTimer? _pollingTimer;
        private bool _isHovering;
        private bool _canShow;
        private double _cachedTargetWidth;

        public TaskbarTooltipController(Settings cfg, PanelController panel, Func<NativeMethods.RECT> windowRectProvider, Func<double> dpiProvider, Func<bool> isMenuOpen)
        {
            _cfg = cfg;
            _panel = panel;
            _windowRectProvider = windowRectProvider;
            _dpiProvider = dpiProvider;
            _isMenuOpen = isMenuOpen;
            ReloadMode();
        }

        public void ReloadMode()
        {
            DisposeTimersAndWindow();
            if (_cfg.TaskbarHoverShowAll)
            {
                _tooltipWindow = new TooltipWindow();
                _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HOVER_DELAY_MS) };
                _hoverTimer.Tick += (_, __) => OnHoverTimerTick();
                if (_cfg.TaskbarClickThrough)
                {
                    _pollingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(POLLING_INTERVAL_MS) };
                    _pollingTimer.Tick += (_, __) => OnPollingTick();
                    _pollingTimer.Start();
                }
            }
        }

        private void DisposeTimersAndWindow()
        {
            _isHovering = false;
            _canShow = false;
            _cachedTargetWidth = 0;
            if (_hoverTimer != null)
            {
                _hoverTimer.Stop();
                _hoverTimer = null;
            }
            if (_pollingTimer != null)
            {
                _pollingTimer.Stop();
                _pollingTimer = null;
            }
            if (_tooltipWindow != null)
            {
                try { _tooltipWindow.Close(); } catch { }
                _tooltipWindow = null;
            }
        }

        private void OnPollingTick()
        {
            if (_hoverTimer == null) return;
            var rect = _windowRectProvider();
            var cursor = MonitorHelper.GetCursorPosition();
            bool contains = cursor.X >= rect.Left && cursor.X < rect.Right && cursor.Y >= rect.Top && cursor.Y < rect.Bottom;
            if (contains && !_isHovering) OnMouseEnter();
            else if (!contains && _isHovering) OnMouseLeave();
        }

        public void OnMouseEnter()
        {
            if (_cfg == null || !_cfg.TaskbarHoverShowAll) return;
            _isHovering = true;
            _canShow = false;
            _cachedTargetWidth = 0;
            _hoverTimer?.Stop();
            _hoverTimer?.Start();
        }

        public void OnMouseMove()
        {
            if (_cfg.TaskbarHoverShowAll && _tooltipWindow != null && !_tooltipWindow.IsVisible)
            {
                _hoverTimer?.Stop();
                _hoverTimer?.Start();
            }
        }

        public void OnMouseLeave()
        {
            _isHovering = false;
            _canShow = false;
            _hoverTimer?.Stop();
            _tooltipWindow?.Hide();
        }

        private void OnHoverTimerTick()
        {
            _hoverTimer?.Stop();
            if (_isHovering)
            {
                _canShow = true;
                UpdateContent();
            }
        }

        public void UpdateContent()
        {
            if (_tooltipWindow == null || !_cfg.TaskbarHoverShowAll) return;
            if (!_isHovering)
            {
                if (_tooltipWindow.IsVisible) _tooltipWindow.Hide();
                return;
            }
            if (_isMenuOpen())
            {
                if (_tooltipWindow.IsVisible) _tooltipWindow.Hide();
                return;
            }
            if (!_canShow && !_tooltipWindow.IsVisible) return;

            var groups = _panel.GetMainGroups();
            var style = _panel.Style;
            if (groups == null || style == null) return;

            double scale = style.Scale <= 0.1 ? 1.0 : style.Scale;
            double targetWidth = GetTargetWidthDip(groups, style, scale);
            bool isBold = _cfg.GetStyle().Bold;

            _tooltipWindow.SetData(groups, style, _cfg.Opacity, targetWidth, scale, isBold);
            if (!_tooltipWindow.IsVisible)
            {
                _tooltipWindow.ShowAt();
            }
            var rect = _windowRectProvider();
            var cursor = MonitorHelper.GetCursorPosition();
            _tooltipWindow.UpdatePosition(rect, cursor, _dpiProvider());
        }

        private static double GetTargetWidthDip(List<GroupLayoutInfo> groups, PanelStyle style, double scale)
        {
            double maxWidth = 0;
            var dashGroup = groups.FirstOrDefault(g => g.GroupName.Equals("DASH", StringComparison.OrdinalIgnoreCase));
            if (dashGroup != null)
            {
                double size = Math.Max(8 * 96.0 / 72.0 * scale, style.ItemFont.Size - 0.5 * 96.0 / 72.0 * scale);
                bool bold = style.ItemFont.Bold;
                var measurer = new WpfTextMeasurer();
                var font = new FontSpec
                {
                    Family = style.ItemFont.Family,
                    Size = size,
                    Bold = bold,
                    LineHeight = Math.Ceiling(size * 1.32)
                };
                foreach (var it in dashGroup.Items)
                {
                    if (it.Key.IndexOf("DASH.IP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        it.Key.IndexOf("DASH.HOST", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        it.Key.IndexOf("DASH.Time", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        it.Key.IndexOf("DASH.Uptime", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    string txt = (it.Label ?? it.Key) + it.GetFormattedText(false);
                    if (txt.Length > 14)
                    {
                        double w = measurer.MeasureText(txt, font);
                        if (w > maxWidth) maxWidth = w;
                    }
                }
            }

            double minWidth = 160 * scale;
            double padding = 40 * scale;
            return maxWidth + padding > minWidth ? maxWidth + padding : minWidth;
        }

        public void Dispose()
        {
            DisposeTimersAndWindow();
        }
    }
}
