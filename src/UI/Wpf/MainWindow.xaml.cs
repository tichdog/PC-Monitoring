using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Cursors = System.Windows.Input.Cursors;

namespace PCMonitoring
{
    public partial class MainWindow : Window
    {
        private enum DockEdge { None, Left, Right, Top }

        [Flags]
        private enum ResizeEdges { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

        private Settings _cfg = null!;
        private PanelController _panel = null!;
        private AppController _app = null!;
        private IntPtr _hwnd;
        private int _wmTaskbarCreated;

        private readonly DispatcherTimer _autoHideTimer;
        private readonly DispatcherTimer _topMostTimer;

        private bool _allowClose;
        private bool _mouseLeftDown;
        private bool _isResizing;
        private ResizeEdges _resizeEdges = ResizeEdges.None;
        private bool _isDragging;
        private bool _movedDuringDrag;
        private NativeMethods.POINT _resizeStartCursor;
        private NativeMethods.RECT _resizeStartRect;
        private double _resizeStartWidthDip;
        private double _resizeStartHeightDip;
        private NativeMethods.POINT _dragStartCursor;
        private NativeMethods.RECT _dragStartRect;

        private DateTime _keepVisibleUntil = DateTime.MinValue;
        private bool _isAutoHidden;
        private DockEdge _dockEdge = DockEdge.None;
        private NativeMethods.RECT _autoHideArea;
        private bool _fadeInStarted;
        private Brush? _panelBackgroundBrush;
        private Color _panelBackgroundColor;
        private ResolvedSkin? _panelBackgroundSkin;
        private bool _panelBackgroundHorizontal;

        public event Action? TaskbarCreated;
        public event Action? DisplayChanged;

        public IntPtr Handle => _hwnd;
        public bool IsAutoHidden => _isAutoHidden;

        public MainWindow()
        {
            InitializeComponent();

            _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _autoHideTimer.Tick += (_, __) => CheckAutoHide();

            _topMostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _topMostTimer.Tick += (_, __) => TopMostTick();

            SourceInitialized += OnSourceInitialized;
            PreviewMouseLeftButtonDown += OnMouseLeftButtonDown;
            PreviewMouseMove += OnMouseMove;
            PreviewMouseLeftButtonUp += OnMouseLeftButtonUp;
            PreviewMouseRightButtonUp += OnMouseRightButtonUp;
            MouseLeave += OnMouseLeave;
            LostMouseCapture += OnLostMouseCapture;
            SkinManager.SkinChanged += () => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_panel != null) OnPanelUpdated();
            }));
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_mouseLeftDown) return;
            _mouseLeftDown = false;
            bool wasResizing = _isResizing;
            _isResizing = false;
            _isDragging = false;
            _resizeEdges = ResizeEdges.None;
            _movedDuringDrag = false;
            _panel?.SetDragging(false);
            Cursor = Cursors.Arrow;
            if (wasResizing && _cfg != null)
            {
                _cfg.Save();
                ClampToScreen();
                SavePosition();
            }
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
            var activeSkin = SkinManager.Current;
            if (_panelBackgroundBrush == null || !ReferenceEquals(_panelBackgroundSkin, activeSkin) ||
                _panelBackgroundColor != snap.Style.Background || _panelBackgroundHorizontal != snap.IsHorizontal)
            {
                _panelBackgroundSkin = activeSkin;
                _panelBackgroundColor = snap.Style.Background;
                _panelBackgroundHorizontal = snap.IsHorizontal;
                _panelBackgroundBrush = snap.IsHorizontal && activeSkin.Bevel && activeSkin.Config.PanelPattern != "none"
                    ? SkinManager.GetSurfaceBrush(activeSkin.Config.PanelPattern, snap.Style.Background, activeSkin.Config.PatternOpacity, activeSkin.Config.PatternPixelSize)
                    : SkinManager.CreatePanelBackgroundBrush(snap.Style.Background);
            }
            RootBorder.Background = _panelBackgroundBrush;
            ResizeGrip.Foreground = ThemeWpf.GetBrush(snap.Style.TextGroup);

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
                // Re-assert periodically so games and other topmost windows do not cover the panel.
                RefreshTopMost(true, forceReinsert: true);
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

        public void AllowClose() => _allowClose = true;

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            HideMainWindow();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Closing the panel window (Alt+F4 / close button) only hides the panel;
            // the app, tray icon and other monitor windows keep running.
            if (!_allowClose && _cfg != null)
            {
                e.Cancel = true;
                HideWindow(true);
            }
            base.OnClosing(e);
        }

        public void HideWindow(bool saveConfig)
        {
            Hide();
            CloseButton.Visibility = Visibility.Collapsed;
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
            _cfg.Position = new AppPoint(rect.Left, rect.Top);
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

            if (_isAutoHidden)
            {
                const int hoverBand = 36;
                bool nearEdge = _dockEdge switch
                {
                    DockEdge.Right => cursor.X >= area.Right - hoverBand,
                    DockEdge.Left => cursor.X <= area.Left + hoverBand,
                    DockEdge.Top => cursor.Y <= area.Top + hoverBand,
                    _ => false
                };
                bool inSpan = _dockEdge switch
                {
                    DockEdge.Right or DockEdge.Left => cursor.Y >= rect.Top && cursor.Y <= rect.Top + rect.Height,
                    DockEdge.Top => cursor.X >= rect.Left && cursor.X <= rect.Left + rect.Width,
                    _ => false
                };
                if (nearEdge && inSpan)
                {
                    var restoreArea = _autoHideArea;
                    int x = _dockEdge switch
                    {
                        DockEdge.Right => restoreArea.Right - rect.Width,
                        DockEdge.Left => restoreArea.Left,
                        _ => rect.Left
                    };
                    int y = _dockEdge == DockEdge.Top ? restoreArea.Top : rect.Top;
                    SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                    _isAutoHidden = false;
                    _dockEdge = DockEdge.None;
                    KeepVisible(3.0);
                }
                return;
            }

            // Oversized windows (e.g. a very long horizontal bar) cannot be auto-hidden safely.
            if (rect.Width > area.Width - 20 || rect.Height > area.Height - 20) return;

            bool nearLeft = Math.Abs(rect.Left - area.Left) <= hideThreshold;
            bool nearRight = Math.Abs(area.Right - rect.Right) <= hideThreshold;
            bool nearTop = Math.Abs(rect.Top - area.Top) <= hideThreshold;
            bool shouldHide = nearLeft || nearRight || nearTop;
            bool cursorInside = cursor.X >= rect.Left && cursor.X < rect.Right && cursor.Y >= rect.Top && cursor.Y < rect.Bottom;

            if (shouldHide && !cursorInside)
            {
                _autoHideArea = area;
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
            }
        }

        private ResizeEdges HitTestResizeEdges(Point p)
        {
            double edge = Math.Max(7, 9 * (_panel.Style?.Scale ?? 1.0));
            var result = ResizeEdges.None;
            if (p.X <= edge) result |= ResizeEdges.Left;
            else if (p.X >= ActualWidth - edge) result |= ResizeEdges.Right;
            if (p.Y <= edge) result |= ResizeEdges.Top;
            else if (p.Y >= ActualHeight - edge) result |= ResizeEdges.Bottom;
            return result;
        }

        private static Cursor CursorForEdges(ResizeEdges edges)
        {
            return edges switch
            {
                ResizeEdges.Left or ResizeEdges.Right => Cursors.SizeWE,
                ResizeEdges.Top or ResizeEdges.Bottom => Cursors.SizeNS,
                ResizeEdges.Left | ResizeEdges.Top or ResizeEdges.Right | ResizeEdges.Bottom => Cursors.SizeNWSE,
                ResizeEdges.Right | ResizeEdges.Top or ResizeEdges.Left | ResizeEdges.Bottom => Cursors.SizeNESW,
                _ => Cursors.Arrow
            };
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_cfg == null) return;
            // Let the overlay close button receive its click instead of starting drag/resize.
            if (CloseButton.IsMouseOver) return;
            var pos = e.GetPosition(this);
            var edges = HitTestResizeEdges(pos);

            if (e.ClickCount == 2 && edges == ResizeEdges.None)
            {
                _app.HandleMainDoubleClick();
                e.Handled = true;
                return;
            }

            _mouseLeftDown = true;
            _panel.SetDragging(true);

            if (edges != ResizeEdges.None)
            {
                _isResizing = true;
                _resizeEdges = edges;
                _resizeStartCursor = MonitorHelper.GetCursorPosition();
                _resizeStartRect = MonitorHelper.GetWindowRect(_hwnd);
                _resizeStartWidthDip = ActualWidth;
                _resizeStartHeightDip = ActualHeight;
                Cursor = CursorForEdges(edges);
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
            // Reveal the close button when the pointer is in the top-right corner.
            bool nearCloseCorner = pos.X >= ActualWidth - 34 && pos.Y <= 30;
            CloseButton.Visibility = nearCloseCorner ? Visibility.Visible : Visibility.Collapsed;
            if (!_mouseLeftDown)
            {
                Cursor = CursorForEdges(HitTestResizeEdges(pos));
                return;
            }

            if (_isResizing)
            {
                ApplyResize();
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

        private void ApplyResize()
        {
            var cur = MonitorHelper.GetCursorPosition();
            double dpi = DpiScale;
            if (dpi <= 0) dpi = 1.0;
            int dxPx = cur.X - _resizeStartCursor.X;
            int dyPx = cur.Y - _resizeStartCursor.Y;
            var monitor = MonitorHelper.GetMonitorFromWindow(_hwnd);
            double maxWidthDip = monitor.WorkArea.Width / dpi;
            double maxHeightDip = monitor.WorkArea.Height / dpi;

            if ((_resizeEdges & (ResizeEdges.Left | ResizeEdges.Right)) != 0)
            {
                double deltaDip = ((_resizeEdges & ResizeEdges.Left) != 0 ? -dxPx : dxPx) / dpi;
                double newWidthDip = Math.Clamp(_resizeStartWidthDip + deltaDip, 80, Math.Max(80, maxWidthDip));
                _panel.SetUserWidthDip(newWidthDip);
            }

            if ((_resizeEdges & (ResizeEdges.Top | ResizeEdges.Bottom)) != 0)
            {
                double deltaDip = ((_resizeEdges & ResizeEdges.Top) != 0 ? -dyPx : dyPx) / dpi;
                double newHeightDip = Math.Clamp(_resizeStartHeightDip + deltaDip, 60, Math.Max(60, maxHeightDip));
                _panel.SetUserHeightDip(newHeightDip);
            }

            var snap = _panel.CurrentSnapshot;
            if (snap == null) return;
            int actualWidthPx = Math.Max(1, (int)Math.Round(snap.Width * dpi));
            int actualHeightPx = Math.Max(1, (int)Math.Round(snap.Height * dpi));
            var nowRect = MonitorHelper.GetWindowRect(_hwnd);
            int x = nowRect.Left;
            int y = nowRect.Top;
            if ((_resizeEdges & ResizeEdges.Left) != 0)
                x = _resizeStartRect.Right - actualWidthPx;
            if ((_resizeEdges & ResizeEdges.Top) != 0)
                y = _resizeStartRect.Bottom - actualHeightPx;
            if (x != nowRect.Left || y != nowRect.Top)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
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
                _resizeEdges = ResizeEdges.None;
                Cursor = Cursors.Arrow;
                _panel.SetDragging(false);
                _cfg.Save();
                ClampToScreen();
                SavePosition();
                KeepVisible(1.0);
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
                KeepVisible(1.0);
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
            CloseButton.Visibility = Visibility.Collapsed;
        }

        protected override void OnClosed(EventArgs e)
        {
            _autoHideTimer.Stop();
            _topMostTimer.Stop();
            base.OnClosed(e);
        }
    }
}

