using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Helpers;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.ViewModels;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static LiteMonitor.src.UI.Helpers.NativeMethods;

namespace LiteMonitor
{
    public class TaskbarForm : Form
    {
        private readonly Settings _cfg;
        private readonly PanelController _panel;
        private readonly AppController _app;
        private readonly System.Windows.Forms.Timer _timer = new();


        private readonly TaskbarWinHelper _winHelper;
        private readonly TaskbarBizHelper _bizHelper;

        private HorizontalLayout _layout;
        private List<Column>? _cols;
        private DateTime _lastFindHandleTime = DateTime.MinValue;
        private string _lastLayoutSignature = "";
        private readonly TaskbarTooltipHelper _tooltipHelper;


        public string TargetDevice { get; private set; } = "";


        public bool IsMenuOpen => _app.IsMenuOpen;

        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private bool _isWin11;

        public TaskbarForm(Settings cfg, PanelController panel, AppController app)
        {
            _cfg = cfg;
            _panel = panel;
            _app = app;
            TargetDevice = _cfg.TaskbarMonitorDevice;

            _isWin11 = Environment.OSVersion.Version >= new Version(10, 0, 22000);


            _winHelper = new TaskbarWinHelper(this);
            _bizHelper = new TaskbarBizHelper(this, _cfg, _winHelper);


            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            ControlBox = false;
            TopMost = false;
            DoubleBuffered = true;

            ReloadLayout();

            _bizHelper.CheckTheme(true);
            _bizHelper.FindHandles();

            _bizHelper.AttachToTaskbar();
            _winHelper.ApplyLayeredStyle(_bizHelper.TransparentKey, _cfg.TaskbarClickThrough);

            _timer.Interval = Math.Max(_cfg.RefreshMs, 60);
            _timer.Tick += (_, __) => Tick();
            _timer.Start();


            _tooltipHelper = new TaskbarTooltipHelper(this, _cfg, _panel);

            Tick();
        }

        public void ReloadLayout()
        {
            _layout = new HorizontalLayout(ThemeManager.Current, 300, LayoutMode.Taskbar, _cfg);
            _lastLayoutSignature = "";
            _winHelper.ApplyLayeredStyle(_bizHelper.TransparentKey, _cfg.TaskbarClickThrough);
            _bizHelper.CheckTheme(true);


            _tooltipHelper?.ReloadMode();



            if (_cols != null && _cols.Count > 0)
            {
                _layout.Build(_cols, _bizHelper.Height);
                Width = _layout.PanelWidth;
                _bizHelper.UpdatePlacement(Width);
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _winHelper?.RestoreTaskbar();
                _timer.Stop();
                _timer.Dispose();
                _tooltipHelper?.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {



            if (m.Msg == WM_RBUTTONDOWN)
            {
                return;
            }

            if (m.Msg == WM_RBUTTONUP)
            {
                this.BeginInvoke(new Action(ShowContextMenu));
                return;
            }




            if (m.Msg == WM_LBUTTONDBLCLK)
            {
                _app.HandleTaskbarDoubleClick();
                return;
            }

            base.WndProc(ref m);
        }

        private void ShowContextMenu()
        {
            var hit = _panel.HitTestLegacyTaskbarColumns(PointToClient(Cursor.Position));
            TaskbarWinHelper.ActivateWindow(this.Handle);
            _app.ShowContextMenu(hit, isTaskbar: true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                ShowContextMenu();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left)
            {
                _app.HandleTaskbarDoubleClick();
            }
        }

        private void Tick()
        {


            bool isHandleInvalid = !_bizHelper.IsTaskbarValid();


            if (isHandleInvalid && (DateTime.Now - _lastFindHandleTime).TotalSeconds > 2)
            {
                _bizHelper.FindHandles();
                _lastFindHandleTime = DateTime.Now;
            }

            if (Math.Abs(Environment.TickCount) % 5000 < _cfg.RefreshMs) _bizHelper.CheckTheme();




            var nextCols = _panel.GetTaskbarColumns();
            if (nextCols == null || nextCols.Count == 0) return;

            _cols = nextCols;

            _bizHelper.UpdateTaskbarRect();


            if (_bizHelper.IsVertical())
            {

                _bizHelper.BuildVerticalLayout(_cols);
                _lastLayoutSignature = "vertical";
            }
            else
            {



                bool isUninitialized = (_cols.Count > 0 && _cols[0].Bounds.IsEmpty);


                string currentSig = _layout.GetLayoutSignature(_cols) + "_" + _bizHelper.Height;
                bool isContentChanged = (currentSig != _lastLayoutSignature);

                if (isUninitialized || isContentChanged)
                {
                    _layout.Build(_cols, _bizHelper.Height);
                    Width = _layout.PanelWidth;
                    Height = _bizHelper.Height;

                    _lastLayoutSignature = currentSig;
                }
            }

            _bizHelper.UpdatePlacement(Width);

            _tooltipHelper.UpdateContent();

            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(_bizHelper.TransparentKey);
        }

        protected override void OnPaint(PaintEventArgs e)
        {

            // e.Graphics.FillRectangle(Brushes.Red, 0, 0, 20, 20);

            if (_cols == null) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            TaskbarRenderer.Render(g, _cols, _bizHelper.LastIsLightTheme);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
                cp.ExStyle |= 0x08000000;
                if (_cfg != null && _cfg.TaskbarClickThrough)
                {
                    cp.ExStyle |= WS_EX_TRANSPARENT;
                }
                return cp;
            }
        }
    }
}
