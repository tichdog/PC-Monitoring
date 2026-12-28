using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices.InfoService;
using LiteMonitor.src.SystemServices;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiteMonitor
{
    public class UIController : IDisposable
    {
        private readonly Settings _cfg;
        private readonly Form _form;
        private readonly HardwareMonitor _mon;
        private readonly System.Windows.Forms.Timer _timer;

        private UILayout _layout;
        private bool _layoutDirty = true;
        private bool _dragging = false;
        private string _lastLayoutSignature = "";

        private List<GroupLayoutInfo> _groups = new();
        private List<Column> _hxColsHorizontal = new();
        private List<Column> _hxColsTaskbar = new();
        private HorizontalLayout? _hxLayout;
        private Dictionary<string, DateTime> _overheatStartTimes = new Dictionary<string, DateTime>();
        public MainForm MainForm => (MainForm)_form;




        public bool IsLayoutHorizontal => _hxLayout != null;

        public enum HitKind { None, Item, GroupTitle, MainTitle }

        public sealed class HitResult
        {
            public HitKind Kind { get; set; }
            public MonitorItemConfig? Config { get; set; }
            public string Label { get; set; } = "";
            public string GroupKey { get; set; } = "";
            public string GroupLabel { get; set; } = "";
            public bool TaskbarMode { get; set; }
        }

        public List<Column> GetTaskbarColumns() => _hxColsTaskbar;
        public List<GroupLayoutInfo> GetMainGroups() => _groups;

        public HitResult? HitTest(Point point, bool taskbarMode = false)
        {
            if (taskbarMode || _cfg.HorizontalMode)
            {
                var cols = taskbarMode ? _hxColsTaskbar : _hxColsHorizontal;
                foreach (var col in cols)
                {
                    HitResult? TryItem(MetricItem? item, Rectangle rc)
                    {
                        if (item == null || rc.IsEmpty || !rc.Contains(point)) return null;
                        var config = item.BoundConfig;
                        return new HitResult
                        {
                            Kind = HitKind.Item,
                            Config = config,
                            Label = !string.IsNullOrEmpty(item.Label) ? item.Label : item.Key,
                            GroupKey = config?.UIGroup ?? "",
                            GroupLabel = config != null ? GetGroupDisplayName(config.UIGroup) : "",
                            TaskbarMode = taskbarMode
                        };
                    }

                    var hit = TryItem(col.Top, col.BoundsTop) ?? TryItem(col.Bottom, col.BoundsBottom);
                    if (hit != null) return hit;
                }
                return null;
            }

            foreach (var gr in _groups)
            {
                foreach (var it in gr.Items)
                {
                    if (!it.Bounds.Contains(point)) continue;
                    return new HitResult
                    {
                        Kind = HitKind.Item,
                        Config = it.BoundConfig,
                        Label = !string.IsNullOrEmpty(it.Label) ? it.Label : it.Key,
                        GroupKey = gr.GroupName,
                        GroupLabel = !string.IsNullOrEmpty(gr.Label) ? gr.Label : gr.GroupName,
                        TaskbarMode = false
                    };
                }

                var titleRect = UIRenderer.GetGroupTitleRect(gr, ThemeManager.Current);
                if (!gr.Bounds.IsEmpty && titleRect.Contains(point))
                {
                    return new HitResult
                    {
                        Kind = HitKind.GroupTitle,
                        GroupKey = gr.GroupName,
                        GroupLabel = !string.IsNullOrEmpty(gr.Label) ? gr.Label : gr.GroupName,
                        TaskbarMode = false
                    };
                }
            }

            if (Settings.Load().ShowMainTitle)
            {
                var mainRect = UIRenderer.GetMainTitleRect(ThemeManager.Current);
                if (mainRect.Contains(point))
                    return new HitResult { Kind = HitKind.MainTitle };
            }

            return null;
        }

        private string GetGroupDisplayName(string groupKey)
        {
            if (_cfg.GroupAliases.TryGetValue(groupKey, out var alias) && !string.IsNullOrEmpty(alias))
                return alias;
            string name = LanguageManager.T(UIUtils.Intern("Groups." + groupKey));
            return string.IsNullOrEmpty(name) || name == "Groups." + groupKey ? groupKey : name;
        }

        public UIController(Settings cfg, Form form)
        {
            _cfg = cfg;
            _form = form;
            _mon = new HardwareMonitor(cfg);

            _layout = new UILayout(ThemeManager.Current);

            _timer = new System.Windows.Forms.Timer { Interval = Math.Max(80, _cfg.RefreshMs) };
            _timer.Tick += (_, __) => Tick();
            _timer.Start();

            ApplyTheme(_cfg.Skin);
        }

        public float GetCurrentDpiScale()
        {
            using (Graphics g = _form.CreateGraphics())
            {
                return g.DpiX / 96f;
            }
        }

        public void ApplyTheme(string name, bool retainData = false)
        {

            var oldTheme = ThemeManager.Current;


            UIRenderer.ClearCache();
            UIUtils.ClearBrushCache();




            ThemeManager.Load(name);
            var t = ThemeManager.Current;



            if (oldTheme != null && oldTheme != t)
            {
                oldTheme.DisposeFonts();
            }


            float dpiScale = GetCurrentDpiScale();
            float userScale = (float)_cfg.UIScale;
            float finalScale = dpiScale * userScale;

            t.Scale(dpiScale, userScale);


            if (!_cfg.HorizontalMode)
            {
                t.Layout.Width = (int)(_cfg.PanelWidth * finalScale);
                _form.ClientSize = new Size(t.Layout.Width, _form.ClientSize.Height);
            }

            TaskbarRenderer.ReloadStyle(_cfg);

            _layout = new UILayout(t);
            _hxLayout = null;

            if (!retainData)
            {
                BuildMetrics();
                BuildHorizontalColumns();
            }
            else
            {
                // [Safety Check] Even if retaining data, ensure we have content.
                // This handles cases where we switch modes but data wasn't built for that mode yet.
                if (_groups.Count == 0) BuildMetrics();
                if (_hxColsHorizontal.Count == 0) BuildHorizontalColumns();
            }

            _layoutDirty = true;

            _form.BackColor = ThemeManager.ParseColor(t.Color.Background);

            _timer.Interval = Math.Max(80, _cfg.RefreshMs);
            _form.Invalidate();
            _form.Update();
        }

        public void RebuildLayout()
        {
            BuildMetrics();
            BuildHorizontalColumns();
            _layoutDirty = true;
            _form.Invalidate();
            _form.Update();
        }

        public void SetDragging(bool dragging) => _dragging = dragging;

        public void SetUserWidth(int pixelWidth)
        {
            var t = ThemeManager.Current;
            float scale = t.Layout.LayoutScale;
            if (scale <= 0f) scale = 1f;
            int logical = Math.Max(60, (int)Math.Round(pixelWidth / scale));
            if (_cfg.HorizontalMode)
            {
                _cfg.HorizontalWidth = logical;
            }
            else
            {
                _cfg.PanelWidth = logical;
                t.Layout.Width = (int)Math.Round(logical * scale);
            }
            _layoutDirty = true;
            _form.Invalidate();
        }

        public void Render(Graphics g)
        {
            var t = ThemeManager.Current;
            _layout ??= new UILayout(t);


            if (_cfg.HorizontalMode)
            {
                _hxLayout ??= new HorizontalLayout(t, _form.Width, LayoutMode.Horizontal);



                if (_layoutDirty)
                {
                    int h = _hxLayout.Build(_hxColsHorizontal);

                    // _form.Width = ...
                    // _form.Height = h;
                    _form.ClientSize = new Size(_hxLayout.PanelWidth, h);
                    _layoutDirty = false;
                }
                HorizontalRenderer.Render(g, t, _hxColsHorizontal, _hxLayout.PanelWidth);
                return;
            }


            if (_layoutDirty)
            {
                int h = _layout.Build(_groups);

                _form.ClientSize = new Size(_form.ClientSize.Width, h);
                _layoutDirty = false;
            }



            // ==========================================

            UIRenderer.Render(g, _groups, t);
        }

        private bool _busy = false;
        private long _lastDeviceSyncTick = 0;

        private async void Tick()
        {
            if (_dragging || _busy) return;
            _busy = true;

            try
            {
                await Task.Run(() => _mon.UpdateAll());

                long nowTick = Environment.TickCount64;
                if (nowTick - _lastDeviceSyncTick > 2000)
                {
                    _lastDeviceSyncTick = nowTick;
                    if (_mon.SyncDeviceMonitorItems())
                    {
                        RebuildLayout();
                        if (_form is MainForm mf) mf.RebuildMenus();
                    }
                }


                foreach (var g in _groups)
                    foreach (var it in g.Items)
                    {

                        if (it.Key.StartsWith("DASH."))
                        {
                             string dashKey = it.Key.Substring(5);
                             string val = InfoService.Instance.GetValue(dashKey);
                             it.TextValue = val;
                        }
                        else
                        {
                            it.Value = _mon.Get(it.Key);
                            it.TickSmooth(_cfg.AnimationSpeed);
                        }
                    }


                void UpdateCol(Column col)
                {
                    void UpdateItem(MetricItem it)
                    {
                        if (it == null) return;


                        if (it.Key.StartsWith("DASH."))
                        {
                             string dashKey = it.Key.Substring(5);
                             string val = InfoService.Instance.GetValue(dashKey);
                             it.TextValue = val;
                        }
                        else
                        {
                            it.Value = _mon.Get(it.Key);
                            it.TickSmooth(_cfg.AnimationSpeed);
                        }
                    }
                    UpdateItem(col.Top);
                    UpdateItem(col.Bottom);
                }

                foreach (var col in _hxColsHorizontal) UpdateCol(col);
                foreach (var col in _hxColsTaskbar) UpdateCol(col);

                HardwareHistoryLogger.RecordSnapshot(_cfg, key => _mon.Get(key));

                CheckTemperatureAlert();


                InfoService.Instance.Update();



                if (_cfg.HorizontalMode && _hxLayout != null)
                {
                    string currentLayoutSig = _hxLayout.GetLayoutSignature(_hxColsHorizontal);
                    if (currentLayoutSig != _lastLayoutSignature)
                    {
                        _lastLayoutSignature = currentLayoutSig;
                        _layoutDirty = true;
                    }
                }

                _form.Invalidate();
            }
            finally
            {
                _busy = false;
            }
        }

        private void BuildMetrics()
        {
            _groups = new List<GroupLayoutInfo>();

            var activeItems = _cfg.MonitorItems
                .Where(x => x.VisibleInPanel)


                .GroupBy(x => x.UIGroup)

                .OrderBy(g => g.Min(x => x.SortIndex))

                .SelectMany(g => g.OrderBy(x => x.SortIndex))
                .ToList();

            if (activeItems.Count == 0) return;

            string currentGroupKey = "";
            List<MetricItem> currentGroupList = new List<MetricItem>();

            foreach (var cfgItem in activeItems)
            {
                string groupKey = cfgItem.UIGroup;

                if (groupKey != currentGroupKey && currentGroupList.Count > 0)
                {
                    var gr = new GroupLayoutInfo(currentGroupKey, currentGroupList);
                    string gName = LanguageManager.T(UIUtils.Intern("Groups." + currentGroupKey));
                    if (_cfg.GroupAliases.ContainsKey(currentGroupKey)) gName = _cfg.GroupAliases[currentGroupKey];

                    gr.Label = gName;
                    gr.HideTitle = _cfg.HiddenGroupTitles.Any(g => g.Equals(currentGroupKey, StringComparison.OrdinalIgnoreCase));
                    _groups.Add(gr);
                    currentGroupList = new List<MetricItem>();
                }

                currentGroupKey = groupKey;

                string label = LanguageManager.T(UIUtils.Intern("Items." + cfgItem.Key));
                var item = new MetricItem
                {
                    Key = cfgItem.Key,
                    BoundConfig = cfgItem
                };



                item.Label = label;

                string defShort = LanguageManager.T(UIUtils.Intern("Short." + cfgItem.Key));
                item.ShortLabel = defShort;



                if (cfgItem.Key.StartsWith("DASH."))
                {
                     string dashKey = cfgItem.Key.Substring(5); // DASH.HOST -> HOST


                     string val = InfoService.Instance.GetValue(dashKey);
                     item.TextValue = val;
                     item.Value = null;
                }
                else
                {
                    float? val = _mon.Get(item.Key);
                    item.Value = val;
                    if (val.HasValue) item.DisplayValue = val.Value;
                }

                currentGroupList.Add(item);
            }

            if (currentGroupList.Count > 0)
            {
                var gr = new GroupLayoutInfo(currentGroupKey, currentGroupList);
                string gName = LanguageManager.T(UIUtils.Intern("Groups." + currentGroupKey));
                 if (_cfg.GroupAliases.ContainsKey(currentGroupKey)) gName = _cfg.GroupAliases[currentGroupKey];

                gr.Label = gName;
                gr.HideTitle = _cfg.HiddenGroupTitles.Any(g => g.Equals(currentGroupKey, StringComparison.OrdinalIgnoreCase));
                _groups.Add(gr);
            }
        }

        private void BuildHorizontalColumns()
        {
            _hxColsHorizontal = BuildColumnsCore(forTaskbar: false);
            _hxColsTaskbar = BuildColumnsCore(forTaskbar: true);
        }

        private List<Column> BuildColumnsCore(bool forTaskbar)
        {
            var cols = new List<Column>();


            var query = _cfg.MonitorItems
                .Where(x => forTaskbar ? x.VisibleInTaskbar : x.VisibleInPanel);


            bool useTaskbarSort = forTaskbar || _cfg.HorizontalFollowsTaskbar;
            List<MonitorItemConfig> items;

            if (useTaskbarSort)
            {
                // [Taskbar Mode] Allow cross-group sorting (Flat Sort)

                items = query
                    .OrderBy(item => item.TaskbarSortIndex)
                    .ToList();
            }
            else
            {
                // [Panel Mode] Enforce grouping (Grouped Sort)

                items = query
                    .GroupBy(x => x.UIGroup)
                    .OrderBy(g => g.Min(item => item.SortIndex))
                    .SelectMany(g => g.OrderBy(item => item.SortIndex))
                    .ToList();
            }

            bool singleLine = (forTaskbar && _cfg.TaskbarSingleLine) ||
                              (!forTaskbar && _cfg.HorizontalMode && _cfg.HorizontalSingleLine);
            int step = singleLine ? 1 : 2;

            for (int i = 0; i < items.Count; i += step)
            {
                var col = new Column();
                col.Top = CreateMetric(items[i]);

                if (!singleLine && i + 1 < items.Count)
                {
                    col.Bottom = CreateMetric(items[i + 1]);
                }
                cols.Add(col);
            }

            return cols;
        }

        private MetricItem CreateMetric(MonitorItemConfig cfg)
        {
            var item = new MetricItem
            {
                Key = cfg.Key,
                BoundConfig = cfg
            };

            // Standard initialization




            string defLabel = LanguageManager.T(UIUtils.Intern("Items." + cfg.Key));
            item.Label = defLabel;

            string defShort = LanguageManager.T(UIUtils.Intern("Short." + cfg.Key));
            item.ShortLabel = defShort;



            if (cfg.Key.StartsWith("DASH."))
            {
                 string dashKey = cfg.Key.Substring(5);


                 if (dashKey == "IP")
                 {
                      string cachedIP = HardwareMonitor.Instance?.GetNetworkIP();
                      if (!string.IsNullOrEmpty(cachedIP) && cachedIP != "?")
                      {
                           InfoService.Instance.InjectIP(cachedIP);
                      }
                 }

                 string val = InfoService.Instance.GetValue(dashKey);
                 item.TextValue = val;
                 item.Value = null;
            }
            else
            {
                InitMetricValue(item);
            }

            return item;
        }

        private void InitMetricValue(MetricItem? item)
        {
            if (item == null) return;
            float? val = _mon.Get(item.Key);
            item.Value = val;
            if (val.HasValue) item.DisplayValue = val.Value;
        }

        private void CheckTemperatureAlert()
        {
            if (!_cfg.AlertTempEnabled)
            {
                _overheatStartTimes.Clear();
                return;
            }

            if ((DateTime.Now - _cfg.LastAlertTime).TotalMinutes < 3) return;

            int globalThreshold = _cfg.AlertTempThreshold;
            int diskThreshold = Math.Min(globalThreshold - 20, 60);

            List<string> alertLines = new List<string>();
            string alertTitle = LanguageManager.T("Menu.AlertTemp");

            void Check(string key, float? val, int threshold, string label, string msgSuffix = "")
            {
                if (val.HasValue && val.Value >= threshold)
                {
                    if (!_overheatStartTimes.ContainsKey(key))
                        _overheatStartTimes[key] = DateTime.Now;

                    if ((DateTime.Now - _overheatStartTimes[key]).TotalSeconds >= 5)
                    {
                        alertLines.Add($"{label} {alertTitle}: 🔥{val:F0}°C{msgSuffix}");
                    }
                }
                else
                {
                    if (_overheatStartTimes.ContainsKey(key))
                        _overheatStartTimes.Remove(key);
                }
            }

            Check("CPU.Temp", _mon.Get("CPU.Temp"), globalThreshold, LanguageManager.T("Short.CPU.Temp"));
            Check("GPU.Temp", _mon.Get("GPU.Temp"), globalThreshold, LanguageManager.T("Short.GPU.Temp"));
            Check("MOBO.Temp", _mon.Get("MOBO.Temp"), globalThreshold, LanguageManager.T("Short.MOBO.Temp"));
            Check("DISK.Temp", _mon.Get("DISK.Temp"), diskThreshold, LanguageManager.T("Short.DISK.Temp"), $" (>{diskThreshold}°C)");

            if (alertLines.Count > 0)
            {
                string thresholdText = (alertLines.Count == 1 && alertLines[0].StartsWith("DISK"))
                    ? $"(>{diskThreshold}°C)"
                    : $"(>{globalThreshold}°C)";

                alertTitle += $" {thresholdText}";
                string bodyText = string.Join("\n", alertLines);

                ((MainForm)_form).ShowNotification(alertTitle, bodyText, ToolTipIcon.Warning);
                _cfg.LastAlertTime = DateTime.Now;
            }
        }
        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
            _mon.Dispose();
        }
    }
}
