using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.UI.Wpf.Services;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace PCMonitoring
{
    public partial class App : Application
    {
        private Mutex? _mutex;
        private AppController? _controller;
        private bool _singleInstance;
        private bool _mutexReleased;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            try { WindowOpacity.EnsureRegistered(); } catch { }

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

                UiDialogs.ShowMessageHandler = (text, title, kind) =>
                {
                    RunOnUi(() => MessageBox.Show(text, title, MessageBoxButton.OK, kind switch
                    {
                        UiMessageKind.Warning => MessageBoxImage.Warning,
                        UiMessageKind.Error => MessageBoxImage.Error,
                        UiMessageKind.Question => MessageBoxImage.Question,
                        _ => MessageBoxImage.Information
                    }));
                };
                UiDialogs.ConfirmHandler = (text, title) =>
                {
                    return RunOnUiResult(() => MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
                };
                UiDialogs.ShowDownloadHandler = (context, settings) =>
                {
                    return RunOnUiResult(() =>
                    {
                        var window = new DownloadWindow(context, settings);
                        window.ShowDialog();
                        return window.Success;
                    });
                };

                if (!DriverInstaller.CheckPawnIOBeforeHardware(cfg))
                {
                    Shutdown(0);
                    return;
                }

                _controller = new AppController(cfg);
                MainWindow = _controller.MainWin;
                _controller.Start();
            }
            catch (Exception ex)
            {
                LogCrash(ex, "Startup");
                Shutdown(1);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _controller?.Dispose(); } catch { }
            try { FpsCounter.ForceKillZombies(); } catch { }

            ReleaseMutexInternal();

            _mutex?.Dispose();
            _mutex = null;

            base.OnExit(e);
        }

        public static void ReleaseSingleInstance()
        {
            (Current as App)?.ReleaseMutexInternal();
        }

        private void ReleaseMutexInternal()
        {
            if (_mutexReleased || !_singleInstance || _mutex == null) return;
            try
            {
                _mutex.ReleaseMutex();
                _mutexReleased = true;
            }
            catch { }
        }

        private bool AcquireSingleInstance()
        {
            try
            {
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
                string mutexName;
                if (string.IsNullOrEmpty(exePath))
                {
                    mutexName = "Global\\PC-Monitoring_SingleInstance_Mutex_UniqueKey";
                }
                else
                {
                    string appFolderPath = Path.GetDirectoryName(exePath) ?? "";
                    string sanitizedPath = appFolderPath.ToLower()
                        .Replace('\\', '_')
                        .Replace(':', '_')
                        .Replace('/', '_')
                        .Replace(' ', '_');
                    mutexName = $"Global\\PC-Monitoring_SingleInstance_{sanitizedPath}_Mutex";
                    if (mutexName.Length > 250)
                    {
                        mutexName = $"Global\\PC-Monitoring_SingleInstance_{sanitizedPath.GetHashCode()}_Mutex";
                    }
                }
                _mutex = new Mutex(true, mutexName, out _singleInstance);
            }
            catch
            {
                try
                {
                    _mutex = new Mutex(true, "Global\\PC-Monitoring_SingleInstance_Mutex_UniqueKey", out _singleInstance);
                }
                catch
                {
                    _singleInstance = false;
                }
            }
            return _singleInstance;
        }

        private static void RunOnUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) action();
            else dispatcher.Invoke(action);
        }

        private static T RunOnUiResult<T>(Func<T> func)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) return func();
            return dispatcher.Invoke(func);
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
                string logPath = Path.Combine(AppContext.BaseDirectory, "PC-Monitoring_Error.log");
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
