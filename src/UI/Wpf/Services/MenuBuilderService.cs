using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.Core.Actions;
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.UI;
using PCMonitoring.src.UI.Helpers;
using PCMonitoring.src.UI.Wpf.ViewModels;
using MessageBox = System.Windows.MessageBox;
using Brushes = System.Windows.Media.Brushes;

namespace PCMonitoring.src.UI.Wpf.Services
{
    public static class MenuBuilderService
    {
        private static readonly int[] PresetWidths = { 180, 200, 220, 240, 260, 280, 300, 360, 420, 480, 540, 600, 660, 720, 780, 840, 900, 960, 1020, 1080, 1140, 1200 };
        private static readonly (double Value, string Label)[] PresetScales =
        {
            (2.00, "200%"), (1.75, "175%"), (1.50, "150%"), (1.25, "125%"),
            (1.00, "100%"), (0.90, "90%"),  (0.85, "85%"),  (0.80, "80%"),
            (0.75, "75%"),  (0.70, "70%"),  (0.60, "60%"),  (0.50, "50%")
        };

        public static ContextMenu Build(AppController app, PanelHit? hit, bool isTaskbarMode)
        {
            var cfg = app.Cfg;
            var menu = new ContextMenu();

            void Add(UIElement item) => menu.Items.Add(item);
            void Sep() => menu.Items.Add(new Separator());

            MenuItem Item(string header, Action<MenuItem>? onClick = null, bool? isChecked = null, bool enabled = true)
            {
                var item = new MenuItem { Header = header, IsEnabled = enabled };
                if (isChecked.HasValue)
                {
                    item.IsCheckable = true;
                    item.IsChecked = isChecked.Value;
                }
                if (onClick != null)
                {
                    item.Click += (_, __) => onClick(item);
                }
                return item;
            }

            // ----- Hit-specific actions -----
            if (hit != null)
            {
                if (hit.Kind == PanelHitKind.Item && hit.Config != null)
                {
                    var cfgItem = cfg.MonitorItems.FirstOrDefault(x => x.Key.Equals(hit.Config.Key, StringComparison.OrdinalIgnoreCase)) ?? hit.Config;
                    string itemLabel = string.IsNullOrEmpty(hit.Label) ? cfgItem.Key : hit.Label;
                    Add(Item($"{LanguageManager.T("Menu.HideItem")}: {itemLabel}", _ =>
                    {
                        if (isTaskbarMode) cfgItem.VisibleInTaskbar = false;
                        else cfgItem.VisibleInPanel = false;
                        cfg.Save();
                        app.ApplyMonitorLayout();
                    }));

                    if (!cfg.HorizontalMode && !string.IsNullOrEmpty(hit.GroupKey))
                    {
                        Add(BuildToggleGroupTitleItem(app, cfg, hit.GroupKey, hit.GroupLabel));
                    }
                    Sep();
                }
                else if (hit.Kind == PanelHitKind.GroupTitle && !string.IsNullOrEmpty(hit.GroupKey))
                {
                    Add(BuildToggleGroupTitleItem(app, cfg, hit.GroupKey, hit.GroupLabel));
                    Sep();
                }
                else if (hit.Kind == PanelHitKind.MainTitle)
                {
                    Add(Item(LanguageManager.T("Menu.HideTitle"), _ =>
                    {
                        cfg.ShowMainTitle = false;
                        cfg.Save();
                        app.Panel.RebuildLayout();
                    }));
                    Sep();
                }
            }

            // ----- Show/hide main panel (independent of other monitor windows) -----
            if (!isTaskbarMode)
            {
                bool mainVisible = app.IsMainPanelVisible;
                Add(Item(LanguageManager.T(mainVisible ? "Menu.HideMainForm" : "Menu.ShowMainForm"), _ => app.ToggleMainPanel()));
                Sep();
            }

            Add(Item(LanguageManager.T("Menu.CleanMemory"), _ => app.OpenCleanMemory()));
            Sep();

            // ----- Display mode -----
            var modeRoot = Item(LanguageManager.T("Menu.DisplayMode"));
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.Vertical"), _ => app.SetDisplayMode(false), isChecked: !cfg.HorizontalMode));
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.Horizontal"), _ => app.SetDisplayMode(true), isChecked: cfg.HorizontalMode));
            modeRoot.Items.Add(new Separator());
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.TaskbarShow"), _ =>
            {
                cfg.ShowTaskbar = !cfg.ShowTaskbar;
                cfg.Save();
                app.ApplyVisibility();
            }, isChecked: cfg.ShowTaskbar));

            if (!cfg.HorizontalMode)
            {
                modeRoot.Items.Add(Item(LanguageManager.T("Menu.ShowTitle"), _ =>
                {
                    cfg.ShowMainTitle = !cfg.ShowMainTitle;
                    cfg.Save();
                    app.Panel.RebuildLayout();
                }, isChecked: cfg.ShowMainTitle));
            }

            if (cfg.HiddenGroupTitles.Count > 0)
            {
                modeRoot.Items.Add(Item($"{LanguageManager.T("Menu.ShowGroupTitle")} ({cfg.HiddenGroupTitles.Count})", _ =>
                {
                    cfg.HiddenGroupTitles.Clear();
                    cfg.Save();
                    app.Panel.RebuildLayout();
                }));
            }

            var topMost = Item(LanguageManager.T("Menu.TopMost"), item =>
            {
                cfg.TopMost = item.IsChecked;
                cfg.Save();
                app.ApplyWindowAttributes();
            }, isChecked: cfg.TopMost);

            modeRoot.Items.Add(Item(LanguageManager.T("Menu.WebServer"), _ => { }, enabled: true));
            // Replace the placeholder with a submenu:
            var webRoot = (MenuItem)modeRoot.Items[modeRoot.Items.Count - 1];
            webRoot.Items.Clear();
            var webEnable = Item(LanguageManager.T("Menu.Enable"), item =>
            {
                cfg.WebServerEnabled = item.IsChecked;
                cfg.Save();
                app.ApplyWebServer();
                if (cfg.WebServerEnabled)
                {
                    string msg = LanguageManager.T("Menu.WebServerTip");
                    if (MessageBox.Show(msg, "PC-Monitoring", MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK)
                    {
                        app.OpenWeb();
                    }
                }
            }, isChecked: cfg.WebServerEnabled);
            var webOpen = Item(LanguageManager.T("Menu.OpenWeb"), _ => app.OpenWeb(), enabled: cfg.WebServerEnabled);
            webRoot.Items.Add(webEnable);
            webRoot.Items.Add(webOpen);

            modeRoot.Items.Add(topMost);
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.AutoHide"), item =>
            {
                cfg.AutoHide = item.IsChecked;
                cfg.Save();
                app.ApplyWindowAttributes();
            }, isChecked: cfg.AutoHide));
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.ClampToScreen"), item =>
            {
                cfg.ClampToScreen = item.IsChecked;
                cfg.Save();
            }, isChecked: cfg.ClampToScreen));
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.ClickThrough"), item =>
            {
                cfg.ClickThrough = item.IsChecked;
                cfg.Save();
                app.ApplyWindowAttributes();
            }, isChecked: cfg.ClickThrough));
            modeRoot.Items.Add(new Separator());

            var opacityRoot = Item(LanguageManager.T("Menu.Opacity"));
            foreach (var val in WindowOpacity.Presets)
            {
                double local = val;
                opacityRoot.Items.Add(Item($"{local * 100:0}%", _ =>
                {
                    cfg.Opacity = local;
                    cfg.Save();
                    app.ApplyWindowAttributes();
                }, isChecked: Math.Abs(cfg.Opacity - local) < 0.01));
            }
            modeRoot.Items.Add(opacityRoot);

            var widthRoot = Item(LanguageManager.T("Menu.Width"));
            int currentW = cfg.HorizontalMode ? cfg.HorizontalWidth : cfg.PanelWidth;
            if (cfg.HorizontalMode)
            {
                widthRoot.Items.Add(Item(LanguageManager.T("Menu.Auto"), _ =>
                {
                    cfg.HorizontalWidth = 0;
                    cfg.Save();
                    app.ApplyThemeAndLayout(retainData: true);
                }, isChecked: currentW <= 0));
            }
            foreach (int w in PresetWidths)
            {
                int localW = w;
                widthRoot.Items.Add(Item($"{localW}px", _ =>
                {
                    if (cfg.HorizontalMode) cfg.HorizontalWidth = localW;
                    else cfg.PanelWidth = localW;
                    cfg.Save();
                    app.ApplyThemeAndLayout(retainData: true);
                }, isChecked: Math.Abs(currentW - localW) < 1));
            }
            modeRoot.Items.Add(widthRoot);

            var scaleRoot = Item(LanguageManager.T("Menu.Scale"));
            foreach (var (scale, label) in PresetScales)
            {
                double localScale = scale;
                scaleRoot.Items.Add(Item(label, _ =>
                {
                    cfg.UIScale = localScale;
                    cfg.Save();
                    app.ApplyThemeAndLayout(retainData: true);
                }, isChecked: Math.Abs(cfg.UIScale - localScale) < 0.01));
            }
            modeRoot.Items.Add(scaleRoot);
            modeRoot.Items.Add(new Separator());

            modeRoot.Items.Add(Item(LanguageManager.T("Menu.HideMainForm"), item =>
            {
                cfg.HideMainForm = item.IsChecked;
                cfg.Save();
                app.ApplyVisibility();
            }, isChecked: cfg.HideMainForm));
            modeRoot.Items.Add(Item(LanguageManager.T("Menu.HideTrayIcon"), item =>
            {
                cfg.HideTrayIcon = item.IsChecked;
                cfg.Save();
                app.ApplyVisibility();
            }, isChecked: cfg.HideTrayIcon));
            Add(modeRoot);

            // ----- Monitor items -----
            Add(BuildMonitorMenu(app, isTaskbarMode));

            // ----- Custom monitor ("My monitor") -----
            var customMonitorRoot = Item(LanguageManager.T("Menu.CustomMonitor"));
            customMonitorRoot.Items.Add(Item(LanguageManager.T("Menu.CustomMonitorOpen"), _ => app.OpenCustomMonitor(editMode: false)));
            customMonitorRoot.Items.Add(Item(LanguageManager.T("Menu.CustomMonitorEdit"), _ => app.OpenCustomMonitor(editMode: true)));
            customMonitorRoot.Items.Add(new Separator());
            customMonitorRoot.Items.Add(Item(LanguageManager.T("Menu.CustomMonitorSave"), _ => app.SaveCustomMonitorLayout()));
            customMonitorRoot.Items.Add(Item(LanguageManager.T("Menu.CustomMonitorLoad"), _ => app.LoadCustomMonitorLayout()));
            Add(customMonitorRoot);

            // ----- Themes -----
            var themeRoot = Item(LanguageManager.T("Menu.Theme"));
            themeRoot.Items.Add(Item(LanguageManager.T("Menu.ThemeEditor"), _ => app.OpenThemeEditor()));
            themeRoot.Items.Add(new Separator());
            foreach (var name in ThemeManager.GetAvailableThemes())
            {
                string localName = name;
                themeRoot.Items.Add(Item(localName, _ =>
                {
                    cfg.Skin = localName;
                    cfg.Save();
                    app.ApplyThemeAndLayout();
                }, isChecked: localName.Equals(cfg.Skin, StringComparison.OrdinalIgnoreCase)));
            }
            Add(themeRoot);
            Sep();

            Add(Item(LanguageManager.T("Menu.HardwareInfo"), _ => app.OpenHardwareInfo()));
            Sep();
            Add(Item(LanguageManager.T("Menu.SpeedTest"), _ => app.OpenSpeedTest()));
            Add(Item(LanguageManager.T("Menu.MonitorHistory"), _ => app.OpenHardwareTrend()));
            Add(Item(LanguageManager.T("Menu.Traffic"), _ => app.OpenTrafficHistory()));
            Sep();

            var settings = Item(LanguageManager.T("Menu.SettingsPanel"), _ => app.OpenSettings());
            settings.FontWeight = FontWeights.Bold;
            Add(settings);
            Sep();

            // ----- Language -----
            var langRoot = Item(LanguageManager.T("Menu.Language"));
            string langDir = Path.Combine(AppContext.BaseDirectory, "resources", "lang");
            if (Directory.Exists(langDir))
            {
                foreach (var file in Directory.EnumerateFiles(langDir, "*.json"))
                {
                    string code = Path.GetFileNameWithoutExtension(file);
                    langRoot.Items.Add(Item(code.ToUpperInvariant(), _ =>
                    {
                        cfg.Language = code;
                        cfg.Save();
                        app.ApplyLanguage();
                    }, isChecked: cfg.Language.Equals(code, StringComparison.OrdinalIgnoreCase)));
                }
            }
            Add(langRoot);
            Sep();

            Add(Item(LanguageManager.T("Menu.AutoStart"), item =>
            {
                cfg.AutoStart = item.IsChecked;
                cfg.Save();
                AutoStart.Set(cfg.AutoStart);
            }, isChecked: cfg.AutoStart));

            // ----- More -----
            var moreRoot = Item(LanguageManager.T("Menu.More"));
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.ActionTaskMgr"), _ => SystemActions.OpenTaskManager()));
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.RestartExplorer"), _ => SystemActions.RestartExplorer()));
            moreRoot.Items.Add(new Separator());
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.RefreshIcons"), _ => SystemActions.RefreshIconCache()));
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.CleanTemp"), async _ => await SystemActions.CleanTempFilesAsync()));
            moreRoot.Items.Add(new Separator());
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.PreventSleep"), _ =>
            {
                SystemActions.TogglePreventSleep();
            }, isChecked: SystemActions.IsPreventSleep));
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.TurnOffMonitor"), _ => SystemActions.TurnOffMonitor(app.MainWindowHandle)));
            var shutdownRoot = Item(LanguageManager.T("Menu.ScheduledShutdown"));
            foreach (int m in new[] { 5, 10, 15, 30, 45 })
            {
                int mins = m;
                shutdownRoot.Items.Add(Item($"{mins} {LanguageManager.T("Menu.MinutesLater")}", _ => SystemActions.ScheduleShutdown(mins * 60)));
            }
            foreach (int h in new[] { 1, 2, 3, 4, 5, 6, 8, 10, 12, 24 })
            {
                int hours = h;
                shutdownRoot.Items.Add(Item($"{hours} {LanguageManager.T("Menu.HoursLater")}", _ => SystemActions.ScheduleShutdown(hours * 3600)));
            }
            shutdownRoot.Items.Add(new Separator());
            shutdownRoot.Items.Add(Item(LanguageManager.T("Menu.CancelShutdown"), _ => SystemActions.ScheduleShutdown(0)));
            moreRoot.Items.Add(shutdownRoot);
            moreRoot.Items.Add(new Separator());
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.Feedback"), _ => SystemActions.OpenUrl("https://github.com/tichdog/PC-Monitoring/issues")));
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.About"), _ => app.OpenAbout()));
            moreRoot.Items.Add(new Separator());
            moreRoot.Items.Add(Item(LanguageManager.T("Menu.RestartApp"), _ => SystemActions.RestartApplication()));
            Add(moreRoot);
            Sep();

            Add(Item(LanguageManager.T("Menu.Exit"), _ => app.Exit()));
            return menu;
        }

        private static MenuItem BuildToggleGroupTitleItem(AppController app, Settings cfg, string groupKey, string groupLabel)
        {
            bool groupHidden = cfg.HiddenGroupTitles.Any(g => g.Equals(groupKey, StringComparison.OrdinalIgnoreCase));
            string label = string.IsNullOrEmpty(groupLabel) ? groupKey : groupLabel;
            string key = groupHidden ? "Menu.ShowGroupTitle" : "Menu.HideGroupTitle";
            var item = new MenuItem { Header = $"{LanguageManager.T(key)}: {label}" };
            item.Click += (_, __) =>
            {
                cfg.HiddenGroupTitles.RemoveAll(g => g.Equals(groupKey, StringComparison.OrdinalIgnoreCase));
                if (!groupHidden) cfg.HiddenGroupTitles.Add(groupKey);
                cfg.Save();
                app.Panel.RebuildLayout();
            };
            return item;
        }

        private static bool IsHardwareItem(string key)
        {
            return (key.Contains("Clock") || key.Contains("Power") ||
                    key.Contains("Fan") || key.Contains("Pump")) && !key.Contains("BAT");
        }

        private static MenuItem BuildMonitorMenu(AppController app, bool isTaskbarMode)
        {
            var cfg = app.Cfg;
            var monitorRoot = new MenuItem { Header = LanguageManager.T("Menu.MonitorItemDisplay") };

            monitorRoot.Items.Add(new MenuItem
            {
                Header = LanguageManager.T("Menu.Plugins"),
                Command = new RelayCommand(() => app.OpenSettings("Plugins"))
            });
            monitorRoot.Items.Add(new Separator());

            void CheckAndRemind(string name)
            {
                if (cfg.MaxLimitTipShown) return;
                string template = LanguageManager.T("Menu.MaxLimitReminder");
                string msg = string.Format(template, name);
                cfg.MaxLimitTipShown = true;
                cfg.Save();
                if (MessageBox.Show(msg, LanguageManager.T("Menu.Calibration"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    app.OpenSettings("System");
                }
            }

            string ResolveLabel(MonitorItemConfig item)
            {
                string resolved = MetricLabelResolver.ResolveLabel(item);
                if (!string.IsNullOrEmpty(resolved)) return resolved;
                string def = LanguageManager.T(UIUtils.Intern("Items." + item.Key));
                if (def.StartsWith("Items.")) def = item.Key;
                if (def.StartsWith("DASH.") && def.Contains('.'))
                {
                    int lastDot = def.LastIndexOf('.');
                    if (lastDot >= 0) def = def.Substring(lastDot + 1);
                }
                return def;
            }

            string ResolveShort(MonitorItemConfig item)
            {
                string resolved = MetricLabelResolver.ResolveShortLabel(item);
                if (!string.IsNullOrEmpty(resolved) && resolved != " ") return resolved;
                string s = LanguageManager.T(UIUtils.Intern("Short." + item.Key));
                return s.StartsWith("Short.") ? item.Key : s;
            }

            if (isTaskbarMode)
            {
                var sortedItems = cfg.MonitorItems.OrderBy(x => x.TaskbarSortIndex).ToList();
                foreach (var conf in sortedItems)
                {
                    string full = ResolveLabel(conf);
                    string shortName = ResolveShort(conf);
                    var item = new MenuItem
                    {
                        Header = $"{full} ({shortName})",
                        IsCheckable = true,
                        IsChecked = conf.VisibleInTaskbar,
                        ToolTip = IsHardwareItem(conf.Key) ? LanguageManager.T("Menu.CalibrationTip") : null
                    };
                    var localConf = conf;
                    item.Click += (_, __) =>
                    {
                        localConf.VisibleInTaskbar = item.IsChecked;
                        cfg.Save();
                        app.ApplyMonitorLayout();
                        if (item.IsChecked && IsHardwareItem(localConf.Key)) CheckAndRemind(ResolveLabel(localConf));
                    };
                    monitorRoot.Items.Add(item);
                }
            }
            else
            {
                var sortedItems = cfg.MonitorItems.OrderBy(x => x.SortIndex).ToList();
                var groups = sortedItems.GroupBy(x => x.UIGroup).ToList();
                var toggleGroups = new HashSet<string> { "DISK", "NET", "DATA" };

                MenuItem CreateItemMenu(MonitorItemConfig conf)
                {
                    var item = new MenuItem
                    {
                        Header = ResolveLabel(conf),
                        IsCheckable = true,
                        IsChecked = conf.VisibleInPanel,
                        ToolTip = IsHardwareItem(conf.Key) ? LanguageManager.T("Menu.CalibrationTip") : null
                    };
                    item.Click += (_, __) =>
                    {
                        conf.VisibleInPanel = item.IsChecked;
                        cfg.Save();
                        app.ApplyMonitorLayout();
                        if (item.IsChecked && IsHardwareItem(conf.Key)) CheckAndRemind(ResolveLabel(conf));
                    };
                    return item;
                }

                foreach (var g in groups)
                {
                    string gName = LanguageManager.T(UIUtils.Intern("Groups." + g.Key));
                    if (cfg.GroupAliases.TryGetValue(g.Key, out var alias) && !string.IsNullOrEmpty(alias)) gName = alias;

                    if (g.Key == "BAT")
                    {
                        var batRoot = new MenuItem { Header = gName };
                        foreach (var conf in g) batRoot.Items.Add(CreateItemMenu(conf));
                        monitorRoot.Items.Add(batRoot);
                    }
                    else if (toggleGroups.Contains(g.Key))
                    {
                        var groupItem = new MenuItem
                        {
                            Header = gName,
                            IsCheckable = true,
                            IsChecked = g.Any(x => x.VisibleInPanel)
                        };
                        var groupItems = g.ToList();
                        groupItem.Click += (_, __) =>
                        {
                            foreach (var conf in groupItems) conf.VisibleInPanel = groupItem.IsChecked;
                            cfg.Save();
                            app.ApplyMonitorLayout();
                        };
                        monitorRoot.Items.Add(groupItem);
                    }
                    else
                    {
                        var header = new MenuItem
                        {
                            Header = gName,
                            IsEnabled = false,
                            Foreground = Brushes.Gray
                        };
                        monitorRoot.Items.Add(header);
                        foreach (var conf in g) monitorRoot.Items.Add(CreateItemMenu(conf));
                    }
                    monitorRoot.Items.Add(new Separator());
                }

                if (monitorRoot.Items.Count > 0 && monitorRoot.Items[^1] is Separator)
                {
                    monitorRoot.Items.RemoveAt(monitorRoot.Items.Count - 1);
                }
            }

            return monitorRoot;
        }
    }
}
