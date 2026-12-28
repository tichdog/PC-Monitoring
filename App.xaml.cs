using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.UI.Wpf.Services;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace LiteMonitor
{
    public partial class App : Application
    {
        private Mutex? _mutex;
        private MainForm? _legacyMain;
        private bool _singleInstance;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            if (!AcquireSingleInstance())
            {
                Shutdown(0);
                return;
            }

            try
            {
                var cfg = Settings.Load();
                EnsureLanguage(cfg);
                LanguageManager.Load(cfg.Language);

                if (!DriverInstaller.CheckPawnIOBeforeHardware(cfg))
                {
                    Shutdown(0);
                    return;
                }

                // Transitional stage: WPF owns application lifecycle, tray and exception handling,
                // while the legacy WinForms main panel is still shown until stage 3 replaces it.
                MainWindow = new MainWindow();
                MainWindow.Show();
                MainWindow.Hide();

                _legacyMain = new MainForm();
                _legacyMain.FormClosed += (_, __) => Shutdown(0);
                _legacyMain.Show();
            }
            catch (Exception ex)
            {
                LogCrash(ex, "Startup");
                Shutdown(1);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { FpsCounter.ForceKillZombies(); } catch { }

            try
            {
                if (_singleInstance && _mutex != null)
                {
                    _mutex.ReleaseMutex();
                }
            }
            catch { }

            _mutex?.Dispose();
            _mutex = null;

            base.OnExit(e);
        }

        private bool AcquireSingleInstance()
        {
            try
            {
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
                string mutexName;
                if (string.IsNullOrEmpty(exePath))
                {
                    mutexName = "Global\\LiteMonitor_SingleInstance_Mutex_UniqueKey";
                }
                else
                {
                    string appFolderPath = Path.GetDirectoryName(exePath) ?? "";
                    string sanitizedPath = appFolderPath.ToLower()
                        .Replace('\\', '_')
                        .Replace(':', '_')
                        .Replace('/', '_')
                        .Replace(' ', '_');
                    mutexName = $"Global\\LiteMonitor_SingleInstance_{sanitizedPath}_Mutex";
                    if (mutexName.Length > 250)
                    {
                        mutexName = $"Global\\LiteMonitor_SingleInstance_{sanitizedPath.GetHashCode()}_Mutex";
                    }
                }
                _mutex = new Mutex(true, mutexName, out _singleInstance);
            }
            catch
            {
                try
                {
                    _mutex = new Mutex(true, "Global\\LiteMonitor_SingleInstance_Mutex_UniqueKey", out _singleInstance);
                }
                catch
                {
                    _singleInstance = false;
                }
            }
            return _singleInstance;
        }

        private static void EnsureLanguage(Settings cfg)
        {
            if (string.IsNullOrEmpty(cfg.Language))
            {
                string sysLang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                string langPath = Path.Combine(AppContext.BaseDirectory, "resources", "lang", $"{sysLang}.json");
                cfg.Language = File.Exists(langPath) ? sysLang : "ru";
            }
            else
            {
                string configuredLangPath = Path.Combine(AppContext.BaseDirectory, "resources", "lang", $"{cfg.Language}.json");
                if (!File.Exists(configuredLangPath)) cfg.Language = "ru";
            }
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogCrash(e.Exception, "UI_Thread");
            e.Handled = true;
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            LogCrash(e.ExceptionObject as Exception, "Background_Thread");
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            LogCrash(e.Exception, "Task");
            e.SetObserved();
        }

        private static void LogCrash(Exception? ex, string source)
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

                string title = LanguageManager.T("App.CrashTitle");
                string template = LanguageManager.T("App.CrashMessage");
                string text = string.Format(template, logPath, ex.Message);
                MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
        }
    }
}
