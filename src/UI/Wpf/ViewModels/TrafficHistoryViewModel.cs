using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Threading;
using LiteMonitor.src.Core;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    public enum HistoryViewMode { Daily, Weekly, Monthly, Quarterly, Yearly }

    public sealed class TrafficPeriodItem
    {
        public HistoryViewMode Mode { get; init; }
        public string Label { get; init; } = "";
        public override string ToString() => Label;
    }

    public sealed class TrafficRow
    {
        public string DateText { get; init; } = "";
        public long Upload { get; init; }
        public long Download { get; init; }
        public long Total { get; init; }
        public long MaxTotal { get; init; }
        public bool IsOutlier { get; init; }
        public string UpText => MetricUtils.FormatDataSize(Upload);
        public string DownText => MetricUtils.FormatDataSize(Download);
        public string TotalText => (IsOutlier ? "🔥 " : "") + MetricUtils.FormatDataSize(Total);
    }

    public sealed class TrafficHistoryViewModel : ObservableObject, IDisposable
    {
        private readonly Settings _cfg;
        private readonly DispatcherTimer _timer;
        private HistoryViewMode _currentMode = HistoryViewMode.Daily;
        private string _sessionUp = "0 KB";
        private string _sessionDown = "0 KB";
        private string _todayUp = "0 KB";
        private string _todayDown = "0 KB";
        private string _summary = "";
        private TrafficPeriodItem _selectedPeriod;

        public ObservableCollection<TrafficRow> Rows { get; } = new();
        public TrafficPeriodItem[] Periods { get; }

        public string SessionUp { get => _sessionUp; private set => SetProperty(ref _sessionUp, value); }
        public string SessionDown { get => _sessionDown; private set => SetProperty(ref _sessionDown, value); }
        public string TodayUp { get => _todayUp; private set => SetProperty(ref _todayUp, value); }
        public string TodayDown { get => _todayDown; private set => SetProperty(ref _todayDown, value); }
        public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

        public TrafficPeriodItem SelectedPeriod
        {
            get => _selectedPeriod;
            set
            {
                if (value == null || !SetProperty(ref _selectedPeriod, value)) return;
                SwitchView(value.Mode);
            }
        }

        public TrafficHistoryViewModel(Settings cfg)
        {
            _cfg = cfg;
            Periods = new[]
            {
                new TrafficPeriodItem { Mode = HistoryViewMode.Daily, Label = LanguageManager.T("Traffic.Day") },
                new TrafficPeriodItem { Mode = HistoryViewMode.Weekly, Label = LanguageManager.T("Traffic.Week") },
                new TrafficPeriodItem { Mode = HistoryViewMode.Monthly, Label = LanguageManager.T("Traffic.Month") },
                new TrafficPeriodItem { Mode = HistoryViewMode.Quarterly, Label = LanguageManager.T("Traffic.Quarter") },
                new TrafficPeriodItem { Mode = HistoryViewMode.Yearly, Label = LanguageManager.T("Traffic.Year") }
            };
            _selectedPeriod = Periods[0];

            UpdateRealtimeStats();
            SwitchView(HistoryViewMode.Daily);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, __) => UpdateRealtimeStats();
            _timer.Start();
        }

        public void UpdateRealtimeStats()
        {
            SessionUp = MetricUtils.FormatDataSize(_cfg.SessionUploadBytes);
            SessionDown = MetricUtils.FormatDataSize(_cfg.SessionDownloadBytes);
            var today = TrafficLogger.GetTodayStats();
            TodayUp = MetricUtils.FormatDataSize(today.up);
            TodayDown = MetricUtils.FormatDataSize(today.down);
        }

        public void SwitchView(HistoryViewMode mode)
        {
            _currentMode = mode;
            LoadData(mode);
        }

        public static List<TrafficRow> BuildRows(Dictionary<string, DailyRecord>? raw, HistoryViewMode mode, out long maxTotal)
        {
            maxTotal = 1;
            var result = new List<TrafficRow>();
            if (raw == null || raw.Count == 0) return result;

            var source = raw.Select(x => { DateTime.TryParse(x.Key, out var d); return new { D = d, V = x.Value }; })
                            .Where(x => x.D != DateTime.MinValue)
                            .ToList();

            var grouped = source.GroupBy(x => GetKey(x.D, mode))
                .Select(g => new
                {
                    DateLabel = g.Key,
                    SortDate = g.Max(x => x.D),
                    Upload = g.Sum(x => x.V.Upload),
                    Download = g.Sum(x => x.V.Download)
                })
                .OrderByDescending(x => x.SortDate)
                .ToList();

            if (grouped.Count == 0) return result;
            long max = grouped.Max(x => x.Upload + x.Download);
            if (max == 0) max = 1;
            maxTotal = max;

            double avg = grouped.Average(x => (double)(x.Upload + x.Download));
            double threshold = Math.Max(avg * 2.0, 1024.0 * 1024 * 1024);

            foreach (var item in grouped)
            {
                long total = item.Upload + item.Download;
                result.Add(new TrafficRow
                {
                    DateText = item.DateLabel,
                    Upload = item.Upload,
                    Download = item.Download,
                    Total = total,
                    MaxTotal = max,
                    IsOutlier = total > threshold
                });
            }
            return result;
        }

        private void LoadData(HistoryViewMode mode)
        {
            Rows.Clear();
            var raw = TrafficLogger.Data.History;
            var rows = BuildRows(raw, mode, out long maxTotal);
            if (rows.Count == 0)
            {
                Summary = LanguageManager.T("Traffic.NoData");
                return;
            }

            long sumUp = 0, sumDown = 0;
            foreach (var row in rows)
            {
                Rows.Add(row);
                sumUp += row.Upload;
                sumDown += row.Download;
            }

            string modeName = mode switch
            {
                HistoryViewMode.Daily => LanguageManager.T("Traffic.Day"),
                HistoryViewMode.Weekly => LanguageManager.T("Traffic.Week"),
                HistoryViewMode.Monthly => LanguageManager.T("Traffic.Month"),
                HistoryViewMode.Quarterly => LanguageManager.T("Traffic.Quarter"),
                _ => LanguageManager.T("Traffic.Year")
            };
            Summary = string.Format(LanguageManager.T("Traffic.Summary"), modeName,
                MetricUtils.FormatDataSize(sumUp), MetricUtils.FormatDataSize(sumDown),
                MetricUtils.FormatDataSize(sumUp + sumDown));
        }

        private static string GetKey(DateTime d, HistoryViewMode m) => m switch
        {
            HistoryViewMode.Daily => d.ToString("yyyy-MM-dd"),
            HistoryViewMode.Weekly => $"{d.Year}-W{CultureInfo.CurrentCulture.Calendar.GetWeekOfYear(d, CalendarWeekRule.FirstDay, DayOfWeek.Monday):00}",
            HistoryViewMode.Monthly => d.ToString("yyyy-MM"),
            HistoryViewMode.Quarterly => $"{d.Year}-Q{(d.Month - 1) / 3 + 1}",
            HistoryViewMode.Yearly => d.ToString("yyyy"),
            _ => d.ToString("yyyy-MM-dd")
        };

        public void Dispose()
        {
            _timer.Stop();
        }
    }
}
