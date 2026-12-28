using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.UI.Helpers
{
    public static class SystemActions
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const int SHCNF_IDLIST = 0x0000;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        private const int HWND_BROADCAST = 0xffff;
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_MONITORPOWER = 0xF170;
        private const int MONITOR_OFF = 2;

        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        private static void NotifyShellUpdate()
        {
            SendMessageTimeout((IntPtr)HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "ShellState", SMTO_ABORTIFHUNG, 2000, out _);
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
        }

        public static void RefreshIconCache()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ie4uinit.exe", "-show") { CreateNoWindow = true, UseShellExecute = false });
                NotifyShellUpdate();
            }
            catch (Exception ex)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.RefreshIconsError"), ex.Message), LanguageManager.T("Menu.More"), UiMessageKind.Error);
            }
        }

        public static async Task CleanTempFilesAsync()
        {
            long freedBytes = 0;
            int count = 0;
            string? error = null;
            await Task.Run(() =>
            {
                var tempPath = Path.GetTempPath();
                try
                {
                    var dir = new DirectoryInfo(tempPath);
                    foreach (var file in dir.GetFiles())
                    {
                        try { long size = file.Length; file.Delete(); freedBytes += size; count++; } catch { }
                    }
                    foreach (var subDir in dir.GetDirectories())
                    {
                        try { subDir.Delete(true); } catch { }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
            });

            if (error != null)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.CleanTempError"), error), LanguageManager.T("Menu.CleanTemp"), UiMessageKind.Error);
                return;
            }

            string sizeStr;
            if (freedBytes > 1024 * 1024 * 1024) sizeStr = $"{freedBytes / 1024.0 / 1024 / 1024:F2} GB";
            else if (freedBytes > 1024 * 1024) sizeStr = $"{freedBytes / 1024.0 / 1024:F2} MB";
            else sizeStr = $"{freedBytes / 1024.0:F2} KB";

            string message = string.Format(LanguageManager.T("System.CleanTempDone"), count, sizeStr);
            UiDialogs.ShowMessage(message, LanguageManager.T("Menu.CleanTemp"), UiMessageKind.Info);
        }

        public static void OpenTaskManager()
        {
            try { Process.Start(new ProcessStartInfo("taskmgr") { UseShellExecute = true }); }
            catch (Exception ex)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.TaskManagerError"), ex.Message), LanguageManager.T("Menu.More"), UiMessageKind.Error);
            }
        }

        public static void RestartExplorer()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c taskkill /f /im explorer.exe & start explorer.exe",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch (Exception ex)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.RestartExplorerError"), ex.Message), LanguageManager.T("Menu.More"), UiMessageKind.Error);
            }
        }

        public static void TurnOffMonitor(IntPtr ownerHandle)
        {
            Task.Delay(500).ContinueWith(_ => SendMessage(ownerHandle, WM_SYSCOMMAND, SC_MONITORPOWER, MONITOR_OFF));
        }

        public static bool IsPreventSleep { get; private set; }

        public static void TogglePreventSleep()
        {
            IsPreventSleep = !IsPreventSleep;
            if (IsPreventSleep) SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
            else SetThreadExecutionState(ES_CONTINUOUS);
        }

        public static void RestartApplication()
        {
            PCMonitoring.src.UI.Wpf.Services.SystemRestart.Restart();
        }

        public static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.OpenUrlError"), ex.Message), LanguageManager.T("Menu.More"), UiMessageKind.Error);
            }
        }

        public static void ScheduleShutdown(int seconds)
        {
            try
            {
                if (seconds <= 0)
                    Process.Start(new ProcessStartInfo("shutdown", "-a") { CreateNoWindow = true, UseShellExecute = false });
                else
                    Process.Start(new ProcessStartInfo("shutdown", $"-s -t {seconds}") { CreateNoWindow = true, UseShellExecute = false });
            }
            catch (Exception ex)
            {
                UiDialogs.ShowMessage(string.Format(LanguageManager.T("System.ShutdownError"), ex.Message), LanguageManager.T("Menu.More"), UiMessageKind.Error);
            }
        }
    }
}
