using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.ViewModels;
using LiteMonitor.src.UI.Wpf.Win32;
using static LiteMonitor.src.UI.Wpf.Win32.NativeMethods;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Cursors = System.Windows.Input.Cursors;

namespace LiteMonitor
{
    public partial class MainWindow : Window
    {
        private enum DockEdge { None, Left, Right, Top }

        private Settings _cfg = null!;
        private PanelController _panel = null!;
        private AppController _app = null!;
        private IntPtr _hwnd;
        private int _wmTaskbarCreated;

        private readonly DispatcherTimer _autoHideTimer;
        private readonly DispatcherTimer _topMostTimer;

        private bool _mouseLeftDown;
        private bool _isResizing;
        private bool _isDragging;
        private bool _movedDuringDrag;
        private int _resizeStartCursorX;
        private double _resizeStartWidthDip;
        private NativeMethods.POINT _dragStartCursor;
        private NativeMethods.RECT _dragStartRect;

        private DateTime _keepVisibleUntil = DateTime.MinValue;
        private bool _isAutoHidden;
        private DockEdge _dockEdge = DockEdge.None;
        private bool _fadeInStarted;

        public event Action? TaskbarCreated;
        public event Action? DisplayChanged;

        public IntPtr Handle => _hwnd;
        public bool IsAutoHidden => _isAutoHidden;

        public MainWindow()
        {
            InitializeComponent();

            _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _autoHideTimer.Tick += (_, __) => CheckAutoHide();

            _topMostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _topMostTimer.Tick += (_, __) => TopMostTick();

            SourceInitialized += OnSourceInitialized;
            PreviewMouseLeftButtonDown += OnMouseLeftButtonDown;
            PreviewMouseMove += OnMouseMove;
            PreviewMouseLeftButtonUp += OnMouseLeftButtonUp;
            PreviewMouseRightButtonUp += OnMouseRightButtonUp;
            MouseLeave += OnMouseLeave;
        }

        public void Attach(Settings cfg, PanelController panel, AppController app)
        {
            _cfg = cfg;
            _panel = panel;
            _app = app;
            _panel.Updated += OnPanelUpdated;
            _panel.DeviceItemsChanged += () => { };
            OnPanelUpdated();
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");
            if (_wmTaskbarCreated != 0)
            {
                try { ChangeWindowMessageFilter((uint)_wmTaskbarCreated, MSGFLT_ADD); } catch { }
            }
            var source = HwndSource.FromHwnd(_hwnd);
            source?.AddHook(WndProc);
            ApplyClickThrough(_cfg.ClickThrough);
            RefreshTopMost(_cfg.TopMost, forceReinsert: true);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_wmTaskbarCreated != 0 && msg == _wmTaskbarCreated)
            {
                TaskbarCreated?.Invoke();
            }
            else if (msg == WM_DISPLAYCHANGE)
            {
                DisplayChanged?.Invoke();
            }
            return IntPtr.Zero;
        }

        private void OnPanelUpdated()
        {
            var snap = _panel.CurrentSnapshot;
            if (snap == null) return;

            RootBorder.CornerRadius = new CornerRadius(Math.Min(Math.Max(0, snap.Style.CornerRadius), 32));
            RootBorder.Background = ThemeWpf.GetBrush(snap.Style.Background);

            double w = Math.Max(1, snap.Width);
            double h = Math.Max(1, snap.Height);
            if (Math.Abs(Width - w) > 0.05) Width = w;
            if (Math.Abs(Height - h) > 0.05) Height = h;

            Surface.SetSnapshot(snap);
        }

        public double DpiScale
        {
            get
            {
                if (_hwnd != IntPtr.Zero)
                {
                    try
                    {
                        uint dpi = GetDpiForWindow(_hwnd);
                        if (dpi > 0) return dpi / 96.0;
                    }
                    catch { }
                }
                try
                {
                    uint sysDpi = GetDpiForSystem();
                    if (sysDpi > 0) return sysDpi / 96.0;
                }
                catch { }
                var dpiInfo = VisualTreeHelper.GetDpi(this);
                return dpiInfo.DpiScaleX > 0 ? dpiInfo.DpiScaleX : 1.0;
            }
        }

        public void PlayFadeIn(double targetOpacity)
        {
            double target = Math.Clamp(targetOpacity, 0.1, 1.0);
            if (_fadeInStarted)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = target;
                return;
            }
            _fadeInStarted = true;
            Opacity = 0;
            var anim = new DoubleAnimation(0, target, TimeSpan.FromMilliseconds(320))
            {
                FillBehavior = FillBehavior.Stop
            };
            anim.Completed += (_, __) =>
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = target;
            };
            BeginAnimation(OpacityProperty, anim);
        }

        public void ApplyWindowState(bool applyOpacity = true)
        {
            if (_cfg == null) return;
            RefreshTopMost(_cfg.TopMost, forceReinsert: true);
            ApplyClickThrough(_cfg.ClickThrough);

            if (applyOpacity)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = Math.Clamp(_cfg.Opacity, 0.1, 1.0);
            }

            if (_cfg.AutoHide) _autoHideTimer.Start();
            else _autoHideTimer.Stop();
        }

        public void ApplyClickThrough(bool enable)
        {
            if (_hwnd == IntPtr.Zero) return;
            try
            {
                int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
                if (enable)
                    SetWindowLong(_hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_LAYERED);
                else
                    SetWindowLong(_hwnd, GWL_EXSTYLE, ex & ~WS_EX_TRANSPARENT);
            }
            catch { }
        }

        public bool IsTopMostStyleApplied()
        {
            if (_hwnd == IntPtr.Zero) return false;
            try
            {
                int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
                return (ex & WS_EX_TOPMOST) != 0;
            }
            catch { return false; }
        }

        public void RefreshTopMost(bool enabled, bool forceReinsert = false)
        {
            if (_hwnd == IntPtr.Zero) return;
            try
            {
                Topmost = enabled;
                uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER;
                if (enabled)
                {
                    if (forceReinsert)
                        SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                    SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
                }
                else
                {
                    SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                }
            }
            catch { }
        }

        private void TopMostTick()
        {
            if (_cfg == null || !IsVisible) return;
            if (_cfg.TopMost)
            {
                if (!IsTopMostStyleApplied()) RefreshTopMost(true, forceReinsert: true);
            }
            else if (IsTopMostStyleApplied())
            {
                RefreshTopMost(false);
            }
        }

        public void KeepVisible(double seconds) => _keepVisibleUntil = DateTime.Now.AddSeconds(seconds);

        public void ForceShow()
        {
            if (_isAutoHidden)
            {
                _isAutoHidden = false;
                _dockEdge = DockEdge.None;
                ClampToScreen(force: true);
            }
            KeepVisible(3.0);
        }

        public void ShowMainWindow()
        {
            ShowWindow(true);
        }

        public void HideMainWindow()
        {
            HideWindow(true);
        }

        public void ShowWindow(bool userRequested)
        {
            if (!IsVisible) Show();
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            if (userRequested)
            {
                Activate();
                _cfg.HideMainForm = false;
                _cfg.Save();
            }
            ForceShow();
            RefreshTopMost(_cfg.TopMost, forceReinsert: true);
            ApplyWindowState();
        }

        public void HideWindow(bool saveConfig)
        {
            Hide();
            if (saveConfig)
            {
                _cfg.HideMainForm = true;
                _cfg.Save();
            }
            _isAutoHidden = false;
            _dockEdge = DockEdge.None;
        }

        public void RestorePosition()
        {
            if (_hwnd == IntPtr.Zero) return;
            NativeMethods.RECT rect = MonitorHelper.GetWindowRect(_hwnd);
            int width = Math.Max(1, rect.Width);
            int height = Math.Max(1, rect.Height);

            var savedMonitor = MonitorHelper.FindByDeviceName(_cfg.ScreenDevice);
            if (savedMonitor != null)
            {
                var area = savedMonitor.WorkArea;
                int x = _cfg.Position.X;
                int y = _cfg.Position.Y;
                SetSafeLocation(area, ref x, ref y, width, height);
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else
            {
                var monitor = MonitorHelper.PrimaryMonitor();
                var area = monitor.WorkArea;
                int x = _cfg.Position.X;
                int y = _cfg.Position.Y;
                if (x < 0)
                {
                    x = area.Right - width - 50;
                    y = area.Top + (area.Height - height) / 2;
                }
                SetSafeLocation(area, ref x, ref y, width, height);
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }

            _isAutoHidden = false;
            _dockEdge = DockEdge.None;
            KeepVisible(0.5);
        }

        public void ClampToScreen(bool force = false)
        {
            if (_hwnd == IntPtr.Zero) return;
            if (!_cfg.ClampToScreen && !force) return;
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            int width = Math.Max(1, rect.Width);
            int height = Math.Max(1, rect.Height);
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            var area = monitor.WorkArea;
            int x = rect.Left;
            int y = rect.Top;
            SetSafeLocation(area, ref x, ref y, width, height);
            if (x != rect.Left || y != rect.Top)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        private static void SetSafeLocation(NativeMethods.RECT area, ref int x, ref int y, int width, int height)
        {
            if (x < area.Left) x = area.Left;
            if (y < area.Top) y = area.Top;
            if (x + width > area.Right) x = area.Right - width;
            if (y + height > area.Bottom) y = area.Bottom - height;
        }

        public void SavePosition()
        {
            if (_hwnd == IntPtr.Zero) return;
            ClampToScreen(force: false);
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            _cfg.ScreenDevice = monitor.DeviceName;
            _cfg.Position = new System.Drawing.Point(rect.Left, rect.Top);
            _cfg.Save();
        }

        public void EnsureVisibleAndSavePosition()
        {
            ClampToScreen(force: true);
            SavePosition();
        }

        private void CheckAutoHide()
        {
            if (_cfg == null || !_cfg.AutoHide) return;
            if (!IsVisible || _isDragging || _isResizing) return;
            if (_app.IsMenuOpen) return;
            if (DateTime.Now < _keepVisibleUntil) return;
            if (_hwnd == IntPtr.Zero) return;

            var rect = MonitorHelper.GetWindowRect(_hwnd);
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            var area = monitor.WorkArea;
            var cursor = MonitorHelper.GetCursorPosition();

            const int hideThreshold = 10;
            const int hideWidth = 4;

            bool nearLeft = rect.Left <= area.Left + hideThreshold;
            bool nearRight = area.Right - rect.Right <= hideThreshold;
            bool nearTop = rect.Top <= area.Top + hideThreshold;
            bool shouldHide = nearLeft || nearRight || nearTop;
            bool cursorInside = cursor.X >= rect.Left && cursor.X < rect.Right && cursor.Y >= rect.Top && cursor.Y < rect.Bottom;

            if (!_isAutoHidden && shouldHide && !cursorInside)
            {
                if (nearRight)
                {
                    SetWindowPos(_hwnd, IntPtr.Zero, area.Right - hideWidth, rect.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                    _dockEdge = DockEdge.Right;
                }
                else if (nearLeft)
                {
                    SetWindowPos(_hwnd, IntPtr.Zero, area.Left - (rect.Width - hideWidth), rect.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                    _dockEdge = DockEdge.Left;
                }
                else if (nearTop)
                {
                    SetWindowPos(_hwnd, IntPtr.Zero, rect.Left, area.Top - (rect.Height - hideWidth), 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                    _dockEdge = DockEdge.Top;
                }
                _isAutoHidden = true;
                return;
            }

            if (_isAutoHidden)
            {
                const int hoverBand = 30;
                rect = MonitorHelper.GetWindowRect(_hwnd);
                bool onPanel = false;
                if (_dockEdge == DockEdge.Right)
                    onPanel = cursor.X >= area.Right - hideWidth && cursor.Y >= rect.Top && cursor.Y <= rect.Top + rect.Height;
                else if (_dockEdge == DockEdge.Left)
                    onPanel = cursor.X <= area.Left + hideWidth && cursor.Y >= rect.Top && cursor.Y <= rect.Top + rect.Height;
                else if (_dockEdge == DockEdge.Top)
                    onPanel = cursor.Y <= area.Top + hideWidth && cursor.X >= rect.Left && cursor.X <= rect.Left + rect.Width;

                if (onPanel)
                {
                    if (_dockEdge == DockEdge.Right && cursor.X >= area.Right - hoverBand)
                    {
                        SetWindowPos(_hwnd, IntPtr.Zero, area.Right - rect.Width, rect.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                        _isAutoHidden = false;
                        _dockEdge = DockEdge.None;
                    }
                    else if (_dockEdge == DockEdge.Left && cursor.X <= area.Left + hoverBand)
                    {
                        SetWindowPos(_hwnd, IntPtr.Zero, area.Left, rect.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                        _isAutoHidden = false;
                        _dockEdge = DockEdge.None;
                    }
                    else if (_dockEdge == DockEdge.Top && cursor.Y <= area.Top + hoverBand)
                    {
                        SetWindowPos(_hwnd, IntPtr.Zero, rect.Left, area.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                        _isAutoHidden = false;
                        _dockEdge = DockEdge.None;
                    }
                }
            }
        }

        private bool IsOnResizeEdge(Point p)
        {
            double edge = Math.Max(6, 8 * _panel.Style.Scale);
            return p.X >= ActualWidth - edge;
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_cfg == null) return;
            if (e.ClickCount == 2)
            {
                _app.HandleMainDoubleClick();
                e.Handled = true;
                return;
            }

            var pos = e.GetPosition(this);
            _mouseLeftDown = true;
            _panel.SetDragging(true);

            if (IsOnResizeEdge(pos) && !_panel.IsLayoutHorizontal)
            {
                _isResizing = true;
                _resizeStartCursorX = MonitorHelper.GetCursorPosition().X;
                _resizeStartWidthDip = ActualWidth;
                CaptureMouse();
                e.Handled = true;
                return;
            }
            if (IsOnResizeEdge(pos))
            {
                // Horizontal mode also supports resizing from the right edge.
                _isResizing = true;
                _resizeStartCursorX = MonitorHelper.GetCursorPosition().X;
                _resizeStartWidthDip = ActualWidth;
                CaptureMouse();
                e.Handled = true;
                return;
            }

            _isDragging = true;
            _movedDuringDrag = false;
            _dragStartCursor = MonitorHelper.GetCursorPosition();
            _dragStartRect = MonitorHelper.GetWindowRect(_hwnd);
            CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_cfg == null) return;
            var pos = e.GetPosition(this);
            if (!_mouseLeftDown)
            {
                Cursor = IsOnResizeEdge(pos) ? Cursors.SizeWE : Cursors.Arrow;
                return;
            }

            if (_isResizing)
            {
                var cur = MonitorHelper.GetCursorPosition();
                double dpi = DpiScale;
                double deltaDip = (cur.X - _resizeStartCursorX) / dpi;
                double newWidthDip = Math.Max(80, _resizeStartWidthDip + deltaDip);
                var monitor = MonitorHelper.GetMonitorFromWindow(_hwnd);
                double maxWidthDip = monitor.WorkArea.Width / dpi;
                if (newWidthDip > maxWidthDip) newWidthDip = maxWidthDip;
                _panel.SetUserWidthDip(newWidthDip);
                return;
            }

            if (_isDragging)
            {
                var cur = MonitorHelper.GetCursorPosition();
                int dx = cur.X - _dragStartCursor.X;
                int dy = cur.Y - _dragStartCursor.Y;
                if (!_movedDuringDrag && Math.Abs(dx) + Math.Abs(dy) < 2) return;
                _movedDuringDrag = true;
                SetWindowPos(_hwnd, IntPtr.Zero, _dragStartRect.Left + dx, _dragStartRect.Top + dy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_mouseLeftDown) return;
            _mouseLeftDown = false;
            ReleaseMouseCapture();

            if (_isResizing)
            {
                _isResizing = false;
                Cursor = Cursors.Arrow;
                _panel.SetDragging(false);
                _cfg.Save();
                ClampToScreen();
                SavePosition();
                return;
            }

            bool moved = _movedDuringDrag;
            _isDragging = false;
            _movedDuringDrag = false;
            _panel.SetDragging(false);
            if (moved)
            {
                ClampToScreen();
                SavePosition();
            }
        }

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_cfg == null) return;
            var pos = e.GetPosition(this);
            var hit = _panel.HitTest(pos);
            _app.ShowContextMenu(hit, isTaskbar: false);
            e.Handled = true;
        }

        private void OnMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_isDragging && !_isResizing) Cursor = Cursors.Arrow;
        }

        protected override void OnClosed(EventArgs e)
        {
            _autoHideTimer.Stop();
            _topMostTimer.Stop();
            base.OnClosed(e);
        }
    }
}

