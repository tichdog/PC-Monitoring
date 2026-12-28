using System;
using System.Diagnostics;
using PCMonitoring.src.WebServer;
using PCMonitoring.src.SystemServices;

namespace PCMonitoring.src.Core.Actions
{
    public static class WebActions
    {
        public static void OpenWebMonitor(Settings cfg)
        {

            int port = 0;

            if (LiteWebServer.Instance != null && LiteWebServer.Instance.IsRunning)
            {
                port = LiteWebServer.Instance.CurrentRunningPort;
            }


            if (port <= 0 && cfg != null)
            {
                port = cfg.WebServerPort;
            }

            if (port > 0)
            {
                string host = "localhost";

                if (HardwareMonitor.Instance != null)
                {
                    string ip = HardwareMonitor.Instance.GetNetworkIP();
                    if (!string.IsNullOrEmpty(ip) && ip != "0.0.0.0" && ip != "127.0.0.1")
                    {
                        host = ip;
                    }
                }

                string url = $"http://{host}:{port}";
                try
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch (Exception ex)
                {

                    if (host != "localhost")
                    {
                         try
                         {
                             Process.Start(new ProcessStartInfo($"http://localhost:{port}") { UseShellExecute = true });
                         }
                         catch { }
                    }
                    Debug.WriteLine("Не удалось открыть веб-мониторинг: " + ex.Message);
                }
            }
        }
    }
}
