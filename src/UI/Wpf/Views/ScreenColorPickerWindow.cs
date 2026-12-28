using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.Win32;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;

namespace PCMonitoring.src.UI.Wpf.Views
{
    /// <summary>
    /// Fullscreen transparent eyedropper. Reads the desktop pixel under the cursor with Win32 GetPixel.
    /// </summary>
    public sealed class ScreenColorPickerWindow : Window
    {
        private string? _result;

        private ScreenColorPickerWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            Topmost = true;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Cursor = Cursors.Cross;
            Title = "PC-Monitoring";
            var grid = new System.Windows.Controls.Grid { Background = Brushes.Transparent };
            Content = grid;

            PreviewMouseLeftButtonUp += (_, __) => Pick();
            KeyDown += (_, e) => { if (e.Key == Key.Escape) { _result = null; Close(); } };
            MouseRightButtonUp += (_, __) => { _result = null; Close(); };
        }

        private void Pick()
        {
            var cursor = MonitorHelper.GetCursorPosition();
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                uint color = GetPixel(dc, cursor.X, cursor.Y);
                if (color != 0xFFFFFFFF)
                {
                    int r = (int)(color & 0xFF);
                    int g = (int)((color >> 8) & 0xFF);
                    int b = (int)((color >> 16) & 0xFF);
                    _result = $"#{r:X2}{g:X2}{b:X2}";
                }
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, dc);
            }
            Close();
        }

        public static string? PickColor()
        {
            var w = new ScreenColorPickerWindow();
            w.ShowDialog();
            return w._result;
        }
    }
}
