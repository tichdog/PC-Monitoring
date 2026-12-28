using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.UI;
using LiteMonitor.src.UI.Helpers;
using System.Collections.Generic;
using System.Diagnostics;
using LiteMonitor.src.SystemServices.InfoService;

namespace LiteMonitor
{
    public static class MenuManager
    {
        /// <summary>

        /// </summary>
        public static ContextMenuStrip Build(MainForm form, Settings cfg, UIController? ui, string targetPage = null, UIController.HitResult? hit = null)
        {
            var menu = new ContextMenuStrip();

            bool isTaskbarMode = targetPage == "Taskbar";

            if (hit != null)
            {
                if (hit.Kind == UIController.HitKind.Item && hit.Config != null)
                {
                    var cfgItem = cfg.MonitorItems.FirstOrDefault(x => x.Key.Equals(hit.Config.Key, StringComparison.OrdinalIgnoreCase)) ?? hit.Config;
                    string itemLabel = string.IsNullOrEmpty(hit.Label) ? cfgItem.Key : hit.Label;
                    var hideItem = new ToolStripMenuItem($"{LanguageManager.T("Menu.HideItem")}: {itemLabel}");
                    hideItem.Click += (_, __) =>
                    {
                        if (isTaskbarMode) cfgItem.VisibleInTaskbar = false;
                        else cfgItem.VisibleInPanel = false;
                        cfg.Save();
                        if (ui != null) AppActions.ApplyMonitorLayout(ui, form, rebuildMenus: false);
                        else form.Invalidate();
                    };
                    menu.Items.Add(hideItem);

                    if (!cfg.HorizontalMode && !string.IsNullOrEmpty(hit.GroupKey))
                    {
                        bool groupHidden = cfg.HiddenGroupTitles.Any(g => g.Equals(hit.GroupKey, StringComparison.OrdinalIgnoreCase));
                        string groupLabel = string.IsNullOrEmpty(hit.GroupLabel) ? hit.GroupKey : hit.GroupLabel;
                        string key = groupHidden ? "Menu.ShowGroupTitle" : "Menu.HideGroupTitle";
                        var toggleGroupTitle = new ToolStripMenuItem($"{LanguageManager.T(key)}: {groupLabel}");
                        toggleGroupTitle.Click += (_, __) =>
                        {
                            cfg.HiddenGroupTitles.RemoveAll(g => g.Equals(hit.GroupKey, StringComparison.OrdinalIgnoreCase));
                            if (!groupHidden) cfg.HiddenGroupTitles.Add(hit.GroupKey);
                            cfg.Save();
                            ui?.RebuildLayout();
                            form.Invalidate();
                        };
                        menu.Items.Add(toggleGroupTitle);
                    }
                    menu.Items.Add(new ToolStripSeparator());
                }
                else if (hit.Kind == UIController.HitKind.GroupTitle && !string.IsNullOrEmpty(hit.GroupKey))
                {
                    bool groupHidden = cfg.HiddenGroupTitles.Any(g => g.Equals(hit.GroupKey, StringComparison.OrdinalIgnoreCase));
                    string groupLabel = string.IsNullOrEmpty(hit.GroupLabel) ? hit.GroupKey : hit.GroupLabel;
                    string key = groupHidden ? "Menu.ShowGroupTitle" : "Menu.HideGroupTitle";
                    var toggleGroupTitle = new ToolStripMenuItem($"{LanguageManager.T(key)}: {groupLabel}");
                    toggleGroupTitle.Click += (_, __) =>
                    {
                        cfg.HiddenGroupTitles.RemoveAll(g => g.Equals(hit.GroupKey, StringComparison.OrdinalIgnoreCase));
                        if (!groupHidden) cfg.HiddenGroupTitles.Add(hit.GroupKey);
                        cfg.Save();
                        ui?.RebuildLayout();
                        form.Invalidate();
                    };
                    menu.Items.Add(toggleGroupTitle);
                    menu.Items.Add(new ToolStripSeparator());
                }
                else if (hit.Kind == UIController.HitKind.MainTitle)
                {
                    var hideTitle = new ToolStripMenuItem(LanguageManager.T("Menu.HideTitle"));
                    hideTitle.Click += (_, __) =>
                    {
                        cfg.ShowMainTitle = false;
                        cfg.Save();
                        ui?.RebuildLayout();
                        form.Invalidate();
                    };
                    menu.Items.Add(hideTitle);
                    menu.Items.Add(new ToolStripSeparator());
                }
            }

            // ==================================================================================

            // ==================================================================================


            var cleanMem = new ToolStripMenuItem(LanguageManager.T("Menu.CleanMemory"));
            cleanMem.Image = Properties.Resources.CleanMem;
            cleanMem.Click += (_, __) => form.CleanMemory();
            menu.Items.Add(cleanMem);
            menu.Items.Add(new ToolStripSeparator());


            var topMost = new ToolStripMenuItem(LanguageManager.T("Menu.TopMost"))
            {
                Checked = cfg.TopMost,
                CheckOnClick = true
            };
            topMost.CheckedChanged += (_, __) =>
            {
                cfg.TopMost = topMost.Checked;
                cfg.Save();

                AppActions.ApplyWindowAttributes(cfg, form);
            };
            // menu.Items.Add(topMost); // Moved to DisplayMode
            // menu.Items.Add(new ToolStripSeparator());


            var modeRoot = new ToolStripMenuItem(LanguageManager.T("Menu.DisplayMode"));

            var vertical = new ToolStripMenuItem(LanguageManager.T("Menu.Vertical"))
            {
                Checked = !cfg.HorizontalMode
            };
            var horizontal = new ToolStripMenuItem(LanguageManager.T("Menu.Horizontal"))
            {
                Checked = cfg.HorizontalMode
            };


            void SetMode(bool isHorizontal)
            {
                cfg.HorizontalMode = isHorizontal;
                cfg.Save();

                AppActions.ApplyThemeAndLayout(cfg, ui, form);
            }

            vertical.Click += (_, __) => SetMode(false);
            horizontal.Click += (_, __) => SetMode(true);

            modeRoot.DropDownItems.Add(vertical);
            modeRoot.DropDownItems.Add(horizontal);
            modeRoot.DropDownItems.Add(new ToolStripSeparator());


            var taskbarMode = new ToolStripMenuItem(LanguageManager.T("Menu.TaskbarShow"))
            {
                Checked = cfg.ShowTaskbar
            };

            taskbarMode.Click += (_, __) =>
            {
                cfg.ShowTaskbar = !cfg.ShowTaskbar;

                cfg.Save();

                AppActions.ApplyVisibility(cfg, form);
            };

            modeRoot.DropDownItems.Add(taskbarMode);

            if (!cfg.HorizontalMode)
            {
                var showTitle = new ToolStripMenuItem(LanguageManager.T("Menu.ShowTitle"))
                {
                    Checked = cfg.ShowMainTitle,
                    CheckOnClick = true
                };
                showTitle.CheckedChanged += (_, __) =>
                {
                    cfg.ShowMainTitle = showTitle.Checked;
                    cfg.Save();
                    ui?.RebuildLayout();
                    form.Invalidate();
                };
                modeRoot.DropDownItems.Add(showTitle);
            }

            if (cfg.HiddenGroupTitles.Count > 0)
            {
                var showGroupTitles = new ToolStripMenuItem($"{LanguageManager.T("Menu.ShowGroupTitle")} ({cfg.HiddenGroupTitles.Count})");
                showGroupTitles.Click += (_, __) =>
                {
                    cfg.HiddenGroupTitles.Clear();
                    cfg.Save();
                    ui?.RebuildLayout();
                    form.Invalidate();
                };
                modeRoot.DropDownItems.Add(showGroupTitles);
            }


            // =========================================================

            // =========================================================
            var itemWeb = new ToolStripMenuItem(LanguageManager.T("Menu.WebServer"));


            var itemWebEnable = new ToolStripMenuItem(LanguageManager.T("Menu.Enable"))
            {
                Checked = cfg.WebServerEnabled,
                CheckOnClick = true
            };


            var itemWebOpen = new ToolStripMenuItem(LanguageManager.T("Menu.OpenWeb"));
            itemWebOpen.Enabled = cfg.WebServerEnabled;


            itemWebEnable.CheckedChanged += (s, e) =>
            {

                cfg.WebServerEnabled = itemWebEnable.Checked;
                cfg.Save();


                AppActions.ApplyWebServer(cfg);


                itemWebOpen.Enabled = cfg.WebServerEnabled;


                if (cfg.WebServerEnabled)
                {
                    string msg = LanguageManager.T("Menu.WebServerTip");
                    if (MessageBox.Show(msg, "LiteMonitor", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                    {
                        itemWebOpen.PerformClick();
                    }
                }
            };


            itemWebOpen.Click += (s, e) =>
            {
                WebActions.OpenWebMonitor(cfg);
            };

            itemWeb.ToolTipText = LanguageManager.T("Menu.WebServerTip");

            itemWeb.DropDownItems.Add(itemWebEnable);
            itemWeb.DropDownItems.Add(itemWebOpen);

            modeRoot.DropDownItems.Add(itemWeb);

            modeRoot.DropDownItems.Add(new ToolStripSeparator());
            // =========================================================



            var autoHide = new ToolStripMenuItem(LanguageManager.T("Menu.AutoHide"))
            {
                Checked = cfg.AutoHide,
                CheckOnClick = true
            };
            autoHide.CheckedChanged += (_, __) =>
            {
                cfg.AutoHide = autoHide.Checked;
                cfg.Save();

                AppActions.ApplyWindowAttributes(cfg, form);
            };

            // Move TopMost here
            modeRoot.DropDownItems.Add(topMost);
            modeRoot.DropDownItems.Add(autoHide);


            var clampItem = new ToolStripMenuItem(LanguageManager.T("Menu.ClampToScreen"))
            {
                Checked = cfg.ClampToScreen,
                CheckOnClick = true
            };
            clampItem.CheckedChanged += (_, __) =>
            {
                cfg.ClampToScreen = clampItem.Checked;
                cfg.Save();
            };
            modeRoot.DropDownItems.Add(clampItem);


            var clickThrough = new ToolStripMenuItem(LanguageManager.T("Menu.ClickThrough"))
            {
                Checked = cfg.ClickThrough,
                CheckOnClick = true
            };
            clickThrough.CheckedChanged += (_, __) =>
            {
                cfg.ClickThrough = clickThrough.Checked;
                cfg.Save();

                AppActions.ApplyWindowAttributes(cfg, form);
            };
            modeRoot.DropDownItems.Add(clickThrough);

            modeRoot.DropDownItems.Add(new ToolStripSeparator());





            var opacityRoot = new ToolStripMenuItem(LanguageManager.T("Menu.Opacity"));
            double[] presetOps = { 1.0, 0.95, 0.9, 0.85, 0.8, 0.75, 0.7, 0.6, 0.5, 0.4, 0.3 };

            // [Optimization] Shared handler to avoid closure per item
            EventHandler onOpacityClick = (s, e) =>
            {
                if (s is ToolStripMenuItem item && item.Tag is double val)
                {
                    cfg.Opacity = val;
                    cfg.Save();
                    AppActions.ApplyWindowAttributes(cfg, form);
                }
            };

            foreach (var val in presetOps)
            {
                var item = new ToolStripMenuItem($"{val * 100:0}%")
                {
                    Checked = Math.Abs(cfg.Opacity - val) < 0.01,
                    Tag = val
                };
                item.Click += onOpacityClick;
                opacityRoot.DropDownItems.Add(item);
            }
            modeRoot.DropDownItems.Add(opacityRoot);


            var widthRoot = new ToolStripMenuItem(LanguageManager.T("Menu.Width"));
            int[] presetWidths = { 180, 200, 220, 240, 260, 280, 300, 360, 420, 480, 540, 600, 660, 720, 780, 840, 900, 960, 1020, 1080, 1140, 1200 };
            int currentW = cfg.HorizontalMode ? cfg.HorizontalWidth : cfg.PanelWidth;

            // [Optimization] Shared handler
            EventHandler onWidthClick = (s, e) =>
            {
                if (s is ToolStripMenuItem item && item.Tag is int w)
                {
                    if (cfg.HorizontalMode) cfg.HorizontalWidth = w;
                    else cfg.PanelWidth = w;
                    cfg.Save();
                    AppActions.ApplyThemeAndLayout(cfg, ui, form, retainData: true);
                }
            };

            if (cfg.HorizontalMode)
            {
                widthRoot.DropDownItems.Add(new ToolStripMenuItem(LanguageManager.T("Menu.Auto"))
                {
                    Checked = currentW <= 0,
                    Tag = 0
                });
                widthRoot.DropDownItems[widthRoot.DropDownItems.Count - 1].Click += onWidthClick;
            }

            foreach (var w in presetWidths)
            {
                var item = new ToolStripMenuItem($"{w}px")
                {
                    Checked = Math.Abs(currentW - w) < 1,
                    Tag = w
                };
                item.Click += onWidthClick;
                widthRoot.DropDownItems.Add(item);
            }
            modeRoot.DropDownItems.Add(widthRoot);


            var scaleRoot = new ToolStripMenuItem(LanguageManager.T("Menu.Scale"));
            (double val, string key)[] presetScales =
            {
                (2.00, "200%"), (1.75, "175%"), (1.50, "150%"), (1.25, "125%"),
                (1.00, "100%"), (0.90, "90%"),  (0.85, "85%"),  (0.80, "80%"),
                (0.75, "75%"),  (0.70, "70%"),  (0.60, "60%"),  (0.50, "50%")
            };

            double currentScale = cfg.UIScale;

            // [Optimization] Shared handler
            EventHandler onScaleClick = (s, e) =>
            {
                if (s is ToolStripMenuItem item && item.Tag is double scale)
                {
                    cfg.UIScale = scale;
                    cfg.Save();
                    AppActions.ApplyThemeAndLayout(cfg, ui, form, retainData: true);
                }
            };

            foreach (var (scale, label) in presetScales)
            {
                var item = new ToolStripMenuItem(label)
                {
                    Checked = Math.Abs(currentScale - scale) < 0.01,
                    Tag = scale
                };
                item.Click += onScaleClick;
                scaleRoot.DropDownItems.Add(item);
            }

            modeRoot.DropDownItems.Add(scaleRoot);
            modeRoot.DropDownItems.Add(new ToolStripSeparator());




            var hideMainForm = new ToolStripMenuItem(LanguageManager.T("Menu.HideMainForm"))
            {
                Checked = cfg.HideMainForm,
                CheckOnClick = true
            };

            hideMainForm.CheckedChanged += (_, __) =>
            {
                cfg.HideMainForm = hideMainForm.Checked;
                cfg.Save();

                AppActions.ApplyVisibility(cfg, form);
            };
            modeRoot.DropDownItems.Add(hideMainForm);



            var hideTrayIcon = new ToolStripMenuItem(LanguageManager.T("Menu.HideTrayIcon"))
            {
                Checked = cfg.HideTrayIcon,
                CheckOnClick = true
            };

            hideTrayIcon.CheckedChanged += (_, __) =>
            {



                cfg.HideTrayIcon = hideTrayIcon.Checked;
                cfg.Save();

                AppActions.ApplyVisibility(cfg, form);
            };
            modeRoot.DropDownItems.Add(hideTrayIcon);
            menu.Items.Add(modeRoot);



           // ==================================================================================

            // ==================================================================================


            var monitorRoot = MenuMonitorHelper.Build(form, cfg, ui, isTaskbarMode);
            menu.Items.Add(monitorRoot);

            // ==================================================================================

            // ==================================================================================


            var themeRoot = new ToolStripMenuItem(LanguageManager.T("Menu.Theme"));

            var themeEditor = new ToolStripMenuItem(LanguageManager.T("Menu.ThemeEditor"));
            themeEditor.Image = Properties.Resources.ThemeIcon;
            themeEditor.Click += (_, __) => new ThemeEditor.ThemeEditorForm().Show();
            themeRoot.DropDownItems.Add(themeEditor);
            themeRoot.DropDownItems.Add(new ToolStripSeparator());

            foreach (var name in ThemeManager.GetAvailableThemes())
            {
                var item = new ToolStripMenuItem(name)
                {
                    Checked = name.Equals(cfg.Skin, StringComparison.OrdinalIgnoreCase)
                };

                item.Click += (_, __) =>
                {
                    cfg.Skin = name;
                    cfg.Save();

                    AppActions.ApplyThemeAndLayout(cfg, ui, form);
                };
                themeRoot.DropDownItems.Add(item);
            }
            menu.Items.Add(themeRoot);
            menu.Items.Add(new ToolStripSeparator());



            var btnHardware = new ToolStripMenuItem(LanguageManager.T("Menu.HardwareInfo"));
            btnHardware.Image = Properties.Resources.HardwareInfo;
            btnHardware.Click += (s, e) =>
            {


                var form = new HardwareInfoForm();
                form.Show();
            };
            menu.Items.Add(btnHardware);


            menu.Items.Add(new ToolStripSeparator());



            var speedWindow = new ToolStripMenuItem(LanguageManager.T("Menu.Speedtest"));
            speedWindow.Image = Properties.Resources.NetworkIcon;
            speedWindow.Click += (_, __) =>
            {
                var f = new SpeedTestForm();
                f.Show();
            };
            menu.Items.Add(speedWindow);



            var trendItem = new ToolStripMenuItem(LanguageManager.T("Menu.MonitorHistory"));
            trendItem.Image = Properties.Resources.MonitorHistory;
            trendItem.Click += (_, __) =>
            {
                foreach (Form openForm in Application.OpenForms)
                {
                    if (openForm is HardwareTrendForm)
                    {
                        openForm.Activate();
                        return;
                    }
                }

                var trendForm = new HardwareTrendForm(cfg);
                trendForm.Show();
            };
            menu.Items.Add(trendItem);



            var trafficItem = new ToolStripMenuItem(LanguageManager.T("Menu.Traffic"));
            trafficItem.Image = Properties.Resources.TrafficIcon;
            trafficItem.Click += (_, __) =>
            {
                var formHistory = new TrafficHistoryForm(cfg);
                formHistory.Show();
            };
            menu.Items.Add(trafficItem);
            menu.Items.Add(new ToolStripSeparator());
             // =================================================================

            // =================================================================
            var itemSettings = new ToolStripMenuItem(LanguageManager.T("Menu.SettingsPanel"));
            itemSettings.Image = Properties.Resources.Settings;



            itemSettings.Font = new Font(itemSettings.Font, FontStyle.Bold);

            itemSettings.Click += (_, __) =>
            {
                try
                {

                    using (var f = new LiteMonitor.src.UI.SettingsForm(cfg, ui, form))
                    {
                        if (!string.IsNullOrEmpty(targetPage)) f.SwitchPage(targetPage);
                        f.ShowDialog(form);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Не удалось открыть панель настроек: " + ex.Message);
                }
            };
            menu.Items.Add(itemSettings);

            menu.Items.Add(new ToolStripSeparator());



            var langRoot = new ToolStripMenuItem(LanguageManager.T("Menu.Language"));
            string langDir = Path.Combine(AppContext.BaseDirectory, "resources/lang");

            if (Directory.Exists(langDir))
            {
                // [Optimization] Shared handler
                EventHandler onLangClick = (s, e) =>
                {
                    if (s is ToolStripMenuItem item && item.Tag is string code)
                    {
                        cfg.Language = code;
                        cfg.Save();
                        AppActions.ApplyLanguage(cfg, ui, form);
                    }
                };

                foreach (var file in Directory.EnumerateFiles(langDir, "*.json"))
                {
                    string code = Path.GetFileNameWithoutExtension(file);

                    var item = new ToolStripMenuItem(code.ToUpper())
                    {
                        Checked = cfg.Language.Equals(code, StringComparison.OrdinalIgnoreCase),
                        Tag = code
                    };
                    item.Click += onLangClick;

                    langRoot.DropDownItems.Add(item);
                }
            }

            menu.Items.Add(langRoot);
            menu.Items.Add(new ToolStripSeparator());


            var autoStart = new ToolStripMenuItem(LanguageManager.T("Menu.AutoStart"))
            {
                Checked = cfg.AutoStart,
                CheckOnClick = true
            };
            autoStart.CheckedChanged += (_, __) =>
            {
                cfg.AutoStart = autoStart.Checked;
                cfg.Save();

                AppActions.ApplyAutoStart(cfg);
            };
            menu.Items.Add(autoStart);



            var moreRoot = new ToolStripMenuItem(LanguageManager.T("Menu.More"));


            var itemTaskMgr = new ToolStripMenuItem(LanguageManager.T("Menu.ActionTaskMgr"));
            itemTaskMgr.Click += (_, __) => SystemActions.OpenTaskManager();
            moreRoot.DropDownItems.Add(itemTaskMgr);


            var itemRestartExp = new ToolStripMenuItem(LanguageManager.T("Menu.RestartExplorer"));
            itemRestartExp.Click += (_, __) => SystemActions.RestartExplorer();
            moreRoot.DropDownItems.Add(itemRestartExp);

            moreRoot.DropDownItems.Add(new ToolStripSeparator());


            var itemRefreshIcons = new ToolStripMenuItem(LanguageManager.T("Menu.RefreshIcons"));
            itemRefreshIcons.Click += (_, __) => SystemActions.RefreshIconCache();
            moreRoot.DropDownItems.Add(itemRefreshIcons);


            var itemCleanTemp = new ToolStripMenuItem(LanguageManager.T("Menu.CleanTemp"));
            itemCleanTemp.Click += async (_, __) => await SystemActions.CleanTempFilesAsync();
            moreRoot.DropDownItems.Add(itemCleanTemp);

            moreRoot.DropDownItems.Add(new ToolStripSeparator());


            var itemNoSleep = new ToolStripMenuItem(LanguageManager.T("Menu.PreventSleep"))
            {
                Checked = SystemActions.IsPreventSleep,
                CheckOnClick = true
            };
            itemNoSleep.Click += (_, __) =>
            {
                SystemActions.TogglePreventSleep();
                itemNoSleep.Checked = SystemActions.IsPreventSleep;
            };
            moreRoot.DropDownItems.Add(itemNoSleep);


            var itemOffScreen = new ToolStripMenuItem(LanguageManager.T("Menu.TurnOffMonitor"));
            itemOffScreen.Click += (_, __) => SystemActions.TurnOffMonitor(form.Handle);
            moreRoot.DropDownItems.Add(itemOffScreen);


            var itemShutdown = new ToolStripMenuItem(LanguageManager.T("Menu.ScheduledShutdown"));

            void AddShutdownItem(string label, int seconds)
            {
                var sub = new ToolStripMenuItem(label);
                sub.Click += (_, __) => SystemActions.ScheduleShutdown(seconds);
                itemShutdown.DropDownItems.Add(sub);
            }

            int[] minutes = { 5, 10, 15, 30, 45 };
            foreach (var m in minutes)
            {
                AddShutdownItem(m +" " +LanguageManager.T("Menu.MinutesLater"), m * 60);
            }

            int[] hours = { 1, 2, 3, 4, 5, 6, 8, 10 , 12, 24 };
            foreach (var h in hours)
            {
                AddShutdownItem(h + " " + LanguageManager.T("Menu.HoursLater"), h * 3600);
            }

            itemShutdown.DropDownItems.Add(new ToolStripSeparator());
            AddShutdownItem(LanguageManager.T("Menu.CancelShutdown"), 0);

            moreRoot.DropDownItems.Add(itemShutdown);

            moreRoot.DropDownItems.Add(new ToolStripSeparator());

            var itemFeedback = new ToolStripMenuItem(LanguageManager.T("Menu.Feedback"));
            itemFeedback.Click += (_, __) => SystemActions.OpenUrl("https://github.com/tichdog/LiteMonitorRu/issues");
            moreRoot.DropDownItems.Add(itemFeedback);

            var itemAbout = new ToolStripMenuItem(LanguageManager.T("Menu.About"));
            itemAbout.Click += (_, __) =>
            {
                using (var f = new AboutForm())
                {
                    f.ShowDialog(form);
                }
            };
            moreRoot.DropDownItems.Add(itemAbout);

            moreRoot.DropDownItems.Add(new ToolStripSeparator());

            var itemRestartApp = new ToolStripMenuItem(LanguageManager.T("Menu.RestartApp"));
            itemRestartApp.Click += (_, __) => SystemActions.RestartApplication();
            moreRoot.DropDownItems.Add(itemRestartApp);

            menu.Items.Add(moreRoot);
            menu.Items.Add(new ToolStripSeparator());



            var itemExit = new ToolStripMenuItem(LanguageManager.T("Menu.Exit"));
            itemExit.Click += (_, __) => form.Close();
            menu.Items.Add(itemExit);

            return menu;
        }
    }
}
