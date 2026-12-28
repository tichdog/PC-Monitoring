using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;

namespace LiteMonitor
{
    internal static class Program
    {

        private static Mutex? _mutex = null;

        [STAThread]
        static void Main()
        {
            // =================================================================

            // =================================================================
            bool createNew;
            string mutexName;

            try
            {

                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;

                if (string.IsNullOrEmpty(exePath))
                {
                    mutexName = "Global\\LiteMonitor_SingleInstance_Mutex_UniqueKey";
                }
                else
                {
                    string appFolderPath = Path.GetDirectoryName(exePath);

                    string sanitizedPath = appFolderPath?.ToLower()
                                                        .Replace('\\', '_')
                                                        .Replace(':', '_')
                                                        .Replace('/', '_')
                                                        .Replace(' ', '_');



                    string baseName = $"Global\\LiteMonitor_SingleInstance_{sanitizedPath}_Mutex";
                    if (baseName.Length > 250)
                    {

                         baseName = $"Global\\LiteMonitor_SingleInstance_{sanitizedPath.GetHashCode()}_Mutex";
                    }

                    mutexName = baseName;
                }

                _mutex = new Mutex(true, mutexName, out createNew);
            }
            catch (Exception ex)
            {

                // LogCrash(ex, "Mutex_Creation_Failed");


                mutexName = "Global\\LiteMonitor_SingleInstance_Mutex_UniqueKey";
                _mutex = new Mutex(true, mutexName, out createNew);
            }

            if (!createNew)
            {
                return;
            }

            // =================================================================

            // =================================================================

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += Application_ThreadException;


            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            // =================================================================

            // =================================================================
            try
            {

                ApplicationConfiguration.Initialize();
                if (!DriverInstaller.CheckPawnIOBeforeHardware(Settings.Load()))
                {
                    return;
                }

                Application.Run(new MainForm());
            }
            finally
            {
                // =================================================================



                // =================================================================
                try
                {
                    FpsCounter.ForceKillZombies();
                }
                catch { }


                if (_mutex != null)
                {
                    _mutex.ReleaseMutex();
                }
            }
        }


        static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            LogCrash(e.Exception, "UI_Thread");
        }

        static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            LogCrash(e.ExceptionObject as Exception, "Background_Thread");
        }


        static void LogCrash(Exception? ex, string source)
        {
            if (ex == null) return;

            try
            {

                string logPath = Path.Combine(AppContext.BaseDirectory, "LiteMonitor_Error.log");

                string errorMsg = "==================================================\n" +
                                  $"[Time]: {DateTime.Now}\n" +
                                  $"[Source]: {source}\n" +
                                  $"[Message]: {ex.Message}\n" +
                                  $"[Stack]:\n{ex.StackTrace}\n" +
                                  "==================================================\n\n";

                File.AppendAllText(logPath, errorMsg);


                MessageBox.Show($"Критическая ошибка программы!\nЖурнал ошибок сохранён в: {logPath}\n\nПричина: {ex.Message}",
                                "LiteMonitor — критическая ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {

            }
        }
    }
}
