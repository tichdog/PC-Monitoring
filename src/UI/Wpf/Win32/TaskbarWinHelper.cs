using System;
using Microsoft.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;

namespace PCMonitoring.src.UI.Wpf.Win32
{
    public interface ITaskbarStrategy
    {
        bool IsReady { get; }
        bool HasInternalLayout { get; }
        void Attach(IntPtr hwnd, IntPtr taskbarHandle);
        void SetPosition(IntPtr hwnd, IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset, bool alignLeft);
        void Restore();
        IntPtr GetExpectedParent(IntPtr taskbarHandle);
    }

    public sealed class TaskbarStrategyWin10 : ITaskbarStrategy
    {
        private IntPtr _hReBar = IntPtr.Zero;
        private IntPtr _hMin = IntPtr.Zero;

        private int _lastSqueezedWidth = -1;
        private int _lastUsedWidth = 0;
        private int _lastSqueezedHeight = -1;
        private int _lastUsedHeight = 0;
        private bool _lastAlignLeft = true;
        private bool _lastVertical = false;

        private const int GAP_TOLERANCE = 1;

        public bool IsReady => _hReBar != IntPtr.Zero && _hMin != IntPtr.Zero;
        public bool HasInternalLayout => true;

        public void Attach(IntPtr hwnd, IntPtr taskbarHandle)
        {
            InitializeHandles(taskbarHandle);
            IntPtr targetParent = taskbarHandle;
            if (IsReady) targetParent = _hReBar;
            SetParent(hwnd, targetParent);
            TaskbarWindowHelper.ApplyChildWindowStyle(hwnd);
        }

        public IntPtr GetExpectedParent(IntPtr taskbarHandle)
        {
            return IsReady ? _hReBar : taskbarHandle;
        }

        public void SetPosition(IntPtr hwnd, IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset, bool alignLeft)
        {
            if (!IsReady) InitializeHandles(taskbarHandle);
            if (TryAdjustLayout(hwnd, w, h, manualOffset, alignLeft, out int win10X, out int win10Y))
            {
                SetWindowPos(hwnd, IntPtr.Zero, win10X, win10Y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else
            {
                SetWindowPos(hwnd, IntPtr.Zero, left, top, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        public void Restore()
        {
            if (IsReady) RestoreLayout();
        }

        private void InitializeHandles(IntPtr hTaskbar)
        {
            _hReBar = FindWindowEx(hTaskbar, IntPtr.Zero, "ReBarWindow32", null);
            if (_hReBar == IntPtr.Zero)
                _hReBar = FindWindowEx(hTaskbar, IntPtr.Zero, "WorkerW", null);

            if (_hReBar != IntPtr.Zero)
            {
                _hMin = FindWindowEx(_hReBar, IntPtr.Zero, "MSTaskSwWClass", null);
                if (_hMin == IntPtr.Zero)
                    _hMin = FindWindowEx(_hReBar, IntPtr.Zero, "MSTaskListWClass", null);
            }
        }

        private bool TryAdjustLayout(IntPtr hwnd, int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            x = 0; y = 0;
            if (!IsReady) return false;
            if (!GetWindowRect(_hMin, out RECT rMin) || !GetWindowRect(_hReBar, out RECT rBar))
                return false;

            bool isVertical = rBar.Height > rBar.Width;
            if (isVertical != _lastVertical)
            {
                _lastSqueezedWidth = -1;
                _lastSqueezedHeight = -1;
                _lastVertical = isVertical;
            }

            return isVertical
                ? AdjustVerticalLayout(hwnd, rMin, rBar, w, h, manualOffset, alignLeft, out x, out y)
                : AdjustHorizontalLayout(hwnd, rMin, rBar, w, h, manualOffset, alignLeft, out x, out y);
        }

        private bool AdjustVerticalLayout(IntPtr hwnd, RECT rcMin, RECT rcBar, int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            int currentRelTop = rcMin.Top - rcBar.Top;
            int originalRelTop = currentRelTop;
            int originalHeight = rcMin.Height;

            bool isSqueezed = _lastSqueezedHeight > 0 && Math.Abs(rcMin.Height - _lastSqueezedHeight) <= GAP_TOLERANCE;
            if (isSqueezed)
            {
                originalHeight = rcMin.Height + _lastUsedHeight;
                if (_lastAlignLeft) originalRelTop = currentRelTop - _lastUsedHeight;
            }

            int totalUsedHeight = h + manualOffset;
            bool needAdjust = !isSqueezed || (totalUsedHeight != _lastUsedHeight) || (alignLeft != _lastAlignLeft);
            int targetHeight = originalHeight;
            int targetRelTop = originalRelTop;

            if (alignLeft)
            {
                targetRelTop += h + manualOffset;
                targetHeight = originalHeight - h - manualOffset;
                y = originalRelTop + manualOffset;
            }
            else
            {
                y = rcBar.Height - h - manualOffset;
                targetHeight = y - originalRelTop;
            }

            if (needAdjust)
            {
                if (targetHeight > 0)
                {
                    MoveWindow(_hMin, 0, targetRelTop, rcMin.Width, targetHeight, true);
                    _lastSqueezedHeight = targetHeight;
                    _lastUsedHeight = originalHeight - targetHeight;
                    _lastAlignLeft = alignLeft;
                }
            }
            else
            {
                _lastSqueezedHeight = rcMin.Height;
            }

            x = (rcBar.Width - w) / 2;
            return true;
        }

        private bool AdjustHorizontalLayout(IntPtr hwnd, RECT rcMin, RECT rcBar, int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            int currentRelLeft = rcMin.Left - rcBar.Left;
            int originalRelLeft = currentRelLeft;
            int originalWidth = rcMin.Width;

            bool isSqueezed = _lastSqueezedWidth > 0 && Math.Abs(rcMin.Width - _lastSqueezedWidth) <= GAP_TOLERANCE;
            if (isSqueezed)
            {
                originalWidth = rcMin.Width + _lastUsedWidth;
                if (_lastAlignLeft) originalRelLeft = currentRelLeft - _lastUsedWidth;
            }

            int totalUsedWidth = w + manualOffset;
            bool needAdjust = !isSqueezed || (totalUsedWidth != _lastUsedWidth) || (alignLeft != _lastAlignLeft);
            int targetWidth = originalWidth;
            int targetRelLeft = originalRelLeft;

            if (alignLeft)
            {
                targetRelLeft += w + manualOffset;
                targetWidth = originalWidth - w - manualOffset;
                x = originalRelLeft + manualOffset;
            }
            else
            {
                x = rcBar.Width - w - manualOffset;
                targetWidth = x - originalRelLeft;
            }

            if (needAdjust)
            {
                if (targetWidth > 0)
                {
                    MoveWindow(_hMin, targetRelLeft, 0, targetWidth, rcMin.Height, true);
                    _lastSqueezedWidth = targetWidth;
                    _lastUsedWidth = originalWidth - targetWidth;
                    _lastAlignLeft = alignLeft;
                }
            }
            else
            {
                _lastSqueezedWidth = rcMin.Width;
            }

            y = (rcBar.Height - h) / 2;
            return true;
        }

        private void RestoreLayout()
        {
            if (_lastSqueezedWidth != -1 || _lastSqueezedHeight != -1)
            {
                if (GetWindowRect(_hMin, out RECT rMin) && GetWindowRect(_hReBar, out RECT rBar))
                {
                    bool isVertical = rBar.Height > rBar.Width;
                    if (isVertical)
                    {
                        int currentRelTop = rMin.Top - rBar.Top;
                        int originalRelTop = currentRelTop;
                        if (_lastAlignLeft) originalRelTop = currentRelTop - _lastUsedHeight;
                        int originalHeight = rMin.Height + _lastUsedHeight;
                        if (originalHeight > 0 && originalRelTop >= 0)
                            MoveWindow(_hMin, 0, originalRelTop, rMin.Width, originalHeight, true);
                    }
                    else
                    {
                        int currentRelLeft = rMin.Left - rBar.Left;
                        int originalRelLeft = currentRelLeft;
                        if (_lastAlignLeft) originalRelLeft = currentRelLeft - _lastUsedWidth;
                        int originalWidth = rMin.Width + _lastUsedWidth;
                        if (originalWidth > 0 && originalRelLeft >= 0)
                            MoveWindow(_hMin, originalRelLeft, 0, originalWidth, rMin.Height, true);
                    }
                }
                _lastSqueezedWidth = -1;
                _lastSqueezedHeight = -1;
            }
        }
    }

    public sealed class TaskbarStrategyWin11 : ITaskbarStrategy
    {
        public bool IsReady => true;
        public bool HasInternalLayout => false;

        public void Attach(IntPtr hwnd, IntPtr taskbarHandle)
        {
            SetParent(hwnd, taskbarHandle);
            TaskbarWindowHelper.ApplyChildWindowStyle(hwnd);
        }

        public void SetPosition(IntPtr hwnd, IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset, bool alignLeft)
        {
            IntPtr currentParent = GetParent(hwnd);
            bool isAttached = currentParent == taskbarHandle;
            int finalX = left;
            int finalY = top;

            if (isAttached)
            {
                if (GetWindowRect(taskbarHandle, out RECT parentRect))
                {
                    finalX = left - parentRect.Left;
                    finalY = top - parentRect.Top;
                }
                else
                {
                    POINT pt = new POINT { X = left, Y = top };
                    ScreenToClient(taskbarHandle, ref pt);
                    finalX = pt.X;
                    finalY = pt.Y;
                }
                SetWindowPos(hwnd, IntPtr.Zero, finalX, finalY, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else
            {
                SetWindowPos(hwnd, HWND_TOPMOST, finalX, finalY, w, h, SWP_NOACTIVATE);
            }
        }

        public void Restore() { }
        public IntPtr GetExpectedParent(IntPtr taskbarHandle) => taskbarHandle;
    }

    public sealed class TaskbarWindowHelper
    {
        private readonly IntPtr _hwnd;
        private readonly ITaskbarStrategy _strategy;
        private readonly bool _isWin11 = Environment.OSVersion.Version.Major == 10 && Environment.OSVersion.Version.Build >= 22000;

        private RECT _lastWindowRect;
        private RECT _cachedResult;
        private bool _isCacheValid;

        public bool UsesInternalLayout => _strategy.HasInternalLayout;

        public TaskbarWindowHelper(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _strategy = _isWin11 ? new TaskbarStrategyWin11() : new TaskbarStrategyWin10();
        }

        public void ApplyLayeredStyle(System.Windows.Media.Color transparentKey, bool clickThrough)
        {
            if (_hwnd == IntPtr.Zero) return;
            uint colorKey = (uint)(transparentKey.R | (transparentKey.G << 8) | (transparentKey.B << 16));
            SetLayeredWindowAttributes(_hwnd, colorKey, 0, LWA_COLORKEY);
            int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
            ex |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (clickThrough) ex |= WS_EX_TRANSPARENT;
            else ex &= ~WS_EX_TRANSPARENT;
            SetWindowLong(_hwnd, GWL_EXSTYLE, ex);
        }

        public bool IsSystemLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key != null && key.GetValue("SystemUsesLightTheme") is int i) return i == 1;
            }
            catch { }
            return false;
        }

        public void AttachToTaskbar(IntPtr taskbarHandle) => _strategy.Attach(_hwnd, taskbarHandle);

        public void SetPosition(IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset = 0, bool alignLeft = true)
        {
            IntPtr currentParent = GetParent(_hwnd);
            IntPtr expectedParent = _strategy.GetExpectedParent(taskbarHandle);
            if (currentParent != expectedParent)
            {
                AttachToTaskbar(taskbarHandle);
            }
            _strategy.SetPosition(_hwnd, taskbarHandle, left, top, w, h, manualOffset, alignLeft);
        }

        public void RestoreTaskbar() => _strategy.Restore();

        public (IntPtr hTaskbar, IntPtr hTray) FindHandles(string targetDevice)
        {
            var monitor = MonitorHelper.FindByDeviceName(targetDevice) ?? MonitorHelper.PrimaryMonitor();
            if (monitor.IsPrimary)
            {
                IntPtr hTaskbar = FindWindow("Shell_TrayWnd", null);
                IntPtr hTray = FindWindowEx(hTaskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                return (hTaskbar, hTray);
            }
            IntPtr hSecondary = FindSecondaryTaskbar(monitor);
            return (hSecondary, IntPtr.Zero);
        }

        private static IntPtr FindSecondaryTaskbar(MonitorInfoData monitor)
        {
            IntPtr hWnd = IntPtr.Zero;
            while ((hWnd = FindWindowEx(IntPtr.Zero, hWnd, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                GetWindowRect(hWnd, out RECT rect);
                if (rect.Left >= monitor.Bounds.Left && rect.Top >= monitor.Bounds.Top &&
                    rect.Right <= monitor.Bounds.Right && rect.Bottom <= monitor.Bounds.Bottom)
                {
                    return hWnd;
                }
            }
            return FindWindow("Shell_TrayWnd", null);
        }

        public RECT GetTaskbarRect(IntPtr hTaskbar, string targetDevice)
        {
            if (hTaskbar == IntPtr.Zero) return default;
            if (!GetWindowRect(hTaskbar, out RECT rectPhys)) return default;

            if (_isCacheValid && rectPhys.Left == _lastWindowRect.Left && rectPhys.Top == _lastWindowRect.Top &&
                rectPhys.Right == _lastWindowRect.Right && rectPhys.Bottom == _lastWindowRect.Bottom)
            {
                return _cachedResult;
            }

            RECT finalRect = rectPhys;
            try
            {
                MonitorInfoData? monitor = null;
                if (!string.IsNullOrEmpty(targetDevice)) monitor = MonitorHelper.FindByDeviceName(targetDevice);
                monitor ??= MonitorHelper.GetMonitorFromWindow(hTaskbar);
                if (monitor != null)
                {
                    RECT workArea = monitor.WorkArea;
                    RECT screenBounds = monitor.Bounds;
                    int reservedBottom = screenBounds.Bottom - workArea.Bottom;
                    if (reservedBottom > 2)
                    {
                        finalRect = new RECT
                        {
                            Left = rectPhys.Left,
                            Top = workArea.Bottom,
                            Right = rectPhys.Left + rectPhys.Width,
                            Bottom = workArea.Bottom + reservedBottom
                        };
                    }
                    else if (_isWin11)
                    {
                        bool isVertical = rectPhys.Height > rectPhys.Width;
                        if (!isVertical)
                        {
                            int dpi = GetTaskbarDpi();
                            int standardHeight = (int)Math.Round(48.0 * dpi / 96.0);
                            if (rectPhys.Height > standardHeight * 0.8)
                            {
                                finalRect = new RECT
                                {
                                    Left = rectPhys.Left,
                                    Top = rectPhys.Bottom - standardHeight,
                                    Right = rectPhys.Right,
                                    Bottom = rectPhys.Bottom
                                };
                            }
                        }
                    }
                }
            }
            catch { }

            _lastWindowRect = rectPhys;
            _cachedResult = finalRect;
            _isCacheValid = true;
            return finalRect;
        }

        public static bool IsCenterAligned()
        {
            if (Environment.OSVersion.Version.Major < 10 || Environment.OSVersion.Version.Build < 22000) return false;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
                return ((int)(key?.GetValue("TaskbarAl", 1) ?? 1)) == 1;
            }
            catch { return false; }
        }

        public static int GetTaskbarDpi()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero)
            {
                try
                {
                    uint dpi = GetDpiForWindow(taskbar);
                    if (dpi > 0) return (int)dpi;
                }
                catch { }
            }
            return 96;
        }

        public static int GetWidgetsWidth()
        {
            int dpi = GetTaskbarDpi();
            if (Environment.OSVersion.Version.Major == 10 && Environment.OSVersion.Version.Build >= 22000)
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string pkg = System.IO.Path.Combine(local, "Packages");
                bool hasWidgetPkg = false;
                try
                {
                    hasWidgetPkg = System.IO.Directory.GetDirectories(pkg, "MicrosoftWindows.Client.WebExperience*").Length > 0;
                }
                catch { }
                if (!hasWidgetPkg) return 0;
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
                if (key == null) return 0;
                if (key.GetValue("TaskbarDa") is int i && i != 0) return 150 * dpi / 96;
            }
            return 0;
        }

        public static bool IsWindow(IntPtr hWnd) => NativeMethods.IsWindow(hWnd);

        public static void ActivateWindow(IntPtr handle) => SetForegroundWindow(handle);

        public static void ApplyChildWindowStyle(IntPtr hWnd)
        {
            int style = GetWindowLong(hWnd, GWL_STYLE);
            style &= ~ unchecked((int)0x80000000);
            style |= WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS;
            SetWindowLong(hWnd, GWL_STYLE, style);
        }
    }
}
