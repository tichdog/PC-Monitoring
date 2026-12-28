using System;
using System.Diagnostics;
using System.Windows;
using Application = System.Windows.Application;

namespace PCMonitoring.src.UI.Wpf.Services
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
                    App.ReleaseSingleInstance();
                    Process.Start(new ProcessStartInfo(exe)
                    {
                        UseShellExecute = false,
                        WorkingDirectory = System.IO.Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory
                    });
                }
            }
            catch { }
            Application.Current?.Shutdown(0);
        }
    }
}
