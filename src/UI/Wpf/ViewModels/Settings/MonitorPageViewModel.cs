using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.Json;
using LiteMonitor.src.Core;
using LiteMonitor.src.Core.Actions;
using LiteMonitor.src.SystemServices.InfoService;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    public sealed class MonitorItemRowViewModel : ObservableObject
    {
        public MonitorItemConfig Config { get; }
        public bool IsTaskbarMode { get; }
        public string Key => Config.Key;
        public string ResolvedName { get; }

        private string _nameText;
        private string _shortText;
        private string _unitText;

        public string NameText { get => _nameText; set => SetProperty(ref _nameText, value ?? ""); }
        public string ShortText { get => _shortText; set => SetProperty(ref _shortText, value ?? ""); }
        public string UnitText { get => _unitText; set => SetProperty(ref _unitText, value ?? ""); }

        public RelayCommand? MoveUpCommand { get; set; }
        public RelayCommand? MoveDownCommand { get; set; }

        public bool Visible
        {
            get => IsTaskbarMode ? Config.VisibleInTaskbar : Config.VisibleInPanel;
            set
            {
                if (IsTaskbarMode) Config.VisibleInTaskbar = value;
                else Config.VisibleInPanel = value;
                OnPropertyChanged();
            }
        }

        public MonitorItemRowViewModel(MonitorItemConfig item, bool isTaskbarMode)
        {
            Config = item;
            IsTaskbarMode = isTaskbarMode;

            string labelResolved = MetricLabelResolver.ResolveLabel(item);
            string defName = LanguageManager.T(UIUtils.Intern("Items." + item.Key));
            ResolvedName = !string.IsNullOrEmpty(labelResolved) ? labelResolved : defName;
            _nameText = ResolvedName;

            string shortResolved = MetricLabelResolver.ResolveShortLabel(item);
            string defShort = LanguageManager.T(UIUtils.Intern("Short." + item.Key));
            if (defShort.StartsWith("Short.")) defShort = item.Key.Contains('.') ? item.Key.Split('.')[1] : item.Key;
            _shortText = !string.IsNullOrEmpty(shortResolved) ? shortResolved : defShort;

            var ctx = isTaskbarMode ? MetricUtils.UnitContext.SettingsTaskbar : MetricUtils.UnitContext.SettingsPanel;
            string defUnit = MetricUtils.GetUnitStr(item.Key, 0, ctx);
            string? userConfig = isTaskbarMode ? item.UnitTaskbar : item.UnitPanel;
            _unitText = userConfig == null ? defUnit : (userConfig == "" ? " " : userConfig);
        }

        public void SyncToConfig()
        {
            // Name
            string valName = _nameText;
            string originalName = LanguageManager.GetOriginal(UIUtils.Intern("Items." + Config.Key));
            if (Config.Key.StartsWith("DASH.") && originalName.Contains("DASH."))
            {
                int lastDot = originalName.LastIndexOf('.');
                if (lastDot >= 0 && lastDot < originalName.Length - 1)
                    originalName = originalName.Substring(lastDot + 1);
            }

            if (valName.Length > 0 && string.IsNullOrWhiteSpace(valName))
            {
                valName = " ";
                _nameText = valName;
            }
            else
            {
                string trimmed = valName.Trim();
                if (trimmed != valName)
                {
                    valName = trimmed;
                    _nameText = valName;
                }
            }

            string currentDynamicLabel = InfoService.Instance.GetValue("PROP.Label." + Config.Key);
            if (string.IsNullOrEmpty(currentDynamicLabel)) currentDynamicLabel = Config.DynamicLabel;

            if (valName != " " && (string.Equals(valName, originalName, StringComparison.OrdinalIgnoreCase) || valName == currentDynamicLabel))
                Config.UserLabel = "";
            else
                Config.UserLabel = valName;

            // Short
            string rawShort = _shortText;
            string valShort;
            if (rawShort.Length > 0 && string.IsNullOrWhiteSpace(rawShort))
                valShort = " ";
            else
                valShort = rawShort.Trim();

            string defShortKey = UIUtils.Intern("Short." + Config.Key);
            string defShort = LanguageManager.GetOriginal(defShortKey);
            string currentDynamicShort = InfoService.Instance.GetValue("PROP.ShortLabel." + Config.Key);
            if (string.IsNullOrEmpty(currentDynamicShort)) currentDynamicShort = Config.DynamicTaskbarLabel;

            if (valShort == "")
                Config.TaskbarLabel = "";
            else if (valShort == " ")
                Config.TaskbarLabel = " ";
            else if (valShort == defShort || valShort == currentDynamicShort)
                Config.TaskbarLabel = "";
            else
                Config.TaskbarLabel = valShort;

            // Unit
            string rawUnit = _unitText;
            var unitCtx = IsTaskbarMode ? MetricUtils.UnitContext.SettingsTaskbar : MetricUtils.UnitContext.SettingsPanel;
            string defUnit = MetricUtils.GetUnitStr(Config.Key, 0, unitCtx);
            string? finalVal;
            if (string.IsNullOrEmpty(rawUnit))
                finalVal = null;
            else if (string.IsNullOrWhiteSpace(rawUnit))
                finalVal = "";
            else if (string.Equals(rawUnit, defUnit, StringComparison.Ordinal))
                finalVal = null;
            else
                finalVal = rawUnit;

            if (IsTaskbarMode) Config.UnitTaskbar = finalVal;
            else Config.UnitPanel = finalVal;

            if (IsTaskbarMode) Config.VisibleInTaskbar = Visible;
            else Config.VisibleInPanel = Visible;
        }
    }

    public sealed class MonitorGroupViewModel : ObservableObject
    {
        private readonly MonitorPageViewModel _owner;
        public string GroupKey { get; }
        public ObservableCollection<MonitorItemRowViewModel> Rows { get; } = new();
        private string _aliasText;
        private bool _allChecked = true;

        public string AliasText { get => _aliasText; set => SetProperty(ref _aliasText, value ?? ""); }

        public bool AllChecked
        {
            get => _allChecked;
            set
            {
                if (_allChecked == value) return;
                _allChecked = value;
                foreach (var row in Rows) row.Visible = value;
                OnPropertyChanged();
            }
        }

        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }

        public MonitorGroupViewModel(MonitorPageViewModel owner, string groupKey, string alias, IEnumerable<MonitorItemRowViewModel> rows)
        {
            _owner = owner;
            GroupKey = groupKey;
            _aliasText = alias;
            foreach (var row in rows) Rows.Add(row);
            MoveUpCommand = new RelayCommand(() => _owner.MoveGroup(this, -1));
            MoveDownCommand = new RelayCommand(() => _owner.MoveGroup(this, 1));
        }
    }

    public sealed class MonitorPageViewModel : SettingsPageViewModel
    {
        private List<MonitorItemConfig> _workingList = new();
        private string _lastDataSignature = "";
        private bool _isLoaded;
        private bool _isTaskbarTab;
        private bool _onlyVisible;

        public ObservableCollection<MonitorGroupViewModel> PanelGroups { get; } = new();
        public ObservableCollection<MonitorItemRowViewModel> TaskbarRows { get; } = new();

        public override string Title => "📊 " + LanguageManager.T("Menu.MonitorItemDisplay");

        public bool IsTaskbarTab
        {
            get => _isTaskbarTab;
            set
            {
                if (_isTaskbarTab == value) return;
                if (_isLoaded) SaveToWorkingList();
                _isTaskbarTab = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPanelTab));
                OnPropertyChanged(nameof(TabIndex));
                if (_isLoaded) RebuildRows();
            }
        }
        public bool IsPanelTab => !_isTaskbarTab;

        public int TabIndex
        {
            get => _isTaskbarTab ? 1 : 0;
            set => IsTaskbarTab = value == 1;
        }

        public bool LinkHorizontal
        {
            get => Draft.HorizontalFollowsTaskbar;
            set { Draft.HorizontalFollowsTaskbar = value; OnPropertyChanged(); }
        }

        public bool OnlyVisible
        {
            get => _onlyVisible;
            set
            {
                if (_onlyVisible == value) return;
                if (_isLoaded) SaveToWorkingList(isFilteredOverride: !value);
                _onlyVisible = value;
                OnPropertyChanged();
                if (_isLoaded) RebuildRows();
            }
        }

        public MonitorPageViewModel(Settings draft, SettingsViewModel? host = null) : base(draft, host)
        {
            LinkHorizontal = draft.HorizontalFollowsTaskbar;
        }

        public override void OnShow()
        {
            string sig = GenerateSignature();
            if (_isLoaded && sig == _lastDataSignature) return;

            try
            {
                var json = JsonSerializer.Serialize(Draft.MonitorItems);
                _workingList = JsonSerializer.Deserialize<List<MonitorItemConfig>>(json) ?? new List<MonitorItemConfig>();
                var liveMap = Draft.MonitorItems.ToDictionary(x => x.Key, x => x);
                foreach (var item in _workingList)
                {
                    if (liveMap.TryGetValue(item.Key, out var liveItem))
                    {
                        item.DynamicLabel = liveItem.DynamicLabel;
                        item.DynamicTaskbarLabel = liveItem.DynamicTaskbarLabel;
                    }
                }
            }
            catch
            {
                _workingList = new List<MonitorItemConfig>();
            }

            _lastDataSignature = sig;
            RebuildRows();
            _isLoaded = true;
        }

        public void LoadFromDraftForTests()
        {
            _lastDataSignature = "";
            OnShow();
        }

        private string GenerateSignature()
        {
            if (Draft.MonitorItems == null) return "null";
            var sb = new StringBuilder();
            sb.Append(Draft.MonitorItems.Count);
            foreach (var item in Draft.MonitorItems)
            {
                sb.Append('|').Append(item.Key).Append(':')
                  .Append(item.DynamicLabel ?? "").Append(':')
                  .Append(item.DynamicTaskbarLabel ?? "").Append(':')
                  .Append(item.UserLabel ?? "").Append(':')
                  .Append(item.TaskbarLabel ?? "").Append(':')
                  .Append(item.UnitPanel ?? "null").Append(':')
                  .Append(item.UnitTaskbar ?? "null").Append(':')
                  .Append(item.VisibleInPanel ? "1" : "0").Append(':')
                  .Append(item.VisibleInTaskbar ? "1" : "0");
            }
            return sb.ToString();
        }

        private void RebuildRows()
        {
            PanelGroups.Clear();
            TaskbarRows.Clear();

            if (_isTaskbarTab)
            {
                var items = _workingList.OrderBy(x => x.TaskbarSortIndex).ThenBy(x => x.SortIndex).ToList();
                if (_onlyVisible) items = items.Where(x => x.VisibleInTaskbar).ToList();
                foreach (var cfg in items)
                {
                    var row = new MonitorItemRowViewModel(cfg, true);
                    row.MoveUpCommand = new RelayCommand(() => MoveRow(TaskbarRows, row, -1));
                    row.MoveDownCommand = new RelayCommand(() => MoveRow(TaskbarRows, row, 1));
                    TaskbarRows.Add(row);
                }
            }
            else
            {
                var items = _workingList.OrderBy(x => x.SortIndex).ToList();
                foreach (var g in items.GroupBy(x => x.UIGroup))
                {
                    string alias = Draft.GroupAliases.TryGetValue(g.Key, out var a) && !string.IsNullOrEmpty(a) ? a : LanguageManager.GetOriginal("Groups." + g.Key);
                    if (string.IsNullOrEmpty(alias) || alias.StartsWith("Groups.")) alias = g.Key;
                    var rows = g.Select(x => new MonitorItemRowViewModel(x, false)).ToList();
                    var group = new MonitorGroupViewModel(this, g.Key, alias, rows);
                    foreach (var row in rows)
                    {
                        var localRow = row;
                        localRow.MoveUpCommand = new RelayCommand(() => MoveRow(group.Rows, localRow, -1));
                        localRow.MoveDownCommand = new RelayCommand(() => MoveRow(group.Rows, localRow, 1));
                    }
                    PanelGroups.Add(group);
                }
            }
        }

        public void MoveGroup(MonitorGroupViewModel group, int direction)
        {
            int idx = PanelGroups.IndexOf(group);
            int newIdx = idx + direction;
            if (idx < 0 || newIdx < 0 || newIdx >= PanelGroups.Count) return;
            PanelGroups.Move(idx, newIdx);
        }

        public void MoveRow(ObservableCollection<MonitorItemRowViewModel> list, MonitorItemRowViewModel row, int direction)
        {
            int idx = list.IndexOf(row);
            int newIdx = idx + direction;
            if (idx < 0 || newIdx < 0 || newIdx >= list.Count) return;
            list.Move(idx, newIdx);
        }

        private void SyncUIToWorkingList()
        {
            foreach (var row in TaskbarRows) row.SyncToConfig();
            foreach (var g in PanelGroups)
                foreach (var row in g.Rows) row.SyncToConfig();
        }

        public void SaveToWorkingList(bool? isFilteredOverride = null)
        {
            if (_workingList == null) return;
            SyncUIToWorkingList();

            if (_isTaskbarTab)
            {
                bool isFiltered = isFilteredOverride ?? _onlyVisible;
                if (isFiltered)
                {
                    var uiRows = TaskbarRows.ToList();
                    var newVisibleList = uiRows.Select(r => r.Config).ToList();

                    var fullList = _workingList.OrderBy(x => x.TaskbarSortIndex).ThenBy(x => x.SortIndex).ToList();
                    var oldVisibleList = fullList.Where(x => newVisibleList.Contains(x)).ToList();

                    var lcs = GetLCS(oldVisibleList, newVisibleList);
                    var anchors = new HashSet<MonitorItemConfig>(lcs);

                    var backbone = new List<MonitorItemConfig>();
                    foreach (var item in fullList)
                    {
                        if (!newVisibleList.Contains(item) || anchors.Contains(item))
                            backbone.Add(item);
                    }

                    int insertCursor = 0;
                    foreach (var item in newVisibleList)
                    {
                        if (anchors.Contains(item))
                        {
                            int idx = backbone.IndexOf(item);
                            if (idx >= 0) insertCursor = idx + 1;
                        }
                        else
                        {
                            if (insertCursor > backbone.Count) insertCursor = backbone.Count;
                            backbone.Insert(insertCursor, item);
                            insertCursor++;
                        }
                    }

                    for (int i = 0; i < backbone.Count; i++) backbone[i].TaskbarSortIndex = i;
                }
                else
                {
                    for (int i = 0; i < TaskbarRows.Count; i++)
                        TaskbarRows[i].Config.TaskbarSortIndex = i;
                }
            }
            else
            {
                int idx = 0;
                foreach (var block in PanelGroups)
                {
                    string alias = block.AliasText.Trim();
                    string defName = LanguageManager.GetOriginal("Groups." + block.GroupKey);
                    if (!string.IsNullOrEmpty(alias) && alias != defName)
                        Draft.GroupAliases[block.GroupKey] = alias;
                    else
                        Draft.GroupAliases.Remove(block.GroupKey);

                    foreach (var row in block.Rows)
                        row.Config.SortIndex = idx++;
                }
            }
        }

        public override void Save()
        {
            if (!_isLoaded || Draft == null || _workingList == null) return;
            SaveToWorkingList();
            SettingsChanger.UpdateMonitorList(Draft, _workingList, Draft.HorizontalFollowsTaskbar);
            _lastDataSignature = GenerateSignature();
        }

        private static List<MonitorItemConfig> GetLCS(List<MonitorItemConfig> list1, List<MonitorItemConfig> list2)
        {
            if (list1.Count == list2.Count && list1.SequenceEqual(list2))
                return new List<MonitorItemConfig>(list1);

            int n = list1.Count; int m = list2.Count;
            if (n == 0 || m == 0) return new List<MonitorItemConfig>();

            int[,] dp = new int[n + 1, m + 1];
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    if (list1[i - 1] == list2[j - 1]) dp[i, j] = dp[i - 1, j - 1] + 1;
                    else dp[i, j] = Math.Max(dp[i - 1, j], dp[i, j - 1]);
                }
            }
            var lcs = new List<MonitorItemConfig>();
            int x = n, y = m;
            while (x > 0 && y > 0)
            {
                if (list1[x - 1] == list2[y - 1]) { lcs.Add(list1[x - 1]); x--; y--; }
                else if (dp[x - 1, y] > dp[x, y - 1]) x--; else y--;
            }
            lcs.Reverse();
            return lcs;
        }
    }
}
