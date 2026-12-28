using System;
using System.Diagnostics;
using System.Windows;
using Application = System.Windows.Application;

namespace LiteMonitor.src.UI.Wpf.Services
{
    public static class SystemRestart
    {
        public static void Restart()
        {
            try
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                }
            }
            catch { }
            Application.Current?.Shutdown(0);
        }
    }
}
