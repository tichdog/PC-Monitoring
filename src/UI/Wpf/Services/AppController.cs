using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using PCMonitoring;
using PCMonitoring.src.Core;
using PCMonitoring.src.Core.Actions;
using PCMonitoring.src.Plugins;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.UI;
using PCMonitoring.src.UI.Wpf.ViewModels;
using SystemActions = PCMonitoring.src.UI.Helpers.SystemActions;
using PCMonitoring.src.UI.Wpf.Win32;
using PCMonitoring.src.WebServer;
using static PCMonitoring.src.UI.Wpf.Win32.NativeMethods;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace PCMonitoring.src.UI.Wpf.Services
{
    /// <summary>
    /// Application orchestrator replacing MainForm + UIController + MainFormBizHelper.
    /// </summary>
    public sealed class AppController : IDisposable
    {
        public static AppController? Current { get; private set; }

        public Settings Cfg { get; }
        public PanelController Panel { get; }
        public MainWindow MainWin { get; }
        public IntPtr MainWindowHandle => MainWin.Handle;
        public bool IsMenuOpen => _openMenu != null && _openMenu.IsOpen;

        private readonly TrayIconService _tray;
        private readonly LiteWebServer _web;
        private TaskbarWindow? _taskbarWindow;
        private CustomMonitorWindow? _customMonitorWindow;
        private ContextMenu? _openMenu;
        private readonly Dictionary<string, DateTime> _overheatStartTimes = new();
        private CancellationTokenSource? _displayChangeCts;
        private bool _disposed;

        public AppController(Settings cfg)
        {
            Current = this;
            WindowOpacity.EnsureRegistered();
            Cfg = cfg;
            Panel = new PanelController(cfg);
            MainWin = new MainWindow();
            MainWin.Attach(cfg, Panel, this);

            _tray = new TrayIconService();
            _tray.RightClick += () => ShowContextMenu(null, isTaskbar: false);
            _tray.LeftDoubleClick += () =>
            {
                if (MainWin.IsVisible && !MainWin.IsAutoHidden) MainWin.HideMainWindow();
                else MainWin.ShowMainWindow();
            };

            _web = new LiteWebServer(cfg);

            MainWin.TaskbarCreated += OnTaskbarCreated;
            MainWin.DisplayChanged += OnDisplayChanged;
            Panel.AfterTick += CheckTemperatureAlert;
            Panel.DeviceItemsChanged += () => { };
        }

        public void Start()
        {
            TrafficLogger.Load();
            HardwareHistoryLogger.Load();
            PluginManager.Instance.LoadPlugins(Path.Combine(AppContext.BaseDirectory, "resources", "plugins"));
            PluginManager.Instance.Start();

            _tray.Initialize(!Cfg.HideTrayIcon);

            Panel.ApplyTheme(Cfg.Skin);

            MainWin.Opacity = 0;
            MainWin.Show();
            MainWin.RestorePosition();
            MainWin.ApplyWindowState(applyOpacity: false);
            if (Cfg.HideMainForm) MainWin.HideWindow(false);
            else MainWin.PlayFadeIn(Cfg.Opacity);

            Panel.StartTimer();

            if (Cfg.CustomMonitor.Visible) OpenCustomMonitor(editMode: false);
            if (Cfg.ShowTaskbar) ToggleTaskbar(true);

            if (Cfg.WebServerEnabled)
            {
                if (!_web.Start(out string err))
                {
                    ShowNotification(
                        LanguageManager.T("App.WebServerErrorTitle"),
                        string.Format(LanguageManager.T("App.WebServerError"), err),
                        TrayNotificationKind.Error);
                }
            }

            MainWin.KeepVisible(3.0);
            _ = RunStartupChecksAsync();

            if (Cfg.TopMost)
            {
                _ = DelayedTopMostRefresh();
            }
        }

        private async Task DelayedTopMostRefresh()
        {
            try
            {
                await Task.Delay(3000);
                if (_disposed) return;
                await Application.Current.Dispatcher.InvokeAsync(() => MainWin.RefreshTopMost(Cfg.TopMost, forceReinsert: true));
            }
            catch { }
        }

        private async Task RunStartupChecksAsync()
        {
            try
            {
                if (HardwareMonitor.Instance != null)
                    await HardwareMonitor.Instance.SmartCheckDriver();
                await Application.Current.Dispatcher.InvokeAsync(ApplyWindowAttributes);
            }
            catch { }
        }

        // -----------------------------------------------------------------
        // Settings / layout application
        // -----------------------------------------------------------------

        public void ApplyAllSettings(bool autoStartChanged)
        {
            LanguageManager.Load(Cfg.Language);
            Cfg.SyncToLanguage();

            if (autoStartChanged) AutoStart.Set(Cfg.AutoStart);

            ApplyWindowAttributes();

            Panel.ApplyTheme(Cfg.Skin);
            _customMonitorWindow?.RefreshLanguageAndAppearance();
            MainWin.ApplyWindowState();
            ReloadTaskbar();

            ApplyMonitorLayout();
            ApplyWebServer();
            PluginManager.Instance.Reload(Cfg);
            ApplyVisibility();
        }

        public void ApplyLanguage()
        {
            LanguageManager.Load(Cfg.Language);
            Cfg.SyncToLanguage();
            Panel.ApplyTheme(Cfg.Skin);
            _customMonitorWindow?.RefreshLanguageAndAppearance();
            ReloadTaskbar();
        }

        public void SetDisplayMode(bool horizontal)
        {
            bool oldMode = Cfg.HorizontalMode;
            Cfg.HorizontalMode = horizontal;
            Cfg.Save();
            ApplyThemeAndLayout(wasHorizontal: oldMode);
        }

        public void ToggleLayoutMode()
        {
            bool oldMode = Cfg.HorizontalMode;
            Cfg.HorizontalMode = !oldMode;
            Cfg.Save();
            ApplyThemeAndLayout(wasHorizontal: oldMode);
        }

        public void ApplyThemeAndLayout(bool? wasHorizontal = null, bool retainData = false)
        {
            bool oldMode = wasHorizontal ?? Cfg.HorizontalMode;
            bool modeChanged = oldMode != Cfg.HorizontalMode;

            NativeMethods.RECT? oldRect = null;
            if (modeChanged && MainWin.IsVisible && MainWin.Handle != IntPtr.Zero)
            {
                oldRect = MonitorHelper.GetWindowRect(MainWin.Handle);
            }

            Panel.ApplyTheme(Cfg.Skin, retainData);
            _customMonitorWindow?.RefreshAppearance();
            ReloadTaskbar();

            if (modeChanged && oldRect.HasValue && MainWin.IsVisible && MainWin.Handle != IntPtr.Zero && oldRect.Value.Width > 0)
            {
                MainWin.UpdateLayout();
                var rect = MonitorHelper.GetWindowRect(MainWin.Handle);
                int cx = oldRect.Value.Left + oldRect.Value.Width / 2;
                int cy = oldRect.Value.Top + oldRect.Value.Height / 2;
                int x = cx - rect.Width / 2;
                int y = cy - rect.Height / 2;
                SetWindowPos(MainWin.Handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                MainWin.EnsureVisibleAndSavePosition();
            }
        }

        public bool IsMainPanelVisible => MainWin.IsVisible && !MainWin.IsAutoHidden;

        public void ToggleMainPanel()
        {
            if (IsMainPanelVisible) MainWin.HideMainWindow();
            else MainWin.ShowMainWindow();
        }

        public void ApplyWindowAttributes()
        {
            MainWin.ApplyWindowState();
            WindowOpacity.ApplyToOpenWindows(Cfg.Opacity);
            _customMonitorWindow?.SetTopMost(Cfg.TopMost);
        }

        public void ApplyMonitorLayout()
        {
            HardwareMonitor.Instance?.SyncDeviceMonitorItems();
            HardwareMonitor.Instance?.RefreshHardwareConfig();
            Panel.RebuildLayout();
            _customMonitorWindow?.RefreshFromSettings();
            ReloadTaskbar();
        }

        public void ApplyWebServer()
        {
            var server = LiteWebServer.Instance;
            if (server == null) return;

            bool shouldRun = Cfg.WebServerEnabled;
            bool isRunning = server.IsRunning;
            int targetPort = Cfg.WebServerPort;
            int currentPort = server.CurrentRunningPort;
            string targetPwd = Cfg.WebServerPassword;
            string currentPwd = server.CurrentPassword;

            if (shouldRun)
            {
                if (!isRunning || targetPort != currentPort || targetPwd != currentPwd)
                {
                    server.Stop();
                    if (!server.Start(out string err))
                    {
                        Debug.WriteLine("Failed to restart web server: " + err);
                    }
                }
            }
            else if (isRunning)
            {
                server.Stop();
            }
        }

        public void ApplyVisibility()
        {
            if (!Cfg.ShowTaskbar && Cfg.HideMainForm && Cfg.HideTrayIcon)
            {
                Cfg.HideTrayIcon = false;
                Cfg.Save();
            }

            _tray.SetVisible(!Cfg.HideTrayIcon);

            if (Cfg.HideMainForm)
            {
                MainWin.HideWindow(false);
            }
            else if (!MainWin.IsVisible)
            {
                MainWin.ShowWindow(false);
            }

            ToggleTaskbar(Cfg.ShowTaskbar);
        }

        public void ReloadTaskbar()
        {
            _taskbarWindow?.ReloadLayout();
        }

        public void ToggleTaskbar(bool show)
        {
            if (show)
            {
                if (_taskbarWindow != null)
                {
                    if (_taskbarWindow.TargetDevice != Cfg.TaskbarMonitorDevice)
                    {
                        _taskbarWindow.Close();
                        _taskbarWindow = null;
                    }
                }

                if (_taskbarWindow == null)
                {
                    _taskbarWindow = new TaskbarWindow(Cfg, Panel, this);
                    _taskbarWindow.Show();
                }
                else if (!_taskbarWindow.IsVisible)
                {
                    _taskbarWindow.Show();
                    _taskbarWindow.ReloadLayout();
                }
            }
            else if (_taskbarWindow != null)
            {
                _taskbarWindow.Close();
                _taskbarWindow = null;
            }
        }

        // -----------------------------------------------------------------
        // Menus / notifications
        // -----------------------------------------------------------------

        public void ShowContextMenu(PanelHit? hit, bool isTaskbar)
        {
            try
            {
                _openMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false);
            }
            catch { }
            _openMenu = null;

            var menu = MenuBuilderService.Build(this, hit, isTaskbar);
            menu.Placement = PlacementMode.MousePoint;
            menu.Closed += (_, __) =>
            {
                if (ReferenceEquals(_openMenu, menu)) _openMenu = null;
            };
            _openMenu = menu;
            menu.IsOpen = true;
        }

        public void ShowNotification(string title, string text, TrayNotificationKind kind = TrayNotificationKind.Info)
        {
            _tray.ShowBalloon(title, text, kind);
        }

        // -----------------------------------------------------------------
        // Double click actions
        // -----------------------------------------------------------------

        public void HandleMainDoubleClick()
        {
            switch (Cfg.MainFormDoubleClickAction)
            {
                case 1: SystemActions.OpenTaskManager(); break;
                case 2: OpenSettings(); break;
                case 3: OpenTrafficHistory(); break;
                case 4: OpenCleanMemory(); break;
                case 5: OpenWeb(); break;
                case 0:
                default: ToggleLayoutMode(); break;
            }
        }

        public void HandleTaskbarDoubleClick()
        {
            switch (Cfg.TaskbarDoubleClickAction)
            {
                case 1: SystemActions.OpenTaskManager(); break;
                case 2: OpenSettings(); break;
                case 3: OpenTrafficHistory(); break;
                case 4: OpenCleanMemory(); break;
                case 5: OpenWeb(); break;
                case 0:
                default:
                    if (MainWin.IsVisible && !MainWin.IsAutoHidden) MainWin.HideMainWindow();
                    else MainWin.ShowMainWindow();
                    break;
            }
        }

        // -----------------------------------------------------------------
        // Custom monitor ("My monitor")
        // -----------------------------------------------------------------

        public bool IsCustomMonitorOpen => _customMonitorWindow != null && _customMonitorWindow.IsVisible;

        public void OpenCustomMonitor(bool editMode = false)
        {
            if (_disposed) return;
            if (_customMonitorWindow == null)
            {
                _customMonitorWindow = new CustomMonitorWindow(Cfg, Panel, this);
                _customMonitorWindow.Closed += (_, __) => _customMonitorWindow = null;
            }
            Cfg.CustomMonitor.Visible = true;
            Cfg.Save();
            _customMonitorWindow.Open(editMode);
        }

        public void SaveCustomMonitorLayout()
        {
            OpenCustomMonitor(editMode: false);
            _customMonitorWindow?.SaveLayoutWithDialog();
        }

        public void LoadCustomMonitorLayout()
        {
            OpenCustomMonitor(editMode: false);
            _customMonitorWindow?.LoadLayoutWithDialog();
        }

        // -----------------------------------------------------------------
        // Windows and dialogs (legacy WinForms dialogs in this stage)
        // -----------------------------------------------------------------

        public void OpenSettings(string? page = null)
        {
            try
            {
                var vm = new SettingsViewModel(Cfg, this);
                if (!string.IsNullOrEmpty(page)) vm.SelectPage(page);
                var window = new SettingsWindow(vm);
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(LanguageManager.T("Menu.SettingsPanel") + ": " + ex.Message, "PC-Monitoring", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenTrafficHistory()
        {
            new TrafficHistoryWindow(Cfg).Show();
        }

        public void OpenHardwareTrend()
        {
            new HardwareTrendWindow(Cfg).Show();
        }

        public void OpenHardwareInfo()
        {
            new HardwareInfoWindow().Show();
        }

        public void OpenSpeedTest()
        {
            new SpeedTestWindow().Show();
        }

        public void OpenThemeEditor()
        {
            new ThemeEditorWindow().Show();
        }

        public void ApplyThemeFromEditor(string themeName)
        {
            Cfg.Skin = themeName;
            Cfg.Save();
            ApplyThemeAndLayout();
        }

        public void OpenAbout()
        {
            new AboutWindow().ShowDialog();
        }

        public async void OpenCleanMemory()
        {
            try
            {
                var window = new CleanMemoryWindow();
                await window.RunAsync();
            }
            catch { }
        }

        public void OpenWeb() => WebActions.OpenWebMonitor(Cfg);

        // -----------------------------------------------------------------
        // Alerts
        // -----------------------------------------------------------------

        private void CheckTemperatureAlert()
        {
            if (!Cfg.AlertTempEnabled)
            {
                _overheatStartTimes.Clear();
                return;
            }
            if ((DateTime.Now - Cfg.LastAlertTime).TotalMinutes < 3) return;

            int globalThreshold = Cfg.AlertTempThreshold;
            int diskThreshold = Math.Min(globalThreshold - 20, 60);

            var alertLines = new List<string>();
            string alertTitle = LanguageManager.T("Menu.AlertTemp");
            var mon = Panel.Mon;

            void Check(string key, float? val, int threshold, string label, string msgSuffix = "")
            {
                if (val.HasValue && val.Value >= threshold)
                {
                    if (!_overheatStartTimes.ContainsKey(key)) _overheatStartTimes[key] = DateTime.Now;
                    if ((DateTime.Now - _overheatStartTimes[key]).TotalSeconds >= 5)
                    {
                        alertLines.Add($"{label} {alertTitle}: {val.Value:F0}°C{msgSuffix}");
                    }
                }
                else if (_overheatStartTimes.ContainsKey(key))
                {
                    _overheatStartTimes.Remove(key);
                }
            }

            Check("CPU.Temp", mon.Get("CPU.Temp"), globalThreshold, LanguageManager.T("Short.CPU.Temp"));
            Check("GPU.Temp", mon.Get("GPU.Temp"), globalThreshold, LanguageManager.T("Short.GPU.Temp"));
            Check("MOBO.Temp", mon.Get("MOBO.Temp"), globalThreshold, LanguageManager.T("Short.MOBO.Temp"));
            Check("DISK.Temp", mon.Get("DISK.Temp"), diskThreshold, LanguageManager.T("Short.DISK.Temp"), $" (>{diskThreshold}°C)");

            if (alertLines.Count > 0)
            {
                string thresholdText = (alertLines.Count == 1 && alertLines[0].StartsWith("DISK"))
                    ? $"(>{diskThreshold}°C)"
                    : $"(>{globalThreshold}°C)";
                alertTitle += $" {thresholdText}";
                string bodyText = string.Join("\n", alertLines);
                ShowNotification(alertTitle, bodyText, TrayNotificationKind.Warning);
                Cfg.LastAlertTime = DateTime.Now;
            }
        }

        // -----------------------------------------------------------------
        // Win32 messages
        // -----------------------------------------------------------------

        private async void OnTaskbarCreated()
        {
            if (!Cfg.ShowTaskbar) return;
            try
            {
                await Task.Delay(3000);
                if (_disposed) return;
                await Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (!Cfg.ShowTaskbar) return;
                    ToggleTaskbar(false);
                    ToggleTaskbar(true);
                });
            }
            catch { }
        }

        private void OnDisplayChanged()
        {
            _displayChangeCts?.Cancel();
            _displayChangeCts = new CancellationTokenSource();
            var token = _displayChangeCts.Token;
            _ = Task.Delay(500, token).ContinueWith(t =>
            {
                if (t.IsCanceled || _disposed) return;
                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_disposed) return;
                    MainWin.RestorePosition();
                    _customMonitorWindow?.EnsureOnScreen();
                }));
            }, TaskScheduler.Default);
        }

        public void Exit()
        {
            try { Dispose(); } catch { }
            Application.Current?.Shutdown(0);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { Cfg.Save(); } catch { }
            try { TrafficLogger.Save(); } catch { }
            try { HardwareHistoryLogger.Save(); } catch { }
            try { _web.Stop(); } catch { }
            try { _displayChangeCts?.Cancel(); } catch { }
            try { _openMenu?.SetCurrentValue(ContextMenu.IsOpenProperty, false); } catch { }
            try
            {
                if (_customMonitorWindow != null)
                {
                    _customMonitorWindow.ForceClose();
                    _customMonitorWindow = null;
                }
            }
            catch { }
            try { _tray.Dispose(); } catch { }
            try { MainWin.AllowClose(); } catch { }
            try
            {
                if (_taskbarWindow != null)
                {
                    _taskbarWindow.Close();
                    _taskbarWindow = null;
                }
            }
            catch { }
            try { Panel.Dispose(); } catch { }
            if (ReferenceEquals(Current, this)) Current = null;
        }
    }
}

