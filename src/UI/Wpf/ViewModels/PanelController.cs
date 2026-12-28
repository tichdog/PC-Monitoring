using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.SystemServices.InfoService;
using LiteMonitor.src.UI.Wpf.Services;
using Point = System.Windows.Point;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    /// <summary>
    /// Keeps the monitoring data (from HardwareMonitor), groups/columns and WPF layout snapshot in sync.
    /// All UI-visible mutations happen on the Dispatcher thread.
    /// </summary>
    public sealed class PanelController : IDisposable
    {
        private readonly Settings _cfg;
        private readonly HardwareMonitor _mon;
        private readonly DispatcherTimer _timer;
        private readonly ITextMeasurer _measurer = new WpfTextMeasurer();

        private List<GroupLayoutInfo> _groups = new();
        private List<Column> _hxColsHorizontal = new();
        private List<Column> _hxColsTaskbar = new();

        private bool _layoutDirty = true;
        private bool _dragging;
        private bool _busy;
        private long _lastDeviceSyncTick;
        private int _snapshotVersion;
        private string _lastLayoutSignature = "";

        public Settings Cfg => _cfg;
        public HardwareMonitor Mon => _mon;
        public PanelStyle Style { get; private set; } = null!;
        public PanelSnapshot? CurrentSnapshot { get; private set; }
        public bool IsLayoutHorizontal => _cfg.HorizontalMode;
        public Func<double>? DpiScaleProvider { get; set; }

        public event Action? Updated;
        public event Action? DeviceItemsChanged;
        public event Action? AfterTick;

        public PanelController(Settings cfg)
        {
            _cfg = cfg;
            _mon = new HardwareMonitor(cfg);
            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(80, cfg.RefreshMs))
            };
            _timer.Tick += async (_, __) => await TickAsync();
        }

        public void StartTimer() => _timer.Start();
        public void StopTimer() => _timer.Stop();

        public void SetDragging(bool dragging) => _dragging = dragging;

        public List<GroupLayoutInfo> GetMainGroups() => _groups;
        public List<Column> GetTaskbarColumns() => _hxColsTaskbar;

        public void ApplyTheme(string name, bool retainData = false)
        {
            var oldTheme = ThemeManager.Current;
            ThemeManager.Load(name);
            var rawTheme = ThemeManager.Current;

            // Snapshot style uses raw layout values scaled only by user scale (WPF handles system DPI).
            Style = PanelStyle.FromTheme(rawTheme, _cfg.UIScale);

            // Legacy WinForms taskbar (until stage 4) still expects theme values scaled by DPI*userScale.
            double dpiScale = DpiScaleProvider?.Invoke() ?? 1.0;
            if (dpiScale <= 0) dpiScale = 1.0;
            rawTheme.Scale((float)dpiScale, (float)_cfg.UIScale);

            if (oldTheme != null && !ReferenceEquals(oldTheme, rawTheme))
            {
                try { oldTheme.DisposeFonts(); } catch { }
            }

            TaskbarRenderer.ReloadStyle(_cfg);

            _layoutDirty = true;
            if (!retainData)
            {
                BuildMetrics();
                BuildHorizontalColumns();
            }
            else
            {
                if (_groups.Count == 0) BuildMetrics();
                if (_hxColsHorizontal.Count == 0) BuildHorizontalColumns();
            }

            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(80, _cfg.RefreshMs));
            RebuildSnapshot();
        }

        public void RebuildLayout()
        {
            BuildMetrics();
            BuildHorizontalColumns();
            _layoutDirty = true;
            RebuildSnapshot();
        }

        public void RebuildForLanguage()
        {
            RebuildLayout();
        }

        public void SetUserWidthDip(double widthDip)
        {
            double scale = Style?.Scale ?? 1.0;
            if (scale <= 0) scale = 1.0;
            int logical = Math.Max(60, (int)Math.Round(widthDip / scale));
            if (_cfg.HorizontalMode) _cfg.HorizontalWidth = logical;
            else _cfg.PanelWidth = logical;
            _layoutDirty = true;
            RebuildSnapshot();
        }

        public void RebuildSnapshot()
        {
            if (Style == null) return;
            EnsureDataBuilt();

            string mainTitle = LanguageManager.T("Title");
            if (_cfg.HorizontalMode)
            {
                var hx = PanelLayoutEngine.BuildMainHorizontal(
                    _hxColsHorizontal,
                    Style,
                    _measurer,
                    _cfg.HorizontalSingleLine,
                    _cfg.HorizontalItemSpacing * Style.Scale,
                    _cfg.HorizontalInnerSpacing * Style.Scale,
                    _cfg.HorizontalWidth > 0 ? _cfg.HorizontalWidth * Style.Scale : 0);

                CurrentSnapshot = new PanelSnapshot
                {
                    IsHorizontal = true,
                    Style = Style,
                    Width = hx.Width,
                    Height = hx.Height,
                    Horizontal = hx,
                    ShowMainTitle = false,
                    MainTitle = mainTitle,
                    Version = ++_snapshotVersion
                };
            }
            else
            {
                double panelWidth = Math.Max(60, _cfg.PanelWidth) * Style.Scale;
                var vt = PanelLayoutEngine.BuildVertical(_groups, Style, panelWidth, _cfg.ShowMainTitle, mainTitle);
                CurrentSnapshot = new PanelSnapshot
                {
                    IsHorizontal = false,
                    Style = Style,
                    Width = vt.Width,
                    Height = vt.Height,
                    Vertical = vt,
                    ShowMainTitle = vt.ShowMainTitle,
                    MainTitle = mainTitle,
                    Version = ++_snapshotVersion
                };
            }

            _layoutDirty = false;
            Updated?.Invoke();
        }

        private void EnsureDataBuilt()
        {
            if (_groups.Count == 0)
            {
                BuildMetrics();
            }
            if (_hxColsHorizontal.Count == 0 && _hxColsTaskbar.Count == 0)
            {
                BuildHorizontalColumns();
            }
        }

        private async System.Threading.Tasks.Task TickAsync()
        {
            if (_dragging || _busy) return;
            _busy = true;
            try
            {
                await System.Threading.Tasks.Task.Run(() => _mon.UpdateAll());

                long nowTick = Environment.TickCount64;
                if (nowTick - _lastDeviceSyncTick > 2000)
                {
                    _lastDeviceSyncTick = nowTick;
                    if (_mon.SyncDeviceMonitorItems())
                    {
                        BuildMetrics();
                        BuildHorizontalColumns();
                        _layoutDirty = true;
                        DeviceItemsChanged?.Invoke();
                    }
                }

                UpdateItems(_groups.SelectMany(g => g.Items));
                UpdateColumns(_hxColsHorizontal);
                UpdateColumns(_hxColsTaskbar);

                HardwareHistoryLogger.RecordSnapshot(_cfg, key => _mon.Get(key));
                InfoService.Instance.Update();

                if (_cfg.HorizontalMode)
                {
                    string sig = GetLayoutSignature(_hxColsHorizontal) + "_" + Math.Round(CurrentSnapshot?.Width ?? 0);
                    if (sig != _lastLayoutSignature)
                    {
                        _lastLayoutSignature = sig;
                        _layoutDirty = true;
                    }
                }

                RebuildSnapshot();
                AfterTick?.Invoke();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[PanelController] Tick error: " + ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        private void UpdateItems(IEnumerable<MetricItem> items)
        {
            foreach (var it in items)
            {
                if (it.Key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
                {
                    string dashKey = it.Key.Substring(5);
                    it.TextValue = InfoService.Instance.GetValue(dashKey);
                }
                else
                {
                    it.Value = _mon.Get(it.Key);
                    it.TickSmooth(_cfg.AnimationSpeed);
                }
            }
        }

        private void UpdateColumns(List<Column> cols)
        {
            foreach (var col in cols)
            {
                UpdateItem(col.Top);
                UpdateItem(col.Bottom);
            }

            void UpdateItem(MetricItem? it)
            {
                if (it == null) return;
                if (it.Key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
                {
                    string dashKey = it.Key.Substring(5);
                    it.TextValue = InfoService.Instance.GetValue(dashKey);
                }
                else
                {
                    it.Value = _mon.Get(it.Key);
                    it.TickSmooth(_cfg.AnimationSpeed);
                }
            }
        }

        private static string GetLayoutSignature(List<Column> cols)
        {
            if (cols == null || cols.Count == 0) return "";
            unchecked
            {
                int hash = 17;
                void AddItem(MetricItem? item)
                {
                    if (item == null) return;
                    string text = item.TextValue ?? item.GetFormattedText(true);
                    hash = hash * 31 + text.Length;
                    foreach (char c in text) if (!char.IsDigit(c)) hash = (hash << 5) - hash + c;
                }
                foreach (var col in cols)
                {
                    AddItem(col.Top);
                    AddItem(col.Bottom);
                }
                return hash.ToString();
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
            var currentGroupList = new List<MetricItem>();

            void FlushGroup()
            {
                if (currentGroupList.Count == 0) return;
                var gr = new GroupLayoutInfo(currentGroupKey, currentGroupList);
                string gName = LanguageManager.T(UIUtils.Intern("Groups." + currentGroupKey));
                if (_cfg.GroupAliases.ContainsKey(currentGroupKey)) gName = _cfg.GroupAliases[currentGroupKey];
                gr.Label = gName;
                gr.HideTitle = _cfg.HiddenGroupTitles.Any(g => g.Equals(currentGroupKey, StringComparison.OrdinalIgnoreCase));
                _groups.Add(gr);
            }

            foreach (var cfgItem in activeItems)
            {
                string groupKey = cfgItem.UIGroup;
                if (groupKey != currentGroupKey && currentGroupList.Count > 0)
                {
                    FlushGroup();
                    currentGroupList = new List<MetricItem>();
                }
                currentGroupKey = groupKey;

                var item = CreateMetric(cfgItem, false);
                currentGroupList.Add(item);
            }
            FlushGroup();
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
                items = query.OrderBy(item => item.TaskbarSortIndex).ToList();
            }
            else
            {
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
                col.Top = CreateMetric(items[i], forTaskbar);
                if (!singleLine && i + 1 < items.Count)
                {
                    col.Bottom = CreateMetric(items[i + 1], forTaskbar);
                }
                cols.Add(col);
            }
            return cols;
        }

        private MetricItem CreateMetric(MonitorItemConfig cfg, bool forTaskbar)
        {
            var item = new MetricItem
            {
                Key = cfg.Key,
                BoundConfig = cfg
            };

            item.Label = LanguageManager.T(UIUtils.Intern("Items." + cfg.Key));
            item.ShortLabel = LanguageManager.T(UIUtils.Intern("Short." + cfg.Key));

            if (cfg.Key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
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
                item.TextValue = InfoService.Instance.GetValue(dashKey);
                item.Value = null;
            }
            else
            {
                float? val = _mon.Get(item.Key);
                item.Value = val;
                if (val.HasValue) item.DisplayValue = val.Value;
            }
            return item;
        }

        private string GetGroupDisplayName(string groupKey)
        {
            if (_cfg.GroupAliases.TryGetValue(groupKey, out var alias) && !string.IsNullOrEmpty(alias))
                return alias;
            string name = LanguageManager.T(UIUtils.Intern("Groups." + groupKey));
            return string.IsNullOrEmpty(name) || name == "Groups." + groupKey ? groupKey : name;
        }

        public PanelHit? HitTest(Point point)
        {
            var snap = CurrentSnapshot;
            if (snap == null) return null;

            if (snap.IsHorizontal && snap.Horizontal != null)
            {
                foreach (var col in snap.Horizontal.Columns)
                {
                    if (col.Bounds.IsEmpty) continue;
                    PanelHit? TryItem(MetricItem? item, Rect rc)
                    {
                        if (item == null || rc.IsEmpty || !rc.Contains(point)) return null;
                        var config = item.BoundConfig;
                        return new PanelHit
                        {
                            Kind = PanelHitKind.Item,
                            Config = config,
                            Label = !string.IsNullOrEmpty(item.Label) ? item.Label : item.Key,
                            GroupKey = config?.UIGroup ?? "",
                            GroupLabel = config != null ? GetGroupDisplayName(config.UIGroup) : "",
                            TaskbarMode = false
                        };
                    }
                    var hit = TryItem(col.Top, col.BoundsTop) ?? TryItem(col.Bottom, col.BoundsBottom);
                    if (hit != null) return hit;
                }
                return null;
            }

            if (snap.Vertical != null)
            {
                foreach (var pg in snap.Vertical.Groups)
                {
                    foreach (var pm in pg.Items)
                    {
                        if (!pm.Bounds.Contains(point)) continue;
                        var config = pm.Item.BoundConfig;
                        return new PanelHit
                        {
                            Kind = PanelHitKind.Item,
                            Config = config,
                            Label = !string.IsNullOrEmpty(pm.Item.Label) ? pm.Item.Label : pm.Item.Key,
                            GroupKey = pg.Group.GroupName,
                            GroupLabel = !string.IsNullOrEmpty(pg.Label) ? pg.Label : pg.Group.GroupName,
                            TaskbarMode = false
                        };
                    }

                    if (!pg.Bounds.IsEmpty && pg.TitleRect.Contains(point))
                    {
                        return new PanelHit
                        {
                            Kind = PanelHitKind.GroupTitle,
                            GroupKey = pg.Group.GroupName,
                            GroupLabel = !string.IsNullOrEmpty(pg.Label) ? pg.Label : pg.Group.GroupName,
                            TaskbarMode = false
                        };
                    }
                }

                if (snap.ShowMainTitle && snap.Vertical.MainTitleRect.Contains(point))
                {
                    return new PanelHit { Kind = PanelHitKind.MainTitle };
                }
            }

            return null;
        }

        /// <summary>
        /// Hit test against legacy WinForms taskbar columns (stage 3 transition; removed in stage 4).
        /// </summary>
        public PanelHit? HitTestLegacyTaskbarColumns(System.Drawing.Point point)
        {
            foreach (var col in _hxColsTaskbar)
            {
                PanelHit? TryItem(MetricItem? item, System.Drawing.Rectangle rc)
                {
                    if (item == null || rc.IsEmpty || !rc.Contains(point)) return null;
                    var config = item.BoundConfig;
                    return new PanelHit
                    {
                        Kind = PanelHitKind.Item,
                        Config = config,
                        Label = !string.IsNullOrEmpty(item.Label) ? item.Label : item.Key,
                        GroupKey = config?.UIGroup ?? "",
                        GroupLabel = config != null ? GetGroupDisplayName(config.UIGroup) : "",
                        TaskbarMode = true
                    };
                }
                var hit = TryItem(col.Top, col.BoundsTop) ?? TryItem(col.Bottom, col.BoundsBottom);
                if (hit != null) return hit;
            }
            return null;
        }

        public void Dispose()
        {
            _timer.Stop();
            _mon.Dispose();
        }
    }
}
