using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.UI.Helpers;

namespace LiteMonitor.src.UI.Helpers
{
    /// <summary>


    /// </summary>
    public static class MenuMonitorHelper
    {
        public static ToolStripMenuItem Build(MainForm form, Settings cfg, UIController? ui, bool isTaskbarMode)
        {
            var monitorRoot = new ToolStripMenuItem(LanguageManager.T("Menu.MonitorItemDisplay"));


            var pluginMgr = new ToolStripMenuItem("🧩 " + LanguageManager.T("Menu.Plugins"));
            pluginMgr.Click += (_, __) =>
            {
                try
                {
                    using (var f = new LiteMonitor.src.UI.SettingsForm(cfg, ui, form))
                    {
                        f.SwitchPage("Plugins");
                        f.ShowDialog(form);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Не удалось открыть настройки: " + ex.Message);
                }
            };
            monitorRoot.DropDownItems.Add(pluginMgr);
            monitorRoot.DropDownItems.Add(new ToolStripSeparator());


            void CheckAndRemind(string name)
            {
                if (cfg.MaxLimitTipShown) return;

                string msg = $"Первый запуск: {name}.\n\nРекомендуется задать фактическое максимальное значение, чтобы полоса прогресса отображалась точнее.\n\nПерейти в настройки сейчас?\n\nПри выборе «Нет» подсказка больше не появится, а программа будет автоматически определять максимум при высокой нагрузке (например, в играх).";

                cfg.MaxLimitTipShown = true;
                cfg.Save();

                if (MessageBox.Show(msg, "Настройка LiteMonitor", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try
                    {
                        using (var f = new LiteMonitor.src.UI.SettingsForm(cfg, ui, form))
                        {
                            f.SwitchPage("System");
                            f.ShowDialog(form);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось открыть панель настроек: " + ex.Message);
                    }
                }
            }


            bool IsHardwareItem(string key)
            {
                return (key.Contains("Clock") || key.Contains("Power") ||
                       key.Contains("Fan") || key.Contains("Pump")) && !key.Contains("BAT");
            }

            // [Optimization] Shared handler for Taskbar items
            EventHandler onTaskbarItemCheck = (s, e) =>
            {
                if (s is ToolStripMenuItem item && item.Tag is MonitorItemConfig conf)
                {
                    conf.VisibleInTaskbar = item.Checked;
                    cfg.Save();

                    AppActions.ApplyMonitorLayout(ui, form, rebuildMenus: false);

                    if (item.Checked && IsHardwareItem(conf.Key))
                    {
                        // [Refactor] Use unified resolver instead of outdated DisplayLabel property
                        string full = MetricLabelResolver.ResolveLabel(conf);
                        if (string.IsNullOrEmpty(full))
                        {
                            full = LanguageManager.T("Items." + conf.Key);
                            if (full.StartsWith("Items."))
                            {
                                full = conf.Key;
                                // [Fix] Handle untranslated plugin keys (e.g. DASH.UniversalAPI.0.val)
                                if (full.StartsWith("DASH.") && full.Contains("."))
                                {
                                    int lastDot = full.LastIndexOf('.');
                                    if (lastDot >= 0) full = full.Substring(lastDot + 1);
                                }
                            }
                        }
                        CheckAndRemind(full);
                    }
                }
            };

            // [Optimization] Shared handler for Panel items
            EventHandler onPanelItemCheck = (s, e) =>
            {
                if (s is ToolStripMenuItem item && item.Tag is MonitorItemConfig conf)
                {
                    conf.VisibleInPanel = item.Checked;
                    cfg.Save();

                    AppActions.ApplyMonitorLayout(ui, form, rebuildMenus: false);

                    if (item.Checked && IsHardwareItem(conf.Key))
                    {
                        string full = conf.DisplayLabel;
                        if (string.IsNullOrEmpty(full))
                        {
                             // [Optimization] Intern the key to prevent duplicates
                             full = LanguageManager.T(UIUtils.Intern("Items." + conf.Key));
                             if (full.StartsWith("Items.")) full = conf.Key;
                        }
                        CheckAndRemind(full);
                    }
                }
            };

            if (isTaskbarMode)
            {

                var sortedItems = cfg.MonitorItems.OrderBy(x => x.TaskbarSortIndex).ToList();

                foreach (var itemConfig in sortedItems)
                {

                    string labelResolved = MetricLabelResolver.ResolveLabel(itemConfig);
                    string full;
                    if (!string.IsNullOrEmpty(labelResolved))
                    {
                        full = labelResolved;
                    }
                    else
                    {
                        full = LanguageManager.T(UIUtils.Intern("Items." + itemConfig.Key));
                        if (full.StartsWith("Items.")) full = itemConfig.Key;
                    }

                    // Short Name
                    string shortResolved = MetricLabelResolver.ResolveShortLabel(itemConfig);
                    string shortName;

                    if (!string.IsNullOrEmpty(shortResolved) && shortResolved != " ")
                    {
                        shortName = shortResolved;
                    }
                    else
                    {
                         // If hidden or empty, fallback to default localized short name for the menu text
                         shortName = LanguageManager.T(UIUtils.Intern("Short." + itemConfig.Key));
                         if (shortName.StartsWith("Short.")) shortName = itemConfig.Key;
                    }


                    string finalLabel = $"{full} ({shortName})";


                    var itemMenu = new ToolStripMenuItem(finalLabel)
                    {
                        Checked = itemConfig.VisibleInTaskbar,
                        CheckOnClick = true,
                        Tag = itemConfig // Store context
                    };


                    itemMenu.CheckedChanged += onTaskbarItemCheck;


                    if (IsHardwareItem(itemConfig.Key))
                        itemMenu.ToolTipText = LanguageManager.T("Menu.CalibrationTip");

                    monitorRoot.DropDownItems.Add(itemMenu);
                }
            }
            else
            {

                var sortedItems = cfg.MonitorItems.OrderBy(x => x.SortIndex).ToList();
                var groups = sortedItems.GroupBy(x => x.UIGroup);


                ToolStripMenuItem CreateItemMenu(MonitorItemConfig itemConfig)
                {

                    string labelResolved = MetricLabelResolver.ResolveLabel(itemConfig);

                    // Label: Resolved > Loc(Items.Key) > Key
                    string def = LanguageManager.T(UIUtils.Intern("Items." + itemConfig.Key));
                    if (def.StartsWith("Items."))
                    {
                        def = itemConfig.Key;
                        // [Fix] Handle untranslated plugin keys
                        if (def.StartsWith("DASH.") && def.Contains("."))
                        {
                            int lastDot = def.LastIndexOf('.');
                            if (lastDot >= 0) def = def.Substring(lastDot + 1);
                        }
                    }

                    string finalLabel = !string.IsNullOrEmpty(labelResolved) ? labelResolved : def;

                    var itemMenu = new ToolStripMenuItem(finalLabel)
                    {
                        Checked = itemConfig.VisibleInPanel,
                        CheckOnClick = true,
                        Tag = itemConfig // Store context
                    };

                    itemMenu.CheckedChanged += onPanelItemCheck;

                    if (IsHardwareItem(itemConfig.Key))
                        itemMenu.ToolTipText = LanguageManager.T("Menu.CalibrationTip");

                    return itemMenu;
                }


                var toggleGroups = new HashSet<string> { "DISK", "NET", "DATA" };

                foreach (var g in groups)
                {

                    string gName = LanguageManager.T(UIUtils.Intern("Groups." + g.Key));
                    if (cfg.GroupAliases.ContainsKey(g.Key)) gName = cfg.GroupAliases[g.Key];

                    if (g.Key == "BAT")
                    {

                        var batRoot = new ToolStripMenuItem(gName);
                        foreach (var itemConfig in g)
                        {
                            batRoot.DropDownItems.Add(CreateItemMenu(itemConfig));
                        }
                        monitorRoot.DropDownItems.Add(batRoot);
                    }
                    else if (toggleGroups.Contains(g.Key))
                    {


                        var groupItem = new ToolStripMenuItem(gName)
                        {
                            CheckOnClick = true,
                            Checked = g.Any(x => x.VisibleInPanel)
                        };


                        groupItem.CheckedChanged += (s, e) =>
                        {
                            bool newState = groupItem.Checked;
                            foreach (var itemConfig in g)
                                itemConfig.VisibleInPanel = newState;

                            cfg.Save();

                            AppActions.ApplyMonitorLayout(ui, form, rebuildMenus: false);
                        };

                        monitorRoot.DropDownItems.Add(groupItem);
                    }
                    else
                    {

                        monitorRoot.DropDownItems.Add(new ToolStripMenuItem(gName) { Enabled = false, ForeColor = Color.Gray });
                        foreach (var itemConfig in g)
                        {
                            monitorRoot.DropDownItems.Add(CreateItemMenu(itemConfig));
                        }
                    }

                    monitorRoot.DropDownItems.Add(new ToolStripSeparator());
                }


                if (monitorRoot.DropDownItems.Count > 0 && monitorRoot.DropDownItems[monitorRoot.DropDownItems.Count - 1] is ToolStripSeparator)
                    monitorRoot.DropDownItems.RemoveAt(monitorRoot.DropDownItems.Count - 1);
            }

            return monitorRoot;
        }
    }
}
