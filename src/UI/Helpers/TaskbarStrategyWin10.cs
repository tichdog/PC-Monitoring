using System;
using System.Drawing;
using System.Windows.Forms;
using static LiteMonitor.src.UI.Helpers.NativeMethods;

namespace LiteMonitor.src.UI.Helpers
{
    /// <summary>



    /// </summary>
    public class TaskbarStrategyWin10 : ITaskbarStrategy
    {
        private readonly Form _form;


        private IntPtr _hReBar = IntPtr.Zero;
        private IntPtr _hMin = IntPtr.Zero; // MSTaskSwWClass


        private int _lastSqueezedWidth = -1;
        private int _lastUsedWidth = 0;
        private int _lastSqueezedHeight = -1;
        private int _lastUsedHeight = 0;
        private bool _lastAlignLeft = true;
        private bool _lastVertical = false;


        private const int GAP_TOLERANCE = 1;
        public bool IsReady => _hReBar != IntPtr.Zero && _hMin != IntPtr.Zero;

        public bool HasInternalLayout => true;

        public TaskbarStrategyWin10(Form form)
        {
            _form = form;
        }

        public void Attach(IntPtr taskbarHandle)
        {
            InitializeHandles(taskbarHandle);

            IntPtr targetParent = taskbarHandle;

            if (IsReady)
            {
                targetParent = _hReBar;
            }

            SetParent(_form.Handle, targetParent);
            TaskbarWinHelper.ApplyChildWindowStyle(_form.Handle);
        }

        public IntPtr GetExpectedParent(IntPtr taskbarHandle)
        {
            if (IsReady) return _hReBar;
            return taskbarHandle;
        }

        public void SetPosition(IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset, bool alignLeft)
        {

            if (!IsReady) InitializeHandles(taskbarHandle);

            if (TryAdjustLayout(w, h, manualOffset, alignLeft, out int win10X, out int win10Y))
            {
                SetWindowPos(_form.Handle, IntPtr.Zero, win10X, win10Y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else
            {


                SetWindowPos(_form.Handle, IntPtr.Zero, left, top, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }

        public void Restore()
        {
            if (IsReady)
            {


                RestoreLayout();
            }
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

        // =================================================================

        // =================================================================
        private bool TryAdjustLayout(int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            x = 0; y = 0;
            if (!IsReady) return false;

            if (!GetWindowRect(_hMin, out RECT rMin) || !GetWindowRect(_hReBar, out RECT rBar))
                return false;

            Rectangle rcMin = Rectangle.FromLTRB(rMin.left, rMin.top, rMin.right, rMin.bottom);
            Rectangle rcBar = Rectangle.FromLTRB(rBar.left, rBar.top, rBar.right, rBar.bottom);

            bool isVertical = rcBar.Height > rcBar.Width;


            if (isVertical != _lastVertical)
            {
                _lastSqueezedWidth = -1;
                _lastSqueezedHeight = -1;
                _lastVertical = isVertical;
            }

            if (isVertical)
            {
                return AdjustVerticalLayout(rcMin, rcBar, w, h, manualOffset, alignLeft, out x, out y);
            }
            else
            {
                return AdjustHorizontalLayout(rcMin, rcBar, w, h, manualOffset, alignLeft, out x, out y);
            }
        }

        private bool AdjustVerticalLayout(Rectangle rcMin, Rectangle rcBar, int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            int currentRelTop = rcMin.Top - rcBar.Top;
            int originalRelTop = currentRelTop;
            int originalHeight = rcMin.Height;

            bool isSqueezed = _lastSqueezedHeight > 0 && Math.Abs(rcMin.Height - _lastSqueezedHeight) <= GAP_TOLERANCE;

            if (isSqueezed)
            {
                originalHeight = rcMin.Height + _lastUsedHeight;
                if (_lastAlignLeft)
                    originalRelTop = currentRelTop - _lastUsedHeight;
            }


            int effectiveHeight = h;
            int totalUsedHeight = h + manualOffset;
            bool needAdjust = !isSqueezed || (totalUsedHeight != _lastUsedHeight) || (alignLeft != _lastAlignLeft);

            int targetHeight = originalHeight;
            int targetRelTop = originalRelTop;

            if (alignLeft)
            {


                targetRelTop += effectiveHeight + manualOffset;

                targetHeight = originalHeight - effectiveHeight - manualOffset;

                y = originalRelTop + manualOffset;
            }
            else
            {

                y = rcBar.Height - h - manualOffset;
                int maxTaskListHeight = y - originalRelTop;
                targetHeight = maxTaskListHeight;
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

        private bool AdjustHorizontalLayout(Rectangle rcMin, Rectangle rcBar, int w, int h, int manualOffset, bool alignLeft, out int x, out int y)
        {
            int currentRelLeft = rcMin.Left - rcBar.Left;
            int originalRelLeft = currentRelLeft;
            int originalWidth = rcMin.Width;

            bool isSqueezed = _lastSqueezedWidth > 0 && Math.Abs(rcMin.Width - _lastSqueezedWidth) <= GAP_TOLERANCE;

            if (isSqueezed)
            {
                originalWidth = rcMin.Width + _lastUsedWidth;
                if (_lastAlignLeft)
                    originalRelLeft = currentRelLeft - _lastUsedWidth;
            }


            int effectiveWidth = w;
            int totalUsedWidth = w + manualOffset;
            bool needAdjust = !isSqueezed || (totalUsedWidth != _lastUsedWidth) || (alignLeft != _lastAlignLeft);

            int targetWidth = originalWidth;
            int targetRelLeft = originalRelLeft;

            if (alignLeft)
            {


                targetRelLeft += effectiveWidth + manualOffset;

                targetWidth = originalWidth - effectiveWidth - manualOffset;

                x = originalRelLeft + manualOffset;
            }
            else
            {

                x = rcBar.Width - w - manualOffset;
                int maxTaskListWidth = x - originalRelLeft;
                targetWidth = maxTaskListWidth;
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
                    Rectangle rcMin = Rectangle.FromLTRB(rMin.left, rMin.top, rMin.right, rMin.bottom);
                    Rectangle rcBar = Rectangle.FromLTRB(rBar.left, rBar.top, rBar.right, rBar.bottom);

                    bool isVertical = rcBar.Height > rcBar.Width;

                    if (isVertical)
                    {

                         int currentRelTop = rcMin.Top - rcBar.Top;
                         int originalRelTop = currentRelTop;
                         if (_lastAlignLeft) originalRelTop = currentRelTop - _lastUsedHeight;
                         int originalHeight = rcMin.Height + _lastUsedHeight;

                         if (originalHeight > 0 && originalRelTop >= 0)
                            MoveWindow(_hMin, 0, originalRelTop, rcMin.Width, originalHeight, true);
                    }
                    else
                    {

                        int currentRelLeft = rcMin.Left - rcBar.Left;
                        int originalRelLeft = currentRelLeft;
                        if (_lastAlignLeft) originalRelLeft = currentRelLeft - _lastUsedWidth;
                        int originalWidth = rcMin.Width + _lastUsedWidth;

                        if (originalWidth > 0 && originalRelLeft >= 0)
                            MoveWindow(_hMin, originalRelLeft, 0, originalWidth, rcMin.Height, true);
                    }
                }
                _lastSqueezedWidth = -1;
                _lastSqueezedHeight = -1;
            }
        }
    }
}
