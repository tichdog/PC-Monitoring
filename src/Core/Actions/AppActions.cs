using System;
using System.Drawing;
using System.Windows.Forms;
using LiteMonitor.src.UI;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.WebServer;
using LiteMonitor.src.Plugins;
using System.Linq;
using System.Collections.Generic;

namespace LiteMonitor.src.Core.Actions
{
    /// <summary>



    /// </summary>
    public static class AppActions
    {


        public static void ApplyAllSettings(Settings cfg, MainForm mainForm, UIController ui, bool applyAutoStart = false)
        {


            bool wasHorizontal = ui.IsLayoutHorizontal;


            ApplyLanguage(cfg, null, mainForm);



            if (applyAutoStart) ApplyAutoStart(cfg);
            ApplyWindowAttributes(cfg, mainForm);


            ApplyThemeAndLayout(cfg, ui, mainForm, wasHorizontal);


            ApplyMonitorLayout(ui, mainForm);
            ApplyTaskbarStyle(cfg, ui);


            ApplyWebServer(cfg);


            PluginManager.Instance.Reload(cfg);


            ApplyVisibility(cfg, mainForm);
        }


        // =============================================================

        // =============================================================

        public static void ApplyLanguage(Settings cfg, UIController? ui, MainForm form)
        {

            LanguageManager.Load(cfg.Language);


            cfg.SyncToLanguage();


            ui?.ApplyTheme(cfg.Skin);


            form.RebuildMenus();


            ReloadTaskbarWindows();
        }

        public static void ApplyAutoStart(Settings cfg)
        {
            AutoStart.Set(cfg.AutoStart);
        }

        // =============================================================

        // =============================================================

        public static void ApplyWindowAttributes(Settings cfg, MainForm form)
        {

            if (form.TopMost != cfg.TopMost) form.TopMost = cfg.TopMost;
            form.RefreshTopMost(forceReinsert: true);


            form.SetClickThrough(cfg.ClickThrough);


            if (cfg.AutoHide) form.InitAutoHideTimer();
            else form.StopAutoHideTimer();


            if (Math.Abs(form.Opacity - cfg.Opacity) > 0.01)
                form.Opacity = Math.Clamp(cfg.Opacity, 0.1, 1.0);


            form.RebuildMenus();
        }

        // =============================================================

        // =============================================================

        public static void ApplyVisibility(Settings cfg, MainForm form)
        {


            if (!cfg.ShowTaskbar && cfg.HideMainForm && cfg.HideTrayIcon)
            {

                cfg.HideTrayIcon = false;

            }




            if (cfg.HideTrayIcon) form.HideTrayIcon();
            else form.ShowTrayIcon();



            if (cfg.HideMainForm) form.Hide();
            else form.Show();


            form.ToggleTaskbar(cfg.ShowTaskbar);



            form.RebuildMenus();
        }

        // =============================================================

        // =============================================================

        public static void ApplyThemeAndLayout(Settings cfg, UIController? ui, MainForm form, bool? wasHorizontal = null, bool retainData = false)
        {


            bool oldMode = wasHorizontal ?? (ui?.IsLayoutHorizontal ?? cfg.HorizontalMode);
            bool modeChanged = (oldMode != cfg.HorizontalMode);

            Point? center = null;
            if (modeChanged && form.Visible && form.WindowState == FormWindowState.Normal)
            {
                center = new Point(form.Left + form.Width / 2, form.Top + form.Height / 2);
            }


            ui?.ApplyTheme(cfg.Skin, retainData);


            //ui?.RebuildLayout();


            form.RebuildMenus();
            ReloadTaskbarWindows();


            if (center.HasValue)
            {
                form.ApplyRoundedCorners();
                form.Location = new Point(center.Value.X - form.Width / 2, center.Value.Y - form.Height / 2);
                form.EnsureVisibleAndSavePos();
            }
        }

        // =============================================================

        // =============================================================

        public static void ApplyMonitorLayout(UIController? ui, MainForm form, bool rebuildMenus = true)
        {
            HardwareMonitor.Instance?.SyncDeviceMonitorItems();
            HardwareMonitor.Instance?.RefreshHardwareConfig();

            ui?.RebuildLayout();



            if (rebuildMenus)
            {
                form.RebuildMenus();
            }


            ReloadTaskbarWindows();
        }

        // =============================================================

        // =============================================================

        public static void ApplyTaskbarStyle(Settings cfg, UIController? ui)
        {


            ReloadTaskbarWindows();


            ui?.ApplyTheme(cfg.Skin);
        }

        // =============================================================

        // =============================================================
        public static void ApplyWebServer(Settings cfg)
        {
            var server = LiteWebServer.Instance;
            if (server != null)
            {
                bool shouldRun = cfg.WebServerEnabled;
                bool isRunning = server.IsRunning;
                int targetPort = cfg.WebServerPort;
                int currentPort = server.CurrentRunningPort;
                string targetPwd = cfg.WebServerPassword;
                string currentPwd = server.CurrentPassword;

                if (shouldRun)
                {

                    if (!isRunning || targetPort != currentPort || targetPwd != currentPwd)
                    {
                        server.Stop();
                        if (!server.Start(out string err))
                        {
                            System.Diagnostics.Debug.WriteLine("Не удалось перезапустить веб-сервер: " + err);
                        }
                    }
                }
                else
                {

                    if (isRunning)
                    {
                        server.Stop();
                    }
                }
            }
        }


        private static void ReloadTaskbarWindows()
        {

            var targets = Application.OpenForms.OfType<TaskbarForm>().ToList();
            foreach (var tf in targets)
            {
                tf.ReloadLayout();
            }
        }
    }
}
