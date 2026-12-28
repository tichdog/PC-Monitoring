using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;
using Point = System.Windows.Point;
using MessageBox = System.Windows.MessageBox;

namespace PCMonitoring
{
    /// <summary>
    /// Free-form "My monitor" window: view mode shows the widget canvas, edit mode adds the
    /// categorized palette, drag &amp; drop, selection inspector and JSON layout save/load.
    /// Placed in the upper-left corner of the primary display by default and remembers its position.
    /// </summary>
    public partial class CustomMonitorWindow : Window
    {
        private const double HeaderHeight = 38;
        private const double PaletteWidth = 276;
        private const double FrameBorder = 2;
        private const double EditMinContentHeight = 560;
        private const string PaletteDataFormat = "PCMonitoring.CustomMonitor.PaletteItem";

        [Flags]
        private enum ResizeEdges { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

        private readonly Settings _cfg;
        private readonly PanelController? _panel;
        private readonly CustomMonitorViewModel _vm;
        private readonly AppController? _app;
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _statusTimer;
        private readonly DispatcherTimer _topMostTimer;

        private IntPtr _hwnd;
        private bool _allowClose;
        private bool _hooked;
        private ContextMenu? _windowMenu;

        private Point _paletteDragStart;
        private bool _palettePressed;
        private CustomPaletteItem? _paletteDragItem;

        private bool _marqueeActive;
        private bool _marqueeAdditive;
        private bool _marqueeMoved;
        private Point _marqueeStart;
        private Rect _lastMarqueeRect;

        private bool _windowResizing;
        private ResizeEdges _windowResizeEdges = ResizeEdges.None;
        private NativeMethods.POINT _windowResizeStartCursor;
        private NativeMethods.RECT _windowResizeStartRect;
        private double _windowResizeStartCanvasWidth;
        private double _windowResizeStartCanvasHeight;
        private bool _windowResizeMoved;

        public CustomMonitorWindow(Settings cfg, PanelController? panel, AppController? app)
        {
            _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
            _panel = panel;
            _app = app;

            InitializeComponent();

            _vm = new CustomMonitorViewModel(_cfg, _panel);
            DataContext = _vm;
            WindowOpacity.Apply(this, _cfg.Opacity);

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _clockTimer.Tick += (_, __) => _vm.UpdateSpecialWidgets();

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _statusTimer.Tick += (_, __) =>
            {
                _statusTimer.Stop();
                _vm.StatusMessage = "";
            };

            _topMostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _topMostTimer.Tick += (_, __) => EnsureTopMost();

            SourceInitialized += OnSourceInitialized;
            Closing += OnClosing;
            Closed += OnClosed;
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseLeftButtonDown += OnWindowPreviewMouseDown;
            PreviewMouseMove += OnWindowPreviewMouseMove;
            PreviewMouseLeftButtonUp += OnWindowPreviewMouseUp;
            PreviewMouseRightButtonUp += OnWindowPreviewMouseRightButtonUp;
            LostMouseCapture += OnWindowLostMouseCapture;
            SizeChanged += (_, __) => UpdateHeaderResponsiveLayout();
            RootContent.SizeChanged += (_, __) => UpdateRootClip();
            _vm.CanvasSizeChanged += OnCanvasSizeChanged;

            if (_panel != null)
            {
                _panel.AfterTick += OnPanelAfterTick;
                _hooked = true;
            }

            Topmost = _cfg.TopMost;
            _vm.RefreshTheme();
            ApplyHeaderVisibility();
            ApplyWindowBackground();
            UpdateHeaderResponsiveLayout();
        }

        internal Canvas WidgetCanvas => DesignCanvas;

        public bool IsEditMode => _vm.IsEditMode;

        public void Open(bool editMode)
        {
            bool wasVisible = IsVisible;
            if (!wasVisible) _vm.SetEditMode(editMode);
            else if (editMode) _vm.SetEditMode(true);
            ApplyHeaderVisibility();
            ApplyWindowBackground();
            WindowOpacity.Apply(this, _cfg.Opacity);

            UpdateWindowSize();

            if (!wasVisible)
            {
                Show();
                UpdateLayout();
                UpdateHeaderResponsiveLayout();
                ApplyInitialPosition();
                _clockTimer.Start();
                _topMostTimer.Start();
                _vm.UpdateMetrics();
                _vm.UpdateSpecialWidgets();
                RefreshAppearance();
                EnsureTopMost();
            }
            else
            {
                UpdateLayout();
                if (_vm.IsEditMode) EnsureOnScreen();
                Activate();
            }
            Topmost = _cfg.TopMost;
        }

        public void ForceClose()
        {
            _allowClose = true;
            _clockTimer.Stop();
            _statusTimer.Stop();
            _topMostTimer.Stop();
            Close();
        }

        /// <summary>
        /// Periodically re-inserts the overlay at the top of the topmost z-order so borderless games
        /// and other topmost windows do not cover it. (Exclusive fullscreen is controlled by the game.)
        /// </summary>
        private void EnsureTopMost()
        {
            if (!IsVisible || !_cfg.TopMost) return;
            EnsureHandle();
            if (_hwnd == IntPtr.Zero) return;
            try
            {
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
            catch { }
        }

        // -----------------------------------------------------------------
        // Placement
        // -----------------------------------------------------------------
        private double DpiScale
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
                return 1.0;
            }
        }

        private void EnsureHandle()
        {
            if (_hwnd != IntPtr.Zero) return;
            _hwnd = new WindowInteropHelper(this).EnsureHandle();
        }

        private void GetWindowPixelSize(out int width, out int height)
        {
            if (_hwnd != IntPtr.Zero)
            {
                var rect = MonitorHelper.GetWindowRect(_hwnd);
                if (rect.Width > 1 && rect.Height > 1)
                {
                    width = rect.Width;
                    height = rect.Height;
                    return;
                }
            }
            double dpi = DpiScale;
            width = Math.Max(1, (int)Math.Ceiling(Width * dpi));
            height = Math.Max(1, (int)Math.Ceiling(Height * dpi));
        }

        private void MoveWindowNative(int x, int y)
        {
            EnsureHandle();
            if (_hwnd == IntPtr.Zero) return;
            SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }

        private static void ClampToArea(NativeMethods.RECT area, ref int x, ref int y, int width, int height)
        {
            if (x < area.Left) x = area.Left;
            if (y < area.Top) y = area.Top;
            if (x + width > area.Right) x = area.Right - width;
            if (y + height > area.Bottom) y = area.Bottom - height;
            if (x < area.Left) x = area.Left;
            if (y < area.Top) y = area.Top;
        }

        private void ApplyInitialPosition()
        {
            EnsureHandle();
            var cm = _cfg.CustomMonitor;
            GetWindowPixelSize(out int width, out int height);

            if (cm.Position.X >= 0 && cm.Position.Y >= 0)
            {
                var monitor = (!string.IsNullOrEmpty(cm.ScreenDevice) ? MonitorHelper.FindByDeviceName(cm.ScreenDevice) : null)
                              ?? MonitorHelper.GetMonitorFromPoint(new NativeMethods.POINT { X = cm.Position.X + 10, Y = cm.Position.Y + 10 });
                int x = cm.Position.X;
                int y = cm.Position.Y;
                ClampToArea(monitor.WorkArea, ref x, ref y, width, height);
                MoveWindowNative(x, y);
                return;
            }

            // Default location: upper-left corner of the primary display work area.
            var primary = MonitorHelper.PrimaryMonitor();
            int margin = (int)Math.Round(16 * DpiScale);
            int dx = primary.WorkArea.Left + margin;
            int dy = primary.WorkArea.Top + margin;
            ClampToArea(primary.WorkArea, ref dx, ref dy, width, height);
            MoveWindowNative(dx, dy);
        }

        private void SaveWindowPosition()
        {
            if (_hwnd == IntPtr.Zero) return;
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            if (rect.Width <= 1 || rect.Height <= 1) return;
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            SaveWindowPosition(monitor.DeviceName, rect.Left, rect.Top);
        }

        private void SaveWindowPosition(string deviceName, int x, int y)
        {
            var cm = _cfg.CustomMonitor;
            cm.ScreenDevice = deviceName ?? "";
            cm.Position = new AppPoint(x, y);
            _cfg.Save();
        }

        public void EnsureOnScreen()
        {
            if (!IsVisible) return;
            EnsureHandle();
            if (_hwnd == IntPtr.Zero) return;
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            if (rect.Width <= 1 || rect.Height <= 1) return;
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            int x = rect.Left;
            int y = rect.Top;
            ClampToArea(monitor.WorkArea, ref x, ref y, rect.Width, rect.Height);
            if (x != rect.Left || y != rect.Top) MoveWindowNative(x, y);
        }

        private void MoveToPreset(string preset)
        {
            EnsureHandle();
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            int width = Math.Max(1, rect.Width);
            int height = Math.Max(1, rect.Height);
            var monitor = MonitorHelper.GetMonitorFromRect(rect);
            var area = monitor.WorkArea;
            int margin = (int)Math.Round(16 * DpiScale);

            int x = area.Left + margin;
            int y = area.Top + margin;
            switch (preset)
            {
                case "tr":
                    x = area.Right - width - margin;
                    y = area.Top + margin;
                    break;
                case "bl":
                    x = area.Left + margin;
                    y = area.Bottom - height - margin;
                    break;
                case "br":
                    x = area.Right - width - margin;
                    y = area.Bottom - height - margin;
                    break;
                case "center":
                    x = area.Left + (area.Width - width) / 2;
                    y = area.Top + (area.Height - height) / 2;
                    break;
            }
            ClampToArea(area, ref x, ref y, width, height);
            MoveWindowNative(x, y);
            SaveWindowPosition(monitor.DeviceName, x, y);
        }

        private void MoveToMonitor(MonitorInfoData monitor)
        {
            EnsureHandle();
            var rect = MonitorHelper.GetWindowRect(_hwnd);
            int width = Math.Max(1, rect.Width);
            int height = Math.Max(1, rect.Height);
            int margin = (int)Math.Round(16 * DpiScale);
            int x = monitor.WorkArea.Left + margin;
            int y = monitor.WorkArea.Top + margin;
            ClampToArea(monitor.WorkArea, ref x, ref y, width, height);
            MoveWindowNative(x, y);
            SaveWindowPosition(monitor.DeviceName, x, y);
        }

        // -----------------------------------------------------------------
        // Sizing / appearance / lifecycle
        // -----------------------------------------------------------------
        private double EffectiveHeaderHeight => (_vm.IsEditMode || _cfg.CustomMonitor.ShowHeader) ? HeaderHeight : 0;

        private void ApplyHeaderVisibility()
        {
            bool show = _vm.IsEditMode || _cfg.CustomMonitor.ShowHeader;
            HeaderBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            HeaderRow.Height = new GridLength(show ? HeaderHeight : 0);
            UpdateHeaderResponsiveLayout();
        }

        /// <summary>
        /// Adapts header chrome for narrow windows (e.g. when the canvas is cropped tightly to widgets):
        /// hides title/badge and shrinks view buttons so they still fit.
        /// </summary>
        private void UpdateHeaderResponsiveLayout()
        {
            if (HeaderBar == null) return;

            double width = ActualWidth;
            if (double.IsNaN(width) || width <= 0)
                width = double.IsNaN(Width) ? 0 : Width;

            bool edit = _vm.IsEditMode;
            bool showChromeLabels = edit ? width >= 700 : width >= 340;
            bool showEditBadge = edit && width >= 820;
            bool showStatus = edit ? width >= 820 : width >= 340;

            HeaderDot.Visibility = showChromeLabels ? Visibility.Visible : Visibility.Collapsed;
            HeaderTitle.Visibility = showChromeLabels ? Visibility.Visible : Visibility.Collapsed;
            HeaderBadge.Visibility = showEditBadge ? Visibility.Visible : Visibility.Collapsed;
            HeaderStatusText.Visibility = showStatus ? Visibility.Visible : Visibility.Collapsed;
            HeaderCenter.Visibility = (showChromeLabels || showEditBadge || showStatus) ? Visibility.Visible : Visibility.Collapsed;

            bool compactButtons = !edit && width < 340;
            ConfigureButton.Content = compactButtons ? "✎" : LanguageManager.T("CustomMonitor.Configure");
            ConfigureButton.ToolTip = LanguageManager.T("CustomMonitor.Configure");
            ConfigureButton.MinWidth = compactButtons ? 26 : 0;
            ConfigureButton.Padding = compactButtons ? new Thickness(6, 4, 6, 4) : new Thickness(12, 4, 12, 4);
            ConfigureButton.Margin = compactButtons ? new Thickness(4, 0, 0, 0) : new Thickness(6, 0, 0, 0);
            OptionsButton.MinWidth = compactButtons ? 26 : 0;
            OptionsButton.Padding = compactButtons ? new Thickness(7, 4, 7, 4) : new Thickness(10, 4, 10, 4);
            OptionsButton.Margin = compactButtons ? new Thickness(4, 0, 0, 0) : new Thickness(6, 0, 0, 0);
            CloseButton.MinWidth = compactButtons ? 26 : 0;
            CloseButton.Padding = compactButtons ? new Thickness(7, 4, 7, 4) : new Thickness(10, 4, 10, 4);
            CloseButton.Margin = compactButtons ? new Thickness(4, 0, 0, 0) : new Thickness(6, 0, 0, 0);
        }

        /// <summary>
        /// In view mode with the window background option disabled, the window frame/canvas background
        /// becomes fully transparent so widgets float directly on the desktop. Editor stays opaque.
        /// </summary>
        private void ApplyWindowBackground()
        {
            bool transparent = !_vm.IsEditMode && !_cfg.CustomMonitor.ShowWindowBackground;
            _vm.SetCanvasBackgroundVisible(!transparent);
            if (transparent)
            {
                RootBorder.Background = Brushes.Transparent;
                RootBorder.BorderBrush = Brushes.Transparent;
            }
            else
            {
                RootBorder.SetResourceReference(Border.BackgroundProperty, "AppBackgroundBrush");
                RootBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushLight");
            }
        }

        private void SetShowWindowBackground(bool show)
        {
            if (_cfg.CustomMonitor.ShowWindowBackground == show) return;
            _cfg.CustomMonitor.ShowWindowBackground = show;
            ApplyWindowBackground();
            if (IsVisible) SaveWindowPosition();
            else _cfg.Save();
        }

        private void SetOpacity(double opacity)
        {
            _cfg.Opacity = WindowOpacity.Normalize(opacity);
            _cfg.Save();
            if (_app != null) _app.ApplyWindowAttributes();
            else WindowOpacity.Apply(this, _cfg.Opacity);
        }

        private void SetShowHeader(bool show)
        {
            if (_cfg.CustomMonitor.ShowHeader == show) return;
            _cfg.CustomMonitor.ShowHeader = show;
            ApplyHeaderVisibility();
            UpdateWindowSize();
            UpdateLayout();
            if (IsVisible)
            {
                EnsureOnScreen();
                SaveWindowPosition();
            }
            else
            {
                _cfg.Save();
            }
        }

        private void UpdateWindowSize()
        {
            double canvasW = _vm.Layout.Width;
            double canvasH = _vm.Layout.Height;
            if (_vm.IsEditMode)
            {
                double workW = SystemParameters.WorkArea.Width;
                double workH = SystemParameters.WorkArea.Height;
                double maxCanvasViewport = Math.Max(360, workW - PaletteWidth - 80);
                double viewportW = Math.Max(Math.Min(canvasW, maxCanvasViewport), Math.Min(150, maxCanvasViewport));
                double maxContentH = Math.Max(420, workH - HeaderHeight - 60);
                double contentH = Math.Min(Math.Max(canvasH, EditMinContentHeight), maxContentH);

                double w = PaletteWidth + viewportW + FrameBorder;
                double h = HeaderHeight + contentH + FrameBorder;
                if (double.IsNaN(Width) || Math.Abs(Width - w) > 0.1) Width = w;
                if (double.IsNaN(Height) || Math.Abs(Height - h) > 0.1) Height = h;
            }
            else
            {
                double w = canvasW + FrameBorder;
                double h = EffectiveHeaderHeight + canvasH + FrameBorder;
                if (double.IsNaN(Width) || Math.Abs(Width - w) > 0.1) Width = w;
                if (double.IsNaN(Height) || Math.Abs(Height - h) > 0.1) Height = h;
            }
        }

        public void SetEditMode(bool edit)
        {
            if (_vm.IsEditMode == edit) return;
            if (_windowResizing) FinishWindowResize();
            if (_vm.IsEditMode && !edit) _vm.FitCanvasToContent();
            _vm.SetEditMode(edit);
            if (edit) Cursor = Cursors.Arrow;
            ApplyHeaderVisibility();
            ApplyWindowBackground();
            UpdateWindowSize();
            UpdateLayout();
            UpdateHeaderResponsiveLayout();
            if (IsVisible) EnsureOnScreen();
            Activate();
        }

        /// <summary>Trims unused canvas space around widgets and resizes the window to match.</summary>
        public void FitCanvasToContent()
        {
            if (!_vm.FitCanvasToContent()) return;
            UpdateWindowSize();
            UpdateLayout();
            UpdateHeaderResponsiveLayout();
            if (IsVisible) EnsureOnScreen();
        }

        // -----------------------------------------------------------------
        // View-mode window resizing (edges and corners resize the canvas)
        // -----------------------------------------------------------------
        private ResizeEdges HitTestResizeEdges(Point p)
        {
            if (_vm.IsEditMode) return ResizeEdges.None;
            const double edge = 7.0;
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

        private void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_vm.IsEditMode || e.ChangedButton != MouseButton.Left) return;
            var edges = HitTestResizeEdges(e.GetPosition(this));
            if (edges == ResizeEdges.None)
            {
                // View mode: dragging anywhere on the monitor moves the window (header may be hidden).
                if (FindButtonBase(e.OriginalSource as DependencyObject) != null) return;
                e.Handled = true;
                try { DragMove(); } catch { }
                EnsureOnScreen();
                SaveWindowPosition();
                return;
            }

            EnsureHandle();
            if (_hwnd == IntPtr.Zero) return;

            _windowResizing = true;
            _windowResizeEdges = edges;
            _windowResizeMoved = false;
            _windowResizeStartCursor = MonitorHelper.GetCursorPosition();
            _windowResizeStartRect = MonitorHelper.GetWindowRect(_hwnd);
            _windowResizeStartCanvasWidth = _vm.Layout.Width;
            _windowResizeStartCanvasHeight = _vm.Layout.Height;
            Cursor = CursorForEdges(edges);
            CaptureMouse();
            e.Handled = true;
        }

        private void OnWindowPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            // Keep the native context menu for text editing fields.
            if (FindTextBoxBase(e.OriginalSource as DependencyObject) != null) return;
            e.Handled = true;
            ShowOptionsMenu(null);
        }

        private static TextBoxBase? FindTextBoxBase(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is TextBoxBase textBox) return textBox;
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return null;
        }

        private void OnWindowPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_windowResizing)
            {
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    FinishWindowResize();
                    return;
                }
                ApplyWindowResize();
                return;
            }

            if (_vm.IsEditMode) return;
            if (_mouseCapturedByHeader()) return;
            Cursor = CursorForEdges(HitTestResizeEdges(e.GetPosition(this)));
        }

        private bool _mouseCapturedByHeader()
        {
            // While the header drag loop (DragMove) runs, don't override its cursor with edge cursors.
            return Mouse.Captured != null && Mouse.Captured != this;
        }

        private void OnWindowPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_windowResizing) return;
            FinishWindowResize();
            e.Handled = true;
        }

        private void OnWindowLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_windowResizing) FinishWindowResize(releaseCapture: false);
        }

        private void GetMaxCanvasForCurrentMonitor(out double maxWidth, out double maxHeight)
        {
            EnsureHandle();
            MonitorInfoData monitor;
            if (_hwnd != IntPtr.Zero)
            {
                var rect = MonitorHelper.GetWindowRect(_hwnd);
                monitor = rect.Width > 1 ? MonitorHelper.GetMonitorFromRect(rect) : MonitorHelper.PrimaryMonitor();
            }
            else
            {
                monitor = MonitorHelper.PrimaryMonitor();
            }
            double dpi = DpiScale;
            if (dpi <= 0) dpi = 1.0;
            double areaW = monitor.WorkArea.Width / dpi;
            double areaH = monitor.WorkArea.Height / dpi;

            maxWidth = Math.Min(CustomMonitorLayoutStore.MaxCanvasWidth,
                Math.Max(CustomMonitorLayoutStore.MinCanvasWidth, Math.Floor(areaW - FrameBorder)));
            maxHeight = Math.Min(CustomMonitorLayoutStore.MaxCanvasHeight,
                Math.Max(CustomMonitorLayoutStore.MinCanvasHeight, Math.Floor(areaH - EffectiveHeaderHeight - FrameBorder)));
        }

        private void ApplyWindowResize()
        {
            if (_hwnd == IntPtr.Zero) return;

            var cur = MonitorHelper.GetCursorPosition();
            double dpi = DpiScale;
            if (dpi <= 0) dpi = 1.0;
            int dxPx = cur.X - _windowResizeStartCursor.X;
            int dyPx = cur.Y - _windowResizeStartCursor.Y;

            bool left = (_windowResizeEdges & ResizeEdges.Left) != 0;
            bool right = (_windowResizeEdges & ResizeEdges.Right) != 0;
            bool top = (_windowResizeEdges & ResizeEdges.Top) != 0;
            bool bottom = (_windowResizeEdges & ResizeEdges.Bottom) != 0;

            double newCanvasW = _windowResizeStartCanvasWidth;
            double newCanvasH = _windowResizeStartCanvasHeight;
            if (left) newCanvasW = _windowResizeStartCanvasWidth - dxPx / dpi;
            else if (right) newCanvasW = _windowResizeStartCanvasWidth + dxPx / dpi;
            if (top) newCanvasH = _windowResizeStartCanvasHeight - dyPx / dpi;
            else if (bottom) newCanvasH = _windowResizeStartCanvasHeight + dyPx / dpi;

            double minCanvasW = CustomMonitorLayoutStore.MinCanvasWidth;
            double minCanvasH = CustomMonitorLayoutStore.MinCanvasHeight;
            if (_vm.TryGetContentBounds(out double contentRight, out double contentBottom))
            {
                // Never shrink the canvas below the placed widgets: otherwise they get clamped/squeezed
                // and do not return to their original layout when the window is enlarged again.
                minCanvasW = Math.Max(minCanvasW, contentRight);
                minCanvasH = Math.Max(minCanvasH, contentBottom);
            }
            GetMaxCanvasForCurrentMonitor(out double monitorMaxW, out double monitorMaxH);
            double loW = Math.Min(minCanvasW, monitorMaxW);
            double loH = Math.Min(minCanvasH, monitorMaxH);
            newCanvasW = Math.Clamp(newCanvasW, loW, monitorMaxW);
            newCanvasH = Math.Clamp(newCanvasH, loH, monitorMaxH);

            int iw = (int)Math.Round(newCanvasW);
            int ih = (int)Math.Round(newCanvasH);
            _windowResizeMoved = true;
            _vm.SetCanvasSizeLive(iw, ih);
            UpdateWindowSize();
            UpdateLayout();

            int expectedW = (int)Math.Round((_vm.Layout.Width + FrameBorder) * dpi);
            int expectedH = (int)Math.Round((EffectiveHeaderHeight + _vm.Layout.Height + FrameBorder) * dpi);
            var nowRect = MonitorHelper.GetWindowRect(_hwnd);
            int x = nowRect.Left;
            int y = nowRect.Top;
            if (left) x = _windowResizeStartRect.Right - expectedW;
            if (top) y = _windowResizeStartRect.Bottom - expectedH;

            if (left || top)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, expectedW, expectedH, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else if (x != nowRect.Left || y != nowRect.Top)
            {
                SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        private void FinishWindowResize(bool releaseCapture = true)
        {
            if (!_windowResizing) return;
            _windowResizing = false;
            _windowResizeEdges = ResizeEdges.None;
            if (releaseCapture && IsMouseCaptured) ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            if (!_windowResizeMoved) return;
            _windowResizeMoved = false;
            UpdateWindowSize();
            UpdateLayout();
            EnsureOnScreen();
            SaveWindowPosition();
        }

        public void ApplySizePreset(int width, int height)
        {
            GetMaxCanvasForCurrentMonitor(out double maxW, out double maxH);
            _vm.ApplySizePresetLayout(width, height, (int)Math.Floor(maxW), (int)Math.Floor(maxH));
            UpdateWindowSize();
            UpdateLayout();
            UpdateHeaderResponsiveLayout();
            if (IsVisible)
            {
                EnsureOnScreen();
                SaveWindowPosition();
            }
        }

        private void OnCanvasSizeChanged()
        {
            if (!IsVisible) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateWindowSize();
                UpdateLayout();
                UpdateHeaderResponsiveLayout();
                EnsureOnScreen();
            }), DispatcherPriority.Loaded);
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
        }

        private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_allowClose) return;
            e.Cancel = true;
            try { _windowMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); } catch { }
            _clockTimer.Stop();
            _statusTimer.Stop();
            _topMostTimer.Stop();
            Hide();
            _cfg.CustomMonitor.Visible = false;
            _cfg.Save();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            try { _windowMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); } catch { }
            _windowMenu = null;
            _clockTimer.Stop();
            _statusTimer.Stop();
            _topMostTimer.Stop();
            if (_hooked && _panel != null)
            {
                _panel.AfterTick -= OnPanelAfterTick;
                _hooked = false;
            }
            _vm.CanvasSizeChanged -= OnCanvasSizeChanged;
        }

        private void UpdateRootClip()
        {
            double w = RootContent.ActualWidth;
            double h = RootContent.ActualHeight;
            if (w <= 0 || h <= 0)
            {
                RootContent.Clip = null;
                return;
            }
            RootContent.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 13, 13);
        }

        private void OnPanelAfterTick()
        {
            if (!IsVisible) return;
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) _vm.UpdateMetrics(); }));
                return;
            }
            _vm.UpdateMetrics();
        }

        public void RefreshAppearance()
        {
            _vm.RefreshTheme();
            ApplyWindowBackground();
            _vm.UpdateMetrics();
            _vm.UpdateSpecialWidgets();
        }

        public void RefreshLanguageAndAppearance()
        {
            _vm.RefreshLanguage();
            ApplyWindowBackground();
            _vm.UpdateMetrics();
            _vm.UpdateSpecialWidgets();
            UpdateHeaderResponsiveLayout();
        }

        public void RefreshFromSettings()
        {
            _vm.RefreshFromSettings();
            UpdateWindowSize();
            if (IsVisible)
            {
                UpdateLayout();
                EnsureOnScreen();
            }
        }

        public void SetTopMost(bool topMost)
        {
            Topmost = topMost;
            if (topMost)
            {
                EnsureTopMost();
            }
            else if (_hwnd != IntPtr.Zero)
            {
                try
                {
                    SetWindowPos(_hwnd, HWND_NOTOPMOST, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                }
                catch { }
            }
        }

        // -----------------------------------------------------------------
        // Header / buttons / keyboard
        // -----------------------------------------------------------------
        private static ButtonBase? FindButtonBase(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is ButtonBase button) return button;
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return null;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (FindButtonBase(e.OriginalSource as DependencyObject) != null) return;
            try { DragMove(); } catch { }
            EnsureOnScreen();
            SaveWindowPosition();
        }

        private void ConfigureButton_Click(object sender, RoutedEventArgs e) => SetEditMode(true);
        private void DoneButton_Click(object sender, RoutedEventArgs e) => SetEditMode(false);
        private void SaveButton_Click(object sender, RoutedEventArgs e) => SaveLayoutWithDialog();
        private void LoadButton_Click(object sender, RoutedEventArgs e) => LoadLayoutWithDialog();
        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
        private void DuplicateButton_Click(object sender, RoutedEventArgs e) => _vm.DuplicateSelected();
        private void DeleteButton_Click(object sender, RoutedEventArgs e) => _vm.RemoveSelected();
        private void InspectorTitle_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => _vm.CommitChanges();

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            if (_vm.Widgets.Count == 0) return;
            if (MessageBox.Show(this,
                    LanguageManager.T("CustomMonitor.ClearConfirm"),
                    LanguageManager.T("CustomMonitor.Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _vm.ClearLayout();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_vm.IsEditMode) return;
            if (Keyboard.FocusedElement is TextBoxBase) return;

            if (e.Key == Key.Delete || e.Key == Key.Back)
            {
                if (_vm.HasSelection)
                {
                    _vm.RemoveSelected();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Escape)
            {
                if (_vm.HasSelection)
                {
                    _vm.ClearSelection();
                    e.Handled = true;
                }
                else
                {
                    SetEditMode(false);
                    e.Handled = true;
                }
            }
        }

        private void OptionsButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe) ShowOptionsMenu(fe);
        }

        private void ShowOptionsMenu(FrameworkElement? target)
        {
            try { _windowMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); } catch { }
            var menu = BuildOptionsMenu();
            if (target != null)
            {
                menu.PlacementTarget = target;
                menu.Placement = PlacementMode.Bottom;
            }
            else
            {
                menu.PlacementTarget = this;
                menu.Placement = PlacementMode.MousePoint;
            }
            menu.Closed += (_, __) =>
            {
                if (ReferenceEquals(_windowMenu, menu)) _windowMenu = null;
            };
            _windowMenu = menu;
            menu.IsOpen = true;
        }

        private ContextMenu BuildOptionsMenu()
        {
            static string T(string key) => LanguageManager.T("CustomMonitor." + key);
            MenuItem Item(string header, Action action)
            {
                var mi = new MenuItem { Header = header };
                mi.Click += (_, __) => action();
                return mi;
            }

            var menu = new ContextMenu();

            var moveRoot = new MenuItem { Header = T("Move") };
            moveRoot.Items.Add(Item(T("MoveTopLeft"), () => MoveToPreset("tl")));
            moveRoot.Items.Add(Item(T("MoveTopRight"), () => MoveToPreset("tr")));
            moveRoot.Items.Add(Item(T("MoveBottomLeft"), () => MoveToPreset("bl")));
            moveRoot.Items.Add(Item(T("MoveBottomRight"), () => MoveToPreset("br")));
            moveRoot.Items.Add(Item(T("MoveCenter"), () => MoveToPreset("center")));
            moveRoot.Items.Add(new Separator());

            var monitors = MonitorHelper.GetAllMonitors();
            for (int i = 0; i < monitors.Count; i++)
            {
                var monitor = monitors[i];
                string display = monitor.DeviceName.Replace(@"\\.\DISPLAY", "").Trim();
                if (string.IsNullOrEmpty(display)) display = (i + 1).ToString(CultureInfo.InvariantCulture);
                string name = string.Format(T("DisplayLabel"), i + 1) + " (" + display + ")";
                if (monitor.IsPrimary) name += " [" + T("DisplayPrimary") + "]";
                var local = monitor;
                moveRoot.Items.Add(Item(name, () => MoveToMonitor(local)));
            }
            menu.Items.Add(moveRoot);

            var sizeRoot = new MenuItem { Header = T("WindowSize") };
            sizeRoot.Items.Add(Item(T("SizeDefault"), () => ApplySizePreset(750, 210)));
            sizeRoot.Items.Add(Item(T("SizeVertical"), () => ApplySizePreset(360, 640)));
            sizeRoot.Items.Add(Item(T("SizeTall"), () => ApplySizePreset(380, 900)));
            sizeRoot.Items.Add(Item(T("SizeWide"), () => ApplySizePreset(1000, 320)));
            sizeRoot.Items.Add(Item(T("SizeSquare"), () => ApplySizePreset(560, 560)));
            sizeRoot.Items.Add(new Separator());
            sizeRoot.Items.Add(Item(T("CropToContent"), FitCanvasToContent));
            menu.Items.Add(sizeRoot);

            var headerItem = new MenuItem
            {
                Header = T("ShowHeader"),
                IsCheckable = true,
                IsChecked = _cfg.CustomMonitor.ShowHeader
            };
            headerItem.Click += (_, __) => SetShowHeader(headerItem.IsChecked);
            menu.Items.Add(headerItem);

            var backgroundItem = new MenuItem
            {
                Header = T("ShowWindowBackground"),
                IsCheckable = true,
                IsChecked = _cfg.CustomMonitor.ShowWindowBackground
            };
            backgroundItem.Click += (_, __) => SetShowWindowBackground(backgroundItem.IsChecked);
            menu.Items.Add(backgroundItem);

            // Global opacity setting (applies to all app windows except Settings).
            var opacityRoot = new MenuItem { Header = LanguageManager.T("Menu.Opacity") };
            foreach (double value in WindowOpacity.Presets)
            {
                double local = value;
                var opacityItem = new MenuItem
                {
                    Header = $"{local * 100:0}%",
                    IsCheckable = true,
                    IsChecked = Math.Abs(_cfg.Opacity - local) < 0.01
                };
                opacityItem.Click += (_, __) => SetOpacity(local);
                opacityRoot.Items.Add(opacityItem);
            }
            menu.Items.Add(opacityRoot);

            menu.Items.Add(new Separator());
            menu.Items.Add(Item(T("Save"), SaveLayoutWithDialog));
            menu.Items.Add(Item(T("Load"), LoadLayoutWithDialog));
            menu.Items.Add(Item(T("Reset"), ResetLayoutWithConfirm));
            menu.Items.Add(new Separator());
            if (!_vm.IsEditMode) menu.Items.Add(Item(T("Configure"), () => SetEditMode(true)));
            menu.Items.Add(Item(T("Hide"), Close));
            return menu;
        }

        // -----------------------------------------------------------------
        // JSON layouts
        // -----------------------------------------------------------------
        private static string GetDefaultLayoutDirectory()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs) && Directory.Exists(docs)) return docs;
            return AppContext.BaseDirectory;
        }

        private string BuildDefaultLayoutFileName()
        {
            string name = (_vm.Layout.Name ?? "").Trim();
            if (string.IsNullOrEmpty(name)) return "monitor-layout.json";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name += ".json";
            return name;
        }

        private void ShowStatus(string message)
        {
            _vm.StatusMessage = message ?? "";
            _statusTimer.Stop();
            if (!string.IsNullOrEmpty(_vm.StatusMessage)) _statusTimer.Start();
        }

        public void SaveLayoutWithDialog()
        {
            var dlg = new SaveFileDialog
            {
                Title = LanguageManager.T("CustomMonitor.SaveDialogTitle"),
                Filter = LanguageManager.T("CustomMonitor.JsonFilter"),
                DefaultExt = ".json",
                AddExtension = true,
                FileName = BuildDefaultLayoutFileName(),
                InitialDirectory = GetDefaultLayoutDirectory()
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                // After the user has arranged elements, crop the empty canvas area before saving.
                bool cropped = _vm.FitCanvasToContent();
                if (cropped)
                {
                    UpdateWindowSize();
                    UpdateLayout();
                    UpdateHeaderResponsiveLayout();
                    if (IsVisible) EnsureOnScreen();
                }
                _vm.SaveLayoutToFile(dlg.FileName);
                if (IsVisible) SaveWindowPosition();
                ShowStatus(LanguageManager.T("CustomMonitor.SavedStatus"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    string.Format(LanguageManager.T("CustomMonitor.SaveError"), ex.Message),
                    LanguageManager.T("CustomMonitor.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void LoadLayoutWithDialog()
        {
            var dlg = new OpenFileDialog
            {
                Title = LanguageManager.T("CustomMonitor.LoadDialogTitle"),
                Filter = LanguageManager.T("CustomMonitor.JsonFilter"),
                DefaultExt = ".json",
                CheckFileExists = true,
                Multiselect = false,
                InitialDirectory = GetDefaultLayoutDirectory()
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                _vm.LoadLayoutFromFile(dlg.FileName);
                UpdateWindowSize();
                UpdateLayout();
                EnsureOnScreen();
                ShowStatus(LanguageManager.T("CustomMonitor.LoadedStatus"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    string.Format(LanguageManager.T("CustomMonitor.LoadError"), ex.Message),
                    LanguageManager.T("CustomMonitor.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ResetLayoutWithConfirm()
        {
            if (MessageBox.Show(this,
                    LanguageManager.T("CustomMonitor.ResetConfirm"),
                    LanguageManager.T("CustomMonitor.Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _vm.ResetToDefaultLayout();
            UpdateWindowSize();
            UpdateLayout();
            EnsureOnScreen();
        }

        // -----------------------------------------------------------------
        // Palette drag & drop and canvas interaction
        // -----------------------------------------------------------------
        private void PaletteItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not CustomPaletteItem item) return;
            if (e.ClickCount == 2)
            {
                _vm.AddWidget(item);
                e.Handled = true;
                return;
            }
            _paletteDragItem = item;
            _paletteDragStart = e.GetPosition(this);
            _palettePressed = true;
        }

        private void PaletteItem_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_palettePressed || _paletteDragItem == null) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _palettePressed = false;
                _paletteDragItem = null;
                return;
            }
            Point pos = e.GetPosition(this);
            if (Math.Abs(pos.X - _paletteDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _paletteDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            var item = _paletteDragItem;
            _palettePressed = false;
            _paletteDragItem = null;
            var data = new DataObject(PaletteDataFormat, item);
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy);
        }

        private void DesignCanvas_DragOver(object sender, DragEventArgs e)
        {
            bool canDrop = _vm.IsEditMode && e.Data.GetDataPresent(PaletteDataFormat);
            e.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void DesignCanvas_Drop(object sender, DragEventArgs e)
        {
            if (!_vm.IsEditMode) return;
            if (e.Data.GetData(PaletteDataFormat) is not CustomPaletteItem item) return;
            Point p = e.GetPosition(DesignCanvas);
            _vm.AddWidget(item, p.X, p.Y);
            e.Handled = true;
            DesignCanvas.Focus();
            Activate();
        }

        private void DesignCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_vm.IsEditMode) return;

            _marqueeAdditive = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            _marqueeStart = e.GetPosition(DesignCanvas);
            _lastMarqueeRect = Rect.Empty;
            _marqueeMoved = false;
            _marqueeActive = true;
            SelectionMarquee.Visibility = Visibility.Collapsed;
            DesignCanvas.Focus();
            if (!_marqueeAdditive) _vm.ClearSelection();
            DesignCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void DesignCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_marqueeActive) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishMarquee(apply: true);
                return;
            }

            Point cur = e.GetPosition(DesignCanvas);
            double x = Math.Min(_marqueeStart.X, cur.X);
            double y = Math.Min(_marqueeStart.Y, cur.Y);
            double w = Math.Abs(cur.X - _marqueeStart.X);
            double h = Math.Abs(cur.Y - _marqueeStart.Y);
            if (w < 3 && h < 3)
            {
                SelectionMarquee.Visibility = Visibility.Collapsed;
                return;
            }

            _marqueeMoved = true;
            _lastMarqueeRect = new Rect(x, y, w, h);
            Canvas.SetLeft(SelectionMarquee, x);
            Canvas.SetTop(SelectionMarquee, y);
            SelectionMarquee.Width = w;
            SelectionMarquee.Height = h;
            SelectionMarquee.Visibility = Visibility.Visible;
            _vm.SelectWidgetsInRect(_lastMarqueeRect, _marqueeAdditive);
        }

        private void DesignCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_marqueeActive) return;
            FinishMarquee(apply: true);
            e.Handled = true;
        }

        private void DesignCanvas_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_marqueeActive) return;
            _marqueeActive = false;
            SelectionMarquee.Visibility = Visibility.Collapsed;
        }

        private void FinishMarquee(bool apply)
        {
            if (!_marqueeActive) return;
            _marqueeActive = false;
            SelectionMarquee.Visibility = Visibility.Collapsed;
            if (apply && _marqueeMoved)
                _vm.SelectWidgetsInRect(_lastMarqueeRect, _marqueeAdditive);
            if (DesignCanvas.IsMouseCaptured) DesignCanvas.ReleaseMouseCapture();
            if (apply) DesignCanvas.Focus();
        }

        internal void SelectWidgetFromView(CustomWidgetViewModel widget)
        {
            // Commit pending inspector edits first (focus moves off text boxes before selection changes).
            DesignCanvas.Focus();
            // Clicking an unselected widget replaces the selection; clicking one of several
            // selected widgets keeps the group so it can be dragged together.
            if (!widget.IsSelected) _vm.SelectWidget(widget);
        }

        internal void ToggleWidgetSelectionFromView(CustomWidgetViewModel widget)
        {
            DesignCanvas.Focus();
            _vm.ToggleWidgetSelection(widget);
        }

        internal void BeginWidgetDragFromView(CustomWidgetViewModel widget)
        {
            _vm.BeginSelectionDrag(widget);
        }

        internal void CommitWidgetEdit() => _vm.CommitChanges();
    }
}
