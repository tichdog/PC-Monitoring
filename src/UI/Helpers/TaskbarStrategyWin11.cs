using System;
using System.Drawing;
using System.Windows.Forms;
using static LiteMonitor.src.UI.Helpers.NativeMethods;

namespace LiteMonitor.src.UI.Helpers
{
    /// <summary>



    /// </summary>
    public class TaskbarStrategyWin11 : ITaskbarStrategy
    {
        private readonly Form _form;

        public bool IsReady => true;

        public bool HasInternalLayout => false;

        public TaskbarStrategyWin11(Form form)
        {
            _form = form;
        }

        public void Attach(IntPtr taskbarHandle)
        {

            SetParent(_form.Handle, taskbarHandle);
            TaskbarWinHelper.ApplyChildWindowStyle(_form.Handle);
        }

        public void SetPosition(IntPtr taskbarHandle, int left, int top, int w, int h, int manualOffset, bool alignLeft)
        {




            IntPtr currentParent = GetParent(_form.Handle);
            bool isAttached = (currentParent == taskbarHandle);

            int finalX = left;
            int finalY = top;

            if (isAttached)
            {
                // [Fix #292] Use GetWindowRect for manual relative coordinate calculation
                // This avoids potential ScreenToClient drift issues on multi-monitor setups during startup
                // ScreenToClient relies on the window's internal state which might be unstable during init
                if (GetWindowRect(taskbarHandle, out RECT parentRect))
                {
                    finalX = left - parentRect.left;
                    finalY = top - parentRect.top;
                }
                else
                {
                    // Fallback mechanism
                    POINT pt = new POINT { X = left, Y = top };
                    ScreenToClient(taskbarHandle, ref pt);
                    finalX = pt.X;
                    finalY = pt.Y;
                }

                SetWindowPos(_form.Handle, IntPtr.Zero, finalX, finalY, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            else
            {

                IntPtr HWND_TOPMOST = (IntPtr)(-1);
                SetWindowPos(_form.Handle, HWND_TOPMOST, finalX, finalY, w, h, SWP_NOACTIVATE);
            }
        }

        public void Restore()
        {

        }

        public IntPtr GetExpectedParent(IntPtr taskbarHandle)
        {
            return taskbarHandle;
        }
    }
}
