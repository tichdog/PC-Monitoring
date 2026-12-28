using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using LiteMonitor;
using LiteMonitor.src.UI.Wpf.ViewModels;
using System.Diagnostics; // TaskbarForm
using Debug = System.Diagnostics.Debug;


namespace LiteMonitor.src.UI.Helpers
{
    /// <summary>

    /// </summary>
    public class TaskbarTooltipHelper : IDisposable
    {
        private readonly Form _targetForm;
        private readonly Settings _cfg;
        private readonly PanelController _ui;


        private LiteTooltipForm? _tooltipForm;
        private bool _isHovering = false;


        private System.Windows.Forms.Timer? _hoverTimer;

        private System.Windows.Forms.Timer? _pollingTimer;

        private bool _canShow = false;
        private int _cachedTargetWidth = 0;
        private const int HOVER_DELAY_MS = 400;
        private const int POLLING_INTERVAL_MS = 500;
        public TaskbarTooltipHelper(Form targetForm, Settings cfg, PanelController ui)
        {
            _targetForm = targetForm;
            _cfg = cfg;
            _ui = ui;

            Initialize();
        }

        private void Initialize()
        {
            SetupMode();
        }

        public void ReloadMode()
        {

            if (!_targetForm.IsDisposed)
            {
                _targetForm.MouseEnter -= OnMouseEnter;
                _targetForm.MouseLeave -= OnMouseLeave;
                _targetForm.MouseMove -= OnMouseMove;
            }

            _hoverTimer?.Stop();
            _hoverTimer?.Dispose();
            _hoverTimer = null;

            _pollingTimer?.Stop();
            _pollingTimer?.Dispose();
            _pollingTimer = null;


            SetupMode();
        }

        private void SetupMode()
        {

            if (_cfg.TaskbarHoverShowAll)
            {
                if (_tooltipForm == null || _tooltipForm.IsDisposed)
                {
                    _tooltipForm = new LiteTooltipForm();
                }


                _hoverTimer = new System.Windows.Forms.Timer();
                _hoverTimer.Interval = HOVER_DELAY_MS;
                _hoverTimer.Tick += OnHoverTimerTick;

                if (_cfg.TaskbarClickThrough)
                {

                    _pollingTimer = new System.Windows.Forms.Timer();
                    _pollingTimer.Interval = POLLING_INTERVAL_MS;
                    _pollingTimer.Tick += OnPollingTimerTick;
                    _pollingTimer.Start();
                }
                else
                {

                    _targetForm.MouseEnter += OnMouseEnter;
                    _targetForm.MouseLeave += OnMouseLeave;
                    _targetForm.MouseMove += OnMouseMove;
                }
            }
            else
            {

                _tooltipForm?.Dispose();
                _tooltipForm = null;
            }
        }

        /// <summary>

        /// </summary>
        private void OnPollingTimerTick(object? sender, EventArgs e)
        {
            if (_targetForm.IsDisposed) return;

            bool containsMouse = _targetForm.Bounds.Contains(Cursor.Position);

            if (containsMouse && !_isHovering)
            {

                OnMouseEnter(sender, e);
            }
            else if (!containsMouse && _isHovering)
            {

                OnMouseLeave(sender, e);
            }

        }

        private void OnMouseEnter(object? sender, EventArgs e)
        {
            _isHovering = true;
            _canShow = false;
            _cachedTargetWidth = 0;

            _hoverTimer?.Stop();
            _hoverTimer?.Start();
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {


            if (_tooltipForm != null && !_tooltipForm.Visible)
            {
                _hoverTimer?.Stop();
                _hoverTimer?.Start();
            }
        }

        private void OnMouseLeave(object? sender, EventArgs e)
        {
            _isHovering = false;
            _canShow = false;
            _hoverTimer?.Stop();
            _tooltipForm?.Hide();
        }

        private void OnHoverTimerTick(object? sender, EventArgs e)
        {
            _hoverTimer?.Stop();
            if (_isHovering)
            {
                _canShow = true;
                UpdateContent();
            }
        }

        /// <summary>

        /// </summary>
        public void UpdateContent()
        {

            if (_tooltipForm == null || !_cfg.TaskbarHoverShowAll) return;


            if (!_isHovering)
            {
                if (_tooltipForm.Visible) _tooltipForm.Hide();
                return;
            }


            if (_targetForm is TaskbarForm tf && tf.IsMenuOpen)
            {
                if (_tooltipForm.Visible) _tooltipForm.Hide();
                return;
            }




            // if (!_targetForm.Bounds.Contains(Cursor.Position))
            // {
            //     _isHovering = false;
            //     _tooltipForm?.Hide();
            //     return;
            // }


            if (!_canShow && !_tooltipForm.Visible)
            {
                return;
            }


            var groups = _ui.GetMainGroups();
            if (groups == null) return;


            var theme = ThemeManager.Current;


            float scale = theme.Layout.LayoutScale;
            if (scale <= 0.1f) scale = 1.0f;



            int targetWidth = GetTargetWidth(groups, theme, scale);


            bool isBold = _cfg.GetStyle().Bold;

            _tooltipForm.SetData(groups, theme, _cfg.Opacity, targetWidth, scale, isBold);


            if (!_tooltipForm.Visible)
            {

                var rect = _targetForm.RectangleToScreen(_targetForm.ClientRectangle);
                _tooltipForm.UpdatePosition(rect, Cursor.Position);
                _tooltipForm.Show(_targetForm);
            }



        }

        private int GetTargetWidth(List<GroupLayoutInfo> groups, Theme theme, float scale)
        {

            if (_cachedTargetWidth > 0)
            {
                return _cachedTargetWidth;
            }

            int maxPixelW = 0;


            var dashGroup = groups.FirstOrDefault(g => g.GroupName.Equals("DASH", StringComparison.OrdinalIgnoreCase));

            if (dashGroup != null)
            {

                using (var font = new Font(theme.FontItem.FontFamily.Name, Math.Max(8f, theme.FontItem.Size - 0.5f)))
                {
                    foreach (var it in dashGroup.Items)
                    {

                        if (it.Key.IndexOf("DASH.IP", StringComparison.OrdinalIgnoreCase) >= 0||
                            it.Key.IndexOf("DASH.HOST", StringComparison.OrdinalIgnoreCase) >= 0||
                            it.Key.IndexOf("DASH.Time", StringComparison.OrdinalIgnoreCase) >= 0||
                            it.Key.IndexOf("DASH.Uptime", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                        string txt = (it.Label ?? it.Key) + it.GetFormattedText(false);


                        if (txt.Length > 14)
                        {
                            int w = TextRenderer.MeasureText(txt, font, Size.Empty, TextFormatFlags.NoPadding).Width;
                            if (w > maxPixelW) maxPixelW = w;
                            // Debug.Write($"[DASH] Text: {txt}, Length: {txt.Length} w={w} \n");
                        }
                    }
                }
            }


            int minWidthPx = (int)(160 * scale);
            int paddingPx = (int)(40 * scale);

            int targetWidth = minWidthPx;


            if (maxPixelW + paddingPx > targetWidth)
            {
                targetWidth = maxPixelW + paddingPx;
            }

            _cachedTargetWidth = targetWidth;

            return targetWidth;
        }

        public void Dispose()
        {
            if (_tooltipForm != null)
            {
                if (!_targetForm.IsDisposed)
                {
                    _targetForm.MouseEnter -= OnMouseEnter;
                    _targetForm.MouseLeave -= OnMouseLeave;
                    _targetForm.MouseMove -= OnMouseMove;
                }

                _hoverTimer?.Stop();
                _hoverTimer?.Dispose();
                _hoverTimer = null;

                _pollingTimer?.Stop();
                _pollingTimer?.Dispose();
                _pollingTimer = null;

                _tooltipForm.Dispose();
                _tooltipForm = null;
            }
        }
    }
}
