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
using LiteMonitor;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.Plugins;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.UI;
using LiteMonitor.src.UI.Wpf.ViewModels;
using SystemActions = LiteMonitor.src.UI.Helpers.SystemActions;
using LiteMonitor.src.UI.Wpf.Win32;
using LiteMonitor.src.WebServer;
using static LiteMonitor.src.UI.Wpf.Win32.NativeMethods;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace LiteMonitor.src.UI.Wpf.Services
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
        private TaskbarForm? _taskbarForm;
        private ContextMenu? _openMenu;
        private readonly Dictionary<string, DateTime> _overheatStartTimes = new();
        private CancellationTokenSource? _displayChangeCts;
        private bool _disposed;

        public AppController(Settings cfg)
        {
            Current = this;
            Cfg = cfg;
            Panel = new PanelController(cfg);
            MainWin = new MainWindow();
            MainWin.Attach(cfg, Panel, this);
            Panel.DpiScaleProvider = () => MainWin.DpiScale;

            _tray = new TrayIconService();
            _tray.RightClick += () => ShowContextMenu(null, isTaskbar: false);
            _tray.LeftDoubleClick += () =>
            {
                if (MainWin.IsVisible) MainWin.HideMainWindow();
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

        public void ApplyWindowAttributes()
        {
            MainWin.ApplyWindowState();
        }

        public void ApplyMonitorLayout()
        {
            HardwareMonitor.Instance?.SyncDeviceMonitorItems();
            HardwareMonitor.Instance?.RefreshHardwareConfig();
            Panel.RebuildLayout();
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
            if (_taskbarForm != null && !_taskbarForm.IsDisposed)
            {
                _taskbarForm.ReloadLayout();
            }
        }

        public void ToggleTaskbar(bool show)
        {
            if (show)
            {
                if (_taskbarForm != null && !_taskbarForm.IsDisposed)
                {
                    if (_taskbarForm.TargetDevice != Cfg.TaskbarMonitorDevice)
                    {
                        _taskbarForm.Close();
                        _taskbarForm.Dispose();
                        _taskbarForm = null;
                    }
                }

                if (_taskbarForm == null || _taskbarForm.IsDisposed)
                {
                    _taskbarForm = new TaskbarForm(Cfg, Panel, this);
                    _taskbarForm.Show();
                }
                else if (!_taskbarForm.Visible)
                {
                    _taskbarForm.Show();
                    _taskbarForm.ReloadLayout();
                }
            }
            else if (_taskbarForm != null)
            {
                _taskbarForm.Close();
                _taskbarForm.Dispose();
                _taskbarForm = null;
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
                    if (MainWin.IsVisible) MainWin.HideMainWindow();
                    else MainWin.ShowMainWindow();
                    break;
            }
        }

        // -----------------------------------------------------------------
        // Windows and dialogs (legacy WinForms dialogs in this stage)
        // -----------------------------------------------------------------

        public void OpenSettings(string? page = null)
        {
            try
            {
                using var form = new LiteMonitor.src.UI.SettingsForm(Cfg, this);
                if (!string.IsNullOrEmpty(page)) form.SwitchPage(page);
                form.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(LanguageManager.T("Menu.SettingsPanel") + ": " + ex.Message, "LiteMonitor", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void OpenTrafficHistory()
        {
            foreach (System.Windows.Forms.Form f in System.Windows.Forms.Application.OpenForms)
            {
                if (f is TrafficHistoryForm) { f.Activate(); return; }
            }
            new TrafficHistoryForm(Cfg).Show();
        }

        public void OpenHardwareTrend()
        {
            foreach (System.Windows.Forms.Form f in System.Windows.Forms.Application.OpenForms)
            {
                if (f is HardwareTrendForm) { f.Activate(); return; }
            }
            new HardwareTrendForm(Cfg).Show();
        }

        public void OpenHardwareInfo()
        {
            new HardwareInfoForm().Show();
        }

        public void OpenSpeedTest()
        {
            new SpeedTestForm().Show();
        }

        public void OpenThemeEditor()
        {
            new LiteMonitor.ThemeEditor.ThemeEditorForm().Show();
        }

        public void ApplyThemeFromEditor(string themeName)
        {
            Cfg.Skin = themeName;
            Cfg.Save();
            ApplyThemeAndLayout();
        }

        public void OpenAbout()
        {
            using var f = new AboutForm();
            f.ShowDialog();
        }

        public async void OpenCleanMemory()
        {
            try
            {
                using var form = new CleanMemoryForm();
                await form.StartCleaningAsync();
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
                        alertLines.Add($"{label} {alertTitle}: рџ”Ґ{val.Value:F0}В°C{msgSuffix}");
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
            Check("DISK.Temp", mon.Get("DISK.Temp"), diskThreshold, LanguageManager.T("Short.DISK.Temp"), $" (>{diskThreshold}В°C)");

            if (alertLines.Count > 0)
            {
                string thresholdText = (alertLines.Count == 1 && alertLines[0].StartsWith("DISK"))
                    ? $"(>{diskThreshold}В°C)"
                    : $"(>{globalThreshold}В°C)";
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
                    if (!_disposed) MainWin.RestorePosition();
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
            try { _tray.Dispose(); } catch { }
            try
            {
                if (_taskbarForm != null && !_taskbarForm.IsDisposed)
                {
                    _taskbarForm.Close();
                    _taskbarForm.Dispose();
                }
            }
            catch { }
            try { Panel.Dispose(); } catch { }
            if (ReferenceEquals(Current, this)) Current = null;
        }
    }
}

