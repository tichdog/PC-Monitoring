using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PCMonitoring.src.UI.Wpf.Services
{
    public static class WindowThemeHelper
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyDarkTitleBar(Window window)
        {
            if (window == null) return;
            window.SourceInitialized += (_, __) => Apply(window);
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            {
                Apply(window);
            }
        }

        public static void Refresh(Window window)
        {
            if (window == null) return;
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
                Apply(window);
        }

        private static void Apply(Window window)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int value = SkinManager.Current?.PreferDarkTitleBar == true ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref value, sizeof(int));
            }
            catch { }
        }
    }
}
