using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;
using MediaColor = System.Windows.Media.Color;

namespace LiteMonitor.src.UI.Wpf.ViewModels
{
    public sealed class HardwareInfoNode : ObservableObject
    {
        private bool _isExpanded;
        private string _valueText = "";
        private string _maxText = "";

        public string Text { get; init; } = "";
        public object? Tag { get; init; }
        public ObservableCollection<HardwareInfoNode> Children { get; } = new();
        public ISensor? Sensor { get; init; }
        public SensorType? SensorKind { get; init; }
        public MediaColor ValueColor { get; init; } = MediaColor.FromRgb(0, 0, 0);

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        public string ValueText
        {
            get => _valueText;
            set => SetProperty(ref _valueText, value);
        }

        public string MaxText
        {
            get => _maxText;
            set => SetProperty(ref _maxText, value);
        }

        public void UpdateSensorValues()
        {
            if (Sensor == null) return;
            MaxText = FormatValue(Sensor.Max, Sensor.SensorType);
            ValueText = FormatValue(Sensor.Value, Sensor.SensorType);
        }

        public static MediaColor GetColorByType(SensorType type) => type switch
        {
            SensorType.Temperature => MediaColor.FromRgb(200, 60, 0),
            SensorType.Load => MediaColor.FromRgb(0, 100, 0),
            SensorType.Power => MediaColor.FromRgb(128, 0, 128),
            SensorType.Clock => MediaColor.FromRgb(0, 0, 139),
            SensorType.Fan => MediaColor.FromRgb(0, 110, 140),
            SensorType.Control => MediaColor.FromRgb(90, 90, 90),
            _ => MediaColor.FromRgb(40, 40, 40)
        };

        public static string FormatValue(float? val, SensorType type)
        {
            if (!val.HasValue) return "-";
            float v = val.Value;
            if (type == SensorType.Data) return MetricUtils.FormatDataSize((double)v * 1073741824.0);
            if (type == SensorType.SmallData) return MetricUtils.FormatDataSize((double)v * 1048576.0);
            if (type == SensorType.Throughput)
            {
                string dummy = "NET.Down";
                return MetricUtils.GetValueStr(dummy, v) + MetricUtils.GetUnitStr(dummy, v, MetricUtils.UnitContext.Panel);
            }
            string key = type switch
            {
                SensorType.Voltage => "VOLTAGE",
                SensorType.Clock => "CLOCK",
                SensorType.Temperature => "TEMP",
                SensorType.Load => "LOAD",
                SensorType.Level => "LOAD",
                SensorType.Fan => "FAN",
                SensorType.Power => "POWER",
                _ => ""
            };
            if (string.IsNullOrEmpty(key)) return v.ToString("0.##");
            return MetricUtils.GetValueStr(key, v) + MetricUtils.GetUnitStr(key, v, MetricUtils.UnitContext.Panel);
        }

        public static string SanitizeHardwareName(string? input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            char[] cleanChars = input.Where(c =>
                char.IsLetterOrDigit(c) ||
                c == ' ' || c == '-' || c == '_' || c == '.' ||
                c == '(' || c == ')' || c == '[' || c == ']' ||
                c == '#' || c == '/' || c == '+').ToArray();
            string result = new string(cleanChars).Trim();
            if (result.Length < 2) return LanguageManager.T("HardwareInfo.DeviceFallback");
            while (result.Contains("  ")) result = result.Replace("  ", " ");
            return result;
        }
    }

    public sealed class HardwareInfoViewModel : ObservableObject, IDisposable
    {
        private readonly DispatcherTimer _timer;
        private string _searchText = "";
        private readonly List<HardwareInfoNode> _sensorNodes = new();
        private HardwareInfoNode? _selectedNode;

        public ObservableCollection<HardwareInfoNode> Nodes { get; } = new();

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value ?? ""))
                {
                    RebuildTree(_searchText.Trim());
                }
            }
        }

        public HardwareInfoNode? SelectedNode
        {
            get => _selectedNode;
            set
            {
                if (SetProperty(ref _selectedNode, value)) { }
            }
        }

        public HardwareInfoViewModel()
        {
            RebuildTree("");
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, __) =>
            {
                foreach (var n in _sensorNodes) n.UpdateSensorValues();
            };
            _timer.Start();
        }

        public void RebuildTree(string filter)
        {
            Nodes.Clear();
            _sensorNodes.Clear();
            var computer = HardwareMonitor.Instance?.ComputerInstance;
            if (computer == null || computer.Hardware.Count == 0)
            {
                Nodes.Add(new HardwareInfoNode { Text = LanguageManager.T("HardwareInfo.Initializing") });
                return;
            }

            bool isSearch = !string.IsNullOrEmpty(filter);
            bool isFirst = true;
            foreach (var hw in computer.Hardware)
            {
                var node = BuildHardwareNode(hw, filter, isSearch, isFirst && !isSearch);
                if (node != null) Nodes.Add(node);
                isFirst = false;
            }
        }

        private HardwareInfoNode? BuildHardwareNode(IHardware hw, string filter, bool isSearch, bool expand)
        {
            string typeStr = GetHardwareTypeString(hw.HardwareType);
            string cleanName = HardwareInfoNode.SanitizeHardwareName(hw.Name);
            var hwNode = new HardwareInfoNode
            {
                Text = $"{typeStr} {cleanName}",
                Tag = hw,
                IsExpanded = isSearch || expand
            };
            bool hasContent = false;

            foreach (var group in hw.Sensors.GroupBy(s => s.SensorType).OrderBy(g => g.Key))
            {
                var typeNode = new HardwareInfoNode
                {
                    Text = $"{GetSensorTypeString(group.Key)} {group.Key}",
                    Tag = group.Key,
                    SensorKind = group.Key,
                    IsExpanded = isSearch
                };
                bool groupHasMatch = false;
                foreach (var s in group)
                {
                    if (isSearch && !s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                        !(hw.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
                        continue;

                    var sensorNode = new HardwareInfoNode
                    {
                        Text = s.Name,
                        Tag = s,
                        Sensor = s,
                        SensorKind = s.SensorType,
                        ValueColor = HardwareInfoNode.GetColorByType(s.SensorType)
                    };
                    sensorNode.UpdateSensorValues();
                    typeNode.Children.Add(sensorNode);
                    _sensorNodes.Add(sensorNode);
                    groupHasMatch = true;
                }
                if (groupHasMatch)
                {
                    hwNode.Children.Add(typeNode);
                    hasContent = true;
                }
            }

            foreach (var sub in hw.SubHardware)
            {
                var subNode = BuildHardwareNode(sub, filter, isSearch, false);
                if (subNode != null)
                {
                    hwNode.Children.Add(subNode);
                    hasContent = true;
                }
            }

            if (!isSearch || hasContent || (hw.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
                return hwNode;
            return null;
        }

        public void ExpandAll()
        {
            void Rec(HardwareInfoNode n)
            {
                n.IsExpanded = true;
                foreach (var c in n.Children) Rec(c);
            }
            foreach (var n in Nodes) Rec(n);
        }

        public void CollapseAll()
        {
            void Rec(HardwareInfoNode n)
            {
                n.IsExpanded = false;
                foreach (var c in n.Children) Rec(c);
            }
            foreach (var n in Nodes) Rec(n);
        }

        private static string GetHardwareTypeString(HardwareType type) => type switch
        {
            HardwareType.Cpu => "💻 " + LanguageManager.T("HardwareInfo.TypeCpu"),
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "🎮 " + LanguageManager.T("HardwareInfo.TypeGpu"),
            HardwareType.Memory => "💾 " + LanguageManager.T("HardwareInfo.TypeMemory"),
            HardwareType.Motherboard => "⌨ " + LanguageManager.T("HardwareInfo.TypeMotherboard"),
            HardwareType.Storage => "💽 " + LanguageManager.T("HardwareInfo.TypeStorage"),
            HardwareType.Network => "🌐 " + LanguageManager.T("HardwareInfo.TypeNetwork"),
            HardwareType.SuperIO => "📟 " + LanguageManager.T("HardwareInfo.TypeSuperIO"),
            HardwareType.Cooler => "❄️ " + LanguageManager.T("HardwareInfo.TypeCooler"),
            _ => $"🟢 [{type}]"
        };

        private static string GetSensorTypeString(SensorType type) => type switch
        {
            SensorType.Temperature => "🌡️ " + LanguageManager.T("HardwareInfo.SensorTemperature"),
            SensorType.Load => "⌛ " + LanguageManager.T("HardwareInfo.SensorLoad"),
            SensorType.Fan => "🌀 " + LanguageManager.T("HardwareInfo.SensorFan"),
            SensorType.Power => "⚡ " + LanguageManager.T("HardwareInfo.SensorPower"),
            SensorType.Clock => "⏱️ " + LanguageManager.T("HardwareInfo.SensorClock"),
            SensorType.Control => "🎛️ " + LanguageManager.T("HardwareInfo.SensorControl"),
            SensorType.Voltage => "🔋 " + LanguageManager.T("HardwareInfo.SensorVoltage"),
            SensorType.Data => "📈 " + LanguageManager.T("HardwareInfo.SensorData"),
            SensorType.SmallData => "📶 " + LanguageManager.T("HardwareInfo.SensorSmallData"),
            SensorType.Throughput => "🚀 " + LanguageManager.T("HardwareInfo.SensorThroughput"),
            SensorType.Level => "📉 " + LanguageManager.T("HardwareInfo.SensorLevel"),
            SensorType.Factor => "🔢 " + LanguageManager.T("HardwareInfo.SensorFactor"),
            SensorType.Timing => "⏱️ " + LanguageManager.T("HardwareInfo.SensorTiming"),
            _ => $"🟢 [{type}]"
        };

        public void Dispose()
        {
            _timer.Stop();
        }
    }
}
