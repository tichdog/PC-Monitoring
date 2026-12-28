using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Views;
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring.src.UI.Wpf.ViewModels
{
    public enum TrendCategory { Temperature, Load, Power, Frequency, Fps, FrameTime }
    public enum TrendRange { Hour1, Day1, Day7 }

    public sealed class TrendChoice
    {
        public TrendCategory Category { get; init; }
        public TrendRange Range { get; init; }
        public string Label { get; init; } = "";
        public override string ToString() => Label;
    }

    public sealed class TrendSummaryItem
    {
        public string Text { get; init; } = "";
        public MediaColor AccentColor { get; init; }
    }

    public sealed class TrendRowViewModel
    {
        public string Key { get; init; } = "";
        public string Name { get; init; } = "";
        public string Current { get; init; } = "";
        public string Avg { get; init; } = "";
        public string Max { get; init; } = "";
        public string Min { get; init; } = "";
        public int Count { get; init; }
        public MediaColor Color { get; init; }
    }

    public sealed class HardwareTrendViewModel : ObservableObject, IDisposable
    {
        private static readonly MediaColor[] SeriesColors =
        {
            MediaColor.FromRgb(80, 160, 255),
            MediaColor.FromRgb(80, 220, 120),
            MediaColor.FromRgb(245, 196, 80),
            MediaColor.FromRgb(230, 95, 95),
            MediaColor.FromRgb(180, 140, 255)
        };

        private readonly Settings _cfg;
        private readonly DispatcherTimer _timer;
        private TrendChoice _selectedCategory;
        private TrendChoice _selectedRange;
        private IReadOnlyList<TrendChartSeries> _series = new List<TrendChartSeries>();
        private string _chartTitle = "";
        private string _emptyText = "";
        private double? _threshold;
        private string? _highlightedKey;
        private TrendRowViewModel? _selectedRow;

        public TrendChoice[] Categories { get; }
        public TrendChoice[] Ranges { get; }
        public ObservableCollection<TrendSummaryItem> Summary { get; } = new();
        public ObservableCollection<TrendRowViewModel> Rows { get; } = new();

        public TrendChoice SelectedCategory
        {
            get => _selectedCategory;
            set { if (value != null && SetProperty(ref _selectedCategory, value)) LoadData(); }
        }

        public TrendChoice SelectedRange
        {
            get => _selectedRange;
            set { if (value != null && SetProperty(ref _selectedRange, value)) LoadData(); }
        }

        public IReadOnlyList<TrendChartSeries> Series { get => _series; private set => SetProperty(ref _series, value); }
        public string ChartTitle { get => _chartTitle; private set => SetProperty(ref _chartTitle, value); }
        public string EmptyText { get => _emptyText; private set => SetProperty(ref _emptyText, value); }
        public double? Threshold { get => _threshold; private set => SetProperty(ref _threshold, value); }
        public string? HighlightedKey { get => _highlightedKey; private set => SetProperty(ref _highlightedKey, value); }

        public TrendRowViewModel? SelectedRow
        {
            get => _selectedRow;
            set
            {
                if (SetProperty(ref _selectedRow, value))
                {
                    HighlightedKey = value?.Key;
                }
            }
        }

        public HardwareTrendViewModel(Settings cfg)
        {
            _cfg = cfg;
            Categories = new[]
            {
                new TrendChoice { Category = TrendCategory.Temperature, Label = LanguageManager.T("Trend.Temperature") },
                new TrendChoice { Category = TrendCategory.Load, Label = LanguageManager.T("Trend.Load") },
                new TrendChoice { Category = TrendCategory.Power, Label = LanguageManager.T("Trend.Power") },
                new TrendChoice { Category = TrendCategory.Frequency, Label = LanguageManager.T("Trend.Frequency") },
                new TrendChoice { Category = TrendCategory.Fps, Label = "FPS" },
                new TrendChoice { Category = TrendCategory.FrameTime, Label = LanguageManager.T("Trend.FrameTime") }
            };
            Ranges = new[]
            {
                new TrendChoice { Range = TrendRange.Hour1, Label = LanguageManager.T("Trend.Range1h") },
                new TrendChoice { Range = TrendRange.Day1, Label = LanguageManager.T("Trend.Range24h") },
                new TrendChoice { Range = TrendRange.Day7, Label = LanguageManager.T("Trend.Range7d") }
            };
            _selectedCategory = Categories[0];
            _selectedRange = Ranges[0];

            LoadData();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _timer.Tick += (_, __) => LoadData();
            _timer.Start();
        }

        public void LoadData()
        {
            DateTime from = DateTime.Now - GetRangeSpan();
            int bucketMinutes = GetBucketMinutes();
            var raw = HardwareHistoryLogger.GetPoints(from);
            string[] keys = GetCurrentKeys();

            var series = keys
                .Select((key, index) => BuildSeries(raw, key, bucketMinutes, index))
                .Where(s => s.Points.Count > 0)
                .ToList();

            Series = series;
            ChartTitle = GetCategoryTitle();
            Threshold = _selectedCategory.Category == TrendCategory.Temperature ? _cfg.AlertTempThreshold : null;
            EmptyText = HasEnabledMetricInCurrentCategory()
                ? LanguageManager.T("Trend.NoData")
                : _selectedCategory.Category == TrendCategory.FrameTime
                    ? LanguageManager.T("Trend.FrameTimeNoEnabled")
                    : LanguageManager.T("Trend.NoEnabled");

            Summary.Clear();
            if (series.Count == 0)
            {
                Summary.Add(new TrendSummaryItem { Text = EmptyText, AccentColor = MediaColor.FromRgb(0, 122, 204) });
            }
            else
            {
                foreach (var s in series)
                {
                    float latest = s.Points[^1].Avg;
                    float max = s.Points.Max(p => p.Max);
                    Summary.Add(new TrendSummaryItem
                    {
                        Text = $"{s.Label}  {FormatMetric(latest, s.Unit)} / {FormatMetric(max, s.Unit)}",
                        AccentColor = s.Color
                    });
                }
            }

            string? prevKey = _selectedRow?.Key;
            Rows.Clear();
            foreach (var s in series)
            {
                int count = s.Points.Sum(p => Math.Max(1, p.Count));
                float avg = count > 0 ? (float)s.Points.Sum(p => p.Avg * Math.Max(1, p.Count)) / count : 0;
                Rows.Add(new TrendRowViewModel
                {
                    Key = s.Key,
                    Name = s.Label,
                    Current = FormatMetric(s.Points[^1].Avg, s.Unit),
                    Avg = FormatMetric(avg, s.Unit),
                    Max = FormatMetric(s.Points.Max(p => p.Max), s.Unit),
                    Min = FormatMetric(s.Points.Min(p => p.Min), s.Unit),
                    Count = count,
                    Color = s.Color
                });
            }
            if (!string.IsNullOrEmpty(prevKey))
            {
                var restore = Rows.FirstOrDefault(r => r.Key.Equals(prevKey, StringComparison.OrdinalIgnoreCase));
                SelectedRow = restore;
            }
            else
            {
                SelectedRow = null;
            }
            HighlightedKey = SelectedRow?.Key;
        }

        private TrendChartSeries BuildSeries(List<HardwareHistoryPoint> raw, string key, int bucketMinutes, int index)
        {
            if (key.Equals(HardwareHistoryLogger.FrameTimeKey, StringComparison.OrdinalIgnoreCase))
                return BuildFrameTimeSeries(raw, bucketMinutes, index);

            var points = raw
                .Where(p => p.Values.ContainsKey(key))
                .Select(p => new { p.Time, Value = p.Values[key] })
                .GroupBy(x => FloorBucket(x.Time, bucketMinutes))
                .Select(g =>
                {
                    int count = g.Sum(x => Math.Max(1, x.Value.Count));
                    float avg = count > 0 ? g.Sum(x => NormalizeValue(key, x.Value.Avg) * Math.Max(1, x.Value.Count)) / count : 0;
                    return new TrendChartPoint
                    {
                        Time = g.Key,
                        Avg = avg,
                        Max = g.Max(x => NormalizeValue(key, x.Value.Max)),
                        Min = g.Min(x => NormalizeValue(key, x.Value.Min)),
                        Count = count
                    };
                })
                .OrderBy(p => p.Time)
                .ToList();

            return new TrendChartSeries
            {
                Key = key,
                Label = GetMetricLabel(key),
                Unit = GetUnit(key),
                Color = SeriesColors[index % SeriesColors.Length],
                Points = points
            };
        }

        private string[] GetCurrentKeys() => _selectedCategory.Category switch
        {
            TrendCategory.Temperature => HardwareHistoryLogger.TemperatureKeys,
            TrendCategory.Load => HardwareHistoryLogger.LoadKeys,
            TrendCategory.Power => HardwareHistoryLogger.PowerKeys,
            TrendCategory.Frequency => HardwareHistoryLogger.FrequencyKeys,
            TrendCategory.Fps => HardwareHistoryLogger.FpsKeys,
            TrendCategory.FrameTime => HardwareHistoryLogger.FrameTimeKeys,
            _ => HardwareHistoryLogger.TemperatureKeys
        };

        private bool HasEnabledMetricInCurrentCategory()
        {
            // Frame time is derived from the FPS history, so it needs the FPS metric enabled.
            var keys = _selectedCategory.Category == TrendCategory.FrameTime
                ? HardwareHistoryLogger.FpsKeys
                : GetCurrentKeys();
            var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            return _cfg.MonitorItems.Any(item => set.Contains(item.Key) && (item.VisibleInPanel || item.VisibleInTaskbar));
        }

        private TrendChartSeries BuildFrameTimeSeries(List<HardwareHistoryPoint> raw, int bucketMinutes, int index)
        {
            var points = raw
                .Where(p => p.Values.TryGetValue("FPS", out var v) && v.Avg > 0.01f)
                .GroupBy(p => FloorBucket(p.Time, bucketMinutes))
                .Select(g =>
                {
                    double sum = 0;
                    int count = 0;
                    float maxFrame = 0f;
                    float minFrame = float.MaxValue;
                    foreach (var p in g)
                    {
                        if (!p.Values.TryGetValue("FPS", out var fps) || fps.Avg <= 0.01f) continue;
                        int samples = Math.Max(1, fps.Count);
                        float avgFrame = 1000f / fps.Avg;
                        float slowestFrame = fps.Min > 0.01f ? 1000f / fps.Min : avgFrame;
                        float fastestFrame = fps.Max > 0.01f ? 1000f / fps.Max : avgFrame;
                        sum += avgFrame * samples;
                        count += samples;
                        if (slowestFrame > maxFrame) maxFrame = slowestFrame;
                        if (fastestFrame < minFrame) minFrame = fastestFrame;
                    }
                    if (count == 0) return null;
                    return new TrendChartPoint
                    {
                        Time = g.Key,
                        Avg = (float)(sum / count),
                        Max = maxFrame,
                        Min = minFrame,
                        Count = count
                    };
                })
                .Where(p => p != null)
                .Select(p => p!)
                .OrderBy(p => p.Time)
                .ToList();

            return new TrendChartSeries
            {
                Key = HardwareHistoryLogger.FrameTimeKey,
                Label = GetMetricLabel(HardwareHistoryLogger.FrameTimeKey),
                Unit = "ms",
                Color = SeriesColors[index % SeriesColors.Length],
                Points = points
            };
        }

        private string GetCategoryTitle() => _selectedCategory.Category switch
        {
            TrendCategory.Temperature => LanguageManager.T("Trend.Temperature"),
            TrendCategory.Load => LanguageManager.T("Trend.Load"),
            TrendCategory.Power => LanguageManager.T("Trend.Power"),
            TrendCategory.Frequency => LanguageManager.T("Trend.Frequency"),
            TrendCategory.Fps => "FPS",
            TrendCategory.FrameTime => LanguageManager.T("Trend.FrameTime") + ", ms",
            _ => LanguageManager.T("Menu.MonitorHistory")
        };

        private TimeSpan GetRangeSpan() => _selectedRange.Range switch
        {
            TrendRange.Hour1 => TimeSpan.FromHours(1),
            TrendRange.Day1 => TimeSpan.FromDays(1),
            TrendRange.Day7 => TimeSpan.FromDays(7),
            _ => TimeSpan.FromHours(1)
        };

        private int GetBucketMinutes() => _selectedRange.Range switch
        {
            TrendRange.Hour1 => 1,
            TrendRange.Day1 => 5,
            TrendRange.Day7 => 60,
            _ => 1
        };

        private string GetMetricLabel(string key)
        {
            if (key.Equals(HardwareHistoryLogger.FrameTimeKey, StringComparison.OrdinalIgnoreCase))
                return LanguageManager.T("Trend.FrameTime");
            var item = _cfg.MonitorItems.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            string label = item != null ? MetricLabelResolver.ResolveLabel(item) : "";
            if (string.IsNullOrWhiteSpace(label)) label = LanguageManager.T("Items." + key);
            return string.IsNullOrWhiteSpace(label) ? key : label;
        }

        private static string GetUnit(string key)
        {
            if (key.Equals(HardwareHistoryLogger.FrameTimeKey, StringComparison.OrdinalIgnoreCase))
                return "ms";
            var type = MetricUtils.GetType(key);
            return type switch
            {
                MetricType.Temperature => "°C",
                MetricType.Percent => "%",
                MetricType.Memory => "%",
                MetricType.Frequency => "GHz",
                MetricType.Power => "W",
                MetricType.FPS => "FPS",
                _ => ""
            };
        }

        private static float NormalizeValue(string key, float value)
            => MetricUtils.GetType(key) == MetricType.Frequency ? value / 1000f : value;

        private static DateTime FloorBucket(DateTime time, int bucketMinutes)
        {
            long ticks = TimeSpan.FromMinutes(bucketMinutes).Ticks;
            return new DateTime(time.Ticks / ticks * ticks);
        }

        private static string FormatMetric(float value, string unit)
        {
            string text = unit == "GHz" ? value.ToString("0.0") : (value >= 100 ? value.ToString("0") : value.ToString("0.#"));
            if (unit == "FPS") return $"{text} FPS";
            if (unit == "ms") return $"{text} ms";
            return text + unit;
        }

        public string BuildCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine(LanguageManager.T("Trend.CsvHeader"));
            foreach (var s in Series)
            {
                foreach (var p in s.Points)
                {
                    sb.Append(p.Time.ToString("yyyy-MM-dd HH:mm")).Append(',')
                      .Append(EscapeCsv(s.Key)).Append(',')
                      .Append(EscapeCsv(s.Label)).Append(',')
                      .Append(p.Avg.ToString("0.###")).Append(',')
                      .Append(p.Max.ToString("0.###")).Append(',')
                      .Append(p.Min.ToString("0.###")).Append(',')
                      .Append(EscapeCsv(s.Unit)).Append(',')
                      .Append(p.Count)
                      .AppendLine();
                }
            }
            return sb.ToString();
        }

        private static string EscapeCsv(string text)
        {
            if (text.Contains('"') || text.Contains(',') || text.Contains('\n'))
                return "\"" + text.Replace("\"", "\"\"") + "\"";
            return text;
        }

        public void Dispose()
        {
            _timer.Stop();
        }
    }
}
