using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using PCMonitoring.src.UI.Wpf.Views;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;
using Point = System.Windows.Point;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring
{
    public partial class TaskbarWindow : Window
    {
        private readonly Settings _cfg;
        private readonly PanelController _panel;
        private readonly AppController _app;
        private readonly bool _isWin11;
        private readonly ITextMeasurer _measurer = new WpfTextMeasurer();

        private IntPtr _hwnd;
        private TaskbarWindowHelper? _helper;
        private DispatcherTimer? _timer;
        private TaskbarTooltipController? _tooltip;

        private IntPtr _hTaskbar;
        private IntPtr _hTray;
        private NativeMethods.RECT _taskbarRect;
        private int _taskbarHeight = 32;
        private DateTime _lastFindHandleTime = DateTime.MinValue;
        private DateTime _lastThemeCheckTime = DateTime.MinValue;
        private bool _lastLightTheme;
        private MediaColor _transparentKey = MediaColor.FromRgb(40, 40, 41);
        private TaskbarSnapshot? _lastSnapshot;

        public string TargetDevice { get; }

        public TaskbarWindow(Settings cfg, PanelController panel, AppController app)
        {
            _cfg = cfg;
            _panel = panel;
            _app = app;
            TargetDevice = cfg.TaskbarMonitorDevice;
            _isWin11 = Environment.OSVersion.Version >= new Version(10, 0, 22000);

            InitializeComponent();

            SourceInitialized += OnSourceInitialized;
            Loaded += (_, __) => Tick();
            PreviewMouseRightButtonUp += OnMouseRightButtonUp;
            PreviewMouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseEnter += (_, __) => _tooltip?.OnMouseEnter();
            MouseLeave += (_, __) => _tooltip?.OnMouseLeave();
            MouseMove += (_, __) => _tooltip?.OnMouseMove();

            // Force handle creation so the window can be attached before first render.
            _ = new WindowInteropHelper(this).EnsureHandle();
        }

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
                return TaskbarWindowHelper.GetTaskbarDpi() / 96.0;
            }
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _helper = new TaskbarWindowHelper(_hwnd);

            int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
            ex |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            SetWindowLong(_hwnd, GWL_EXSTYLE, ex);

            CheckTheme(force: true);
            FindHandles();
            AttachToTaskbar();
            _helper.ApplyLayeredStyle(_transparentKey, _cfg.TaskbarClickThrough);

            _tooltip = new TaskbarTooltipController(
                _cfg,
                _panel,
                () => MonitorHelper.GetWindowRect(_hwnd),
                () => DpiScale,
                () => _app.IsMenuOpen);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(_cfg.RefreshMs, 60)) };
            _timer.Tick += (_, __) => Tick();
            _timer.Start();
            Tick();
        }

        public void ReloadLayout()
        {
            if (_helper == null) return;
            _transparentKey = ComputeTransparentKey(_helper.IsSystemLightTheme());
            CheckTheme(force: true);
            _helper.ApplyLayeredStyle(_transparentKey, _cfg.TaskbarClickThrough);
            _tooltip?.ReloadMode();
            Tick();
        }

        private MediaColor ComputeTransparentKey(bool isLight)
        {
            if (_cfg.TaskbarCustomStyle)
            {
                try
                {
                    var c = ThemeWpf.FromHex(_cfg.TaskbarColorBg);
                    if (c.A == 0) return MediaColor.FromRgb(0, 0, 0);
                    int r = c.R, g = c.G, b = c.B;
                    if (r == g && g == b)
                    {
                        if (b >= 255) b = 254; else b += 1;
                    }
                    return MediaColor.FromRgb((byte)r, (byte)g, (byte)b);
                }
                catch
                {
                    return MediaColor.FromRgb(0, 0, 0);
                }
            }
            return isLight ? MediaColor.FromRgb(210, 210, 211) : MediaColor.FromRgb(40, 40, 41);
        }

        private void CheckTheme(bool force = false)
        {
            if (_helper == null) return;
            bool isLight = _helper.IsSystemLightTheme();
            if (!force && isLight == _lastLightTheme) return;
            _lastLightTheme = isLight;
            _transparentKey = ComputeTransparentKey(isLight);
            Background = new SolidColorBrush(_transparentKey);
            _helper.ApplyLayeredStyle(_transparentKey, _cfg.TaskbarClickThrough);
        }

        private void FindHandles()
        {
            var handles = _helper!.FindHandles(_cfg.TaskbarMonitorDevice);
            _hTaskbar = handles.hTaskbar;
            _hTray = handles.hTray;
        }

        private bool IsTaskbarValid()
        {
            if (_hTaskbar == IntPtr.Zero) return false;
            return TaskbarWindowHelper.IsWindow(_hTaskbar);
        }

        private void AttachToTaskbar()
        {
            if (_hTaskbar == IntPtr.Zero) FindHandles();
            if (_hTaskbar == IntPtr.Zero) return;
            _helper!.AttachToTaskbar(_hTaskbar);
        }

        private void UpdateTaskbarRect()
        {
            _taskbarRect = _helper!.GetTaskbarRect(_hTaskbar, _cfg.TaskbarMonitorDevice);
            _taskbarHeight = Math.Max(24, _taskbarRect.Height);
        }

        private bool IsVerticalTaskbar() => _taskbarRect.Height > _taskbarRect.Width;

        private sealed class TaskbarStyleBundle
        {
            public PanelStyle PanelStyle = null!;
            public FontSpec Font = null!;
            public double GapDip;
            public double InnerDip;
            public double VOffDip;
            public double FontPt;
        }

        private TaskbarStyleBundle BuildTaskbarStyle()
        {
            var baseStyle = _panel.Style;
            var tb = _cfg.GetStyle();
            double scale = baseStyle?.Scale ?? 1.0;
            if (scale <= 0) scale = 1.0;
            double sizeDip = Math.Max(6.0, tb.Size * 96.0 / 72.0 * scale);
            var font = new FontSpec
            {
                Family = string.IsNullOrWhiteSpace(tb.Font) ? "Microsoft YaHei UI" : tb.Font,
                Size = sizeDip,
                Bold = tb.Bold,
                LineHeight = Math.Ceiling(sizeDip * 1.32)
            };
            var tbPanelStyle = (baseStyle ?? PanelStyle.FromTheme(ThemeManager.Current, scale)).WithTaskbarFont(font);
            return new TaskbarStyleBundle
            {
                PanelStyle = tbPanelStyle,
                Font = font,
                GapDip = tb.Gap * scale,
                InnerDip = tb.Inner * scale,
                VOffDip = tb.VOff * scale,
                FontPt = tb.Size
            };
        }

        private void Tick()
        {
            if (_helper == null) return;

            bool isHandleInvalid = !IsTaskbarValid();
            if (isHandleInvalid && (DateTime.Now - _lastFindHandleTime).TotalSeconds > 2)
            {
                FindHandles();
                _lastFindHandleTime = DateTime.Now;
                if (_hTaskbar != IntPtr.Zero) AttachToTaskbar();
            }

            if ((DateTime.Now - _lastThemeCheckTime).TotalSeconds >= 2)
            {
                _lastThemeCheckTime = DateTime.Now;
                CheckTheme();
            }

            var cols = _panel.GetTaskbarColumns();
            if (cols == null || cols.Count == 0) return;

            UpdateTaskbarRect();
            if (_taskbarRect.Width <= 0 || _taskbarRect.Height <= 0) return;

            double dpi = DpiScale;
            if (dpi <= 0) dpi = 1.0;
            double scale = _panel.Style?.Scale ?? 1.0;
            if (scale <= 0) scale = 1.0;
            var bundle = BuildTaskbarStyle();
            var paint = TaskbarPaintStyle.Create(_cfg, scale);
            bool vertical = IsVerticalTaskbar();

            TaskbarSnapshot snapshot;
            int physicalWidth;
            int physicalHeight;

            if (vertical)
            {
                double widthDip = _taskbarRect.Width / dpi;
                var layout = PanelLayoutEngine.BuildTaskbarVertical(
                    cols,
                    bundle.PanelStyle,
                    widthDip,
                    bundle.FontPt,
                    bundle.InnerDip / scale,
                    bundle.VOffDip / scale);
                double heightDip = Math.Max(1, layout.Height);
                Width = Math.Max(1, layout.Width);
                Height = heightDip;
                physicalWidth = _taskbarRect.Width;
                physicalHeight = Math.Max(1, (int)Math.Round(heightDip * dpi));
                snapshot = new TaskbarSnapshot
                {
                    Vertical = true,
                    Layout = layout,
                    Paint = paint,
                    LightTheme = _lastLightTheme,
                    Width = layout.Width,
                    Height = heightDip
                };
            }
            else
            {
                double heightDip = _taskbarHeight / dpi;
                var layout = PanelLayoutEngine.BuildTaskbarHorizontal(
                    cols,
                    bundle.PanelStyle,
                    _measurer,
                    _cfg.TaskbarSingleLine,
                    bundle.GapDip,
                    bundle.InnerDip,
                    bundle.PanelStyle.Padding,
                    heightDip,
                    bundle.VOffDip);
                Width = Math.Max(1, layout.Width);
                Height = Math.Max(1, heightDip);
                physicalWidth = Math.Max(1, (int)Math.Round(layout.Width * dpi));
                physicalHeight = _taskbarHeight;
                snapshot = new TaskbarSnapshot
                {
                    Vertical = false,
                    Layout = layout,
                    Paint = paint,
                    LightTheme = _lastLightTheme,
                    Width = layout.Width,
                    Height = heightDip
                };
            }

            _lastSnapshot = snapshot;
            Surface.SetSnapshot(snapshot);

            if (_hTaskbar != IntPtr.Zero)
            {
                UpdatePlacement(physicalWidth, physicalHeight, vertical);
            }

            _tooltip?.UpdateContent();
        }

        private void UpdatePlacement(int panelWidth, int panelHeight, bool vertical)
        {
            if (_hTaskbar == IntPtr.Zero || _helper == null) return;

            int leftScreen;
            int topScreen;
            int taskbarLeft = _taskbarRect.Left;

            if (vertical)
            {
                if (_helper.UsesInternalLayout)
                {
                    _helper.SetPosition(_hTaskbar, 0, 0, _taskbarRect.Width, panelHeight, _cfg.TaskbarManualOffset, _cfg.TaskbarAlignLeft);
                    return;
                }

                int bottomLimit = _taskbarRect.Bottom;
                if (_hTray != IntPtr.Zero && GetWindowRect(_hTray, out RECT trayRect))
                {
                    if (trayRect.Top >= _taskbarRect.Top && trayRect.Bottom <= _taskbarRect.Bottom)
                        bottomLimit = trayRect.Top;
                }
                topScreen = bottomLimit - panelHeight - _cfg.TaskbarManualOffset - 6;
                if (topScreen < _taskbarRect.Top) topScreen = _taskbarRect.Top;
                _helper.SetPosition(_hTaskbar, taskbarLeft, topScreen, _taskbarRect.Width, panelHeight);
                return;
            }

            var currentMonitor = MonitorHelper.GetMonitorFromRect(_taskbarRect);
            bool sysCentered = TaskbarWindowHelper.IsCenterAligned();
            bool isPrimary = currentMonitor.IsPrimary;

            int rawWidgetWidth = TaskbarWindowHelper.GetWidgetsWidth();
            int manualOffset = _cfg.TaskbarManualOffset;
            int leftModeTotalOffset = rawWidgetWidth + manualOffset;
            int sysRightAvoid = sysCentered ? 0 : rawWidgetWidth;
            int rightModeTotalOffset = sysRightAvoid + manualOffset;

            int timeWidth = _isWin11 ? 90 : 0;
            bool alignLeft = _cfg.TaskbarAlignLeft && sysCentered;
            topScreen = _taskbarRect.Top;

            if (alignLeft)
            {
                int startX = _taskbarRect.Left + 6;
                if (leftModeTotalOffset > 0) startX += leftModeTotalOffset;
                leftScreen = startX;
            }
            else
            {
                if (_helper.UsesInternalLayout)
                {
                    _helper.SetPosition(_hTaskbar, 0, 0, panelWidth, panelHeight, manualOffset, _cfg.TaskbarAlignLeft);
                    return;
                }
                if (isPrimary && _hTray != IntPtr.Zero && GetWindowRect(_hTray, out RECT tray))
                {
                    leftScreen = tray.Left - panelWidth - 6 - rightModeTotalOffset;
                }
                else
                {
                    leftScreen = _taskbarRect.Right - panelWidth - 10 - rightModeTotalOffset - timeWidth;
                }
            }

            _helper.SetPosition(_hTaskbar, leftScreen, topScreen, panelWidth, panelHeight);
        }

        private string GetGroupDisplayName(string groupKey)
        {
            if (_cfg.GroupAliases.TryGetValue(groupKey, out var alias) && !string.IsNullOrEmpty(alias)) return alias;
            string name = LanguageManager.T(UIUtils.Intern("Groups." + groupKey));
            return string.IsNullOrEmpty(name) || name == "Groups." + groupKey ? groupKey : name;
        }

        private PanelHit? HitTest(Point point)
        {
            var snap = _lastSnapshot;
            if (snap == null) return null;

            foreach (var col in snap.Layout.Columns)
            {
                PanelHit? TryItem(MetricItem? item, System.Windows.Rect rc)
                {
                    if (item == null || rc.IsEmpty || !rc.Contains(point)) return null;
                    var config = item.BoundConfig;
                    return new PanelHit
                    {
                        Kind = PanelHitKind.Item,
                        Config = config,
                        Label = !string.IsNullOrEmpty(item.Label) ? item.Label : item.Key,
                        GroupKey = config?.UIGroup ?? "",
                        GroupLabel = config != null ? GetGroupDisplayName(config.UIGroup) : "",
                        TaskbarMode = true
                    };
                }

                System.Windows.Rect topRect = !col.BoundsTop.IsEmpty ? col.BoundsTop : col.Bounds;
                var hit = TryItem(col.Top, topRect) ?? TryItem(col.Bottom, col.BoundsBottom);
                if (hit != null) return hit;
            }
            return null;
        }

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var hit = HitTest(e.GetPosition(this));
            TaskbarWindowHelper.ActivateWindow(_hwnd);
            _app.ShowContextMenu(hit, isTaskbar: true);
            e.Handled = true;
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                _app.HandleTaskbarDoubleClick();
                e.Handled = true;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer?.Stop();
            _timer = null;
            _tooltip?.Dispose();
            _tooltip = null;
            try { _helper?.RestoreTaskbar(); } catch { }
            base.OnClosed(e);
        }
    }
}
