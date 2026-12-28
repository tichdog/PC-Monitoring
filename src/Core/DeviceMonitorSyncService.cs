using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.SystemServices;

namespace PCMonitoring.src.Core
{
    public static class DeviceMonitorSyncService
    {
        private static bool _showAllInitialized;
        private static bool _lastShowAll;

        private sealed class DesiredItem
        {
            public string Key = "";
            public string Label = "";
            public string ShortLabel = "";
            public string Group = "";
        }

        private static readonly string[] GpuMetrics = { "Load", "Temp", "VRAM", "Clock", "Power", "Fan" };
        private static readonly string[] DiskMetrics = { "Read", "Write", "Temp" };
        private static readonly string[] CpuMetrics = { "Load", "Temp" };

        public static bool Sync(Computer computer, Settings cfg, bool saveIfChanged = true)
        {
            if (computer == null || cfg == null) return false;
            bool changed = false;
            var desired = new List<DesiredItem>();

            var gpus = computer.Hardware
                .Where(HardwareScanner.IsGpuHardware)
                .OrderBy(HardwareRules.GetHwPriority)
                .ThenBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (int i = 0; i < gpus.Count; i++)
            {
                var hw = gpus[i];
                string token = DeviceKeys.GetToken(hw);
                string name = string.IsNullOrWhiteSpace(hw.Name) ? token : hw.Name;
                foreach (string metric in GpuMetrics)
                {
                    if (!SupportsGpuMetric(hw, metric)) continue;
                    desired.Add(MakeDesired("GPU", token, name, metric, i + 1));
                }
            }

            var disks = computer.Hardware
                .Where(h => h.HardwareType == HardwareType.Storage)
                .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            for (int i = 0; i < disks.Count; i++)
            {
                var hw = disks[i];
                string token = DeviceKeys.GetToken(hw);
                string name = string.IsNullOrWhiteSpace(hw.Name) ? token : hw.Name;
                foreach (string metric in DiskMetrics)
                {
                    if (!SupportsDiskMetric(hw, metric)) continue;
                    desired.Add(MakeDesired("DISK", token, name, metric, i + 1));
                }
            }

            var cpus = computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToList();
            if (cpus.Count > 1)
            {
                for (int i = 0; i < cpus.Count; i++)
                {
                    var hw = cpus[i];
                    string token = DeviceKeys.GetToken(hw);
                    string name = string.IsNullOrWhiteSpace(hw.Name) ? token : hw.Name;
                    foreach (string metric in CpuMetrics)
                    {
                        if (!SupportsCpuMetric(hw, metric)) continue;
                        desired.Add(MakeDesired("CPU", token, name, metric, i + 1));
                    }
                }
            }

            var validKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (cfg.MonitorItems)
            {
                foreach (var d in desired)
                {
                    validKeys.Add(d.Key);
                    var item = cfg.MonitorItems.FirstOrDefault(x => x.Key.Equals(d.Key, StringComparison.OrdinalIgnoreCase));
                    if (item == null)
                    {
                        var newItem = new MonitorItemConfig
                        {
                            Key = d.Key,
                            UserLabel = "",
                            DynamicLabel = d.Label,
                            TaskbarLabel = "",
                            DynamicTaskbarLabel = d.ShortLabel,
                            VisibleInPanel = cfg.ShowAllDevices,
                            VisibleInTaskbar = false
                        };
                        InsertDeviceItem(cfg, newItem, d.Group);
                        changed = true;
                    }
                    else
                    {
                        if (!string.Equals(item.DynamicLabel, d.Label, StringComparison.Ordinal))
                        {
                            item.DynamicLabel = d.Label;
                            changed = true;
                        }
                        if (!string.Equals(item.DynamicTaskbarLabel, d.ShortLabel, StringComparison.Ordinal))
                        {
                            item.DynamicTaskbarLabel = d.ShortLabel;
                            changed = true;
                        }
                    }
                }

                if (!_showAllInitialized)
                {
                    _lastShowAll = cfg.ShowAllDevices;
                    _showAllInitialized = true;
                }
                else if (_lastShowAll != cfg.ShowAllDevices)
                {
                    foreach (var item in cfg.MonitorItems.Where(x => DeviceKeys.IsAnyDeviceKey(x.Key)))
                    {
                        if (item.VisibleInPanel != cfg.ShowAllDevices)
                        {
                            item.VisibleInPanel = cfg.ShowAllDevices;
                            changed = true;
                        }
                    }
                    _lastShowAll = cfg.ShowAllDevices;
                }

                if (computer.Hardware.Count > 0)
                {
                    var orphans = cfg.MonitorItems
                        .Where(x => DeviceKeys.IsAnyDeviceKey(x.Key) && !validKeys.Contains(x.Key))
                        .ToList();
                    foreach (var orphan in orphans)
                    {
                        cfg.MonitorItems.Remove(orphan);
                        changed = true;
                    }
                }
            }

            if (changed && saveIfChanged) cfg.Save();
            return changed;
        }

        private static DesiredItem MakeDesired(string prefix, string token, string deviceName, string metric, int index)
        {
            string itemsKey = $"Items.{prefix}.{metric}";
            string labelBase = LanguageManager.T(itemsKey);
            if (string.IsNullOrEmpty(labelBase) || labelBase == itemsKey) labelBase = metric;

            string shortKey = $"Short.{prefix}.{metric}";
            string shortBase = LanguageManager.T(shortKey);
            if (string.IsNullOrEmpty(shortBase) || shortBase == shortKey || shortBase == " ") shortBase = prefix;

            return new DesiredItem
            {
                Key = $"{prefix}.{token}.{metric}",
                Label = $"{labelBase} · {deviceName}",
                ShortLabel = $"{shortBase}{index}",
                Group = prefix
            };
        }

        private static void InsertDeviceItem(Settings cfg, MonitorItemConfig item, string group)
        {
            var groupItems = cfg.MonitorItems
                .Where(x => x.UIGroup.Equals(group, StringComparison.OrdinalIgnoreCase))
                .ToList();
            int targetSort = groupItems.Count > 0
                ? groupItems.Max(x => x.SortIndex) + 1
                : (cfg.MonitorItems.Count > 0 ? cfg.MonitorItems.Max(x => x.SortIndex) + 1 : 100);
            foreach (var m in cfg.MonitorItems)
            {
                if (m.SortIndex >= targetSort) m.SortIndex++;
            }
            item.SortIndex = targetSort;

            int targetTb = cfg.MonitorItems.Count > 0
                ? cfg.MonitorItems.Max(x => x.TaskbarSortIndex) + 1
                : targetSort;
            foreach (var m in cfg.MonitorItems)
            {
                if (m.TaskbarSortIndex >= targetTb) m.TaskbarSortIndex++;
            }
            item.TaskbarSortIndex = targetTb;
            cfg.MonitorItems.Add(item);
        }

        private static bool SupportsGpuMetric(IHardware hw, string metric)
        {
            foreach (var s in hw.Sensors)
            {
                if (metric == "Fan" && (s.SensorType == SensorType.Fan || s.SensorType == SensorType.Control)) return true;
                if (metric == "Power" && s.SensorType == SensorType.Power) return true;
                if (metric == "Clock" && s.SensorType == SensorType.Clock &&
                    (SensorMap.Has(s.Name, "core") || SensorMap.Has(s.Name, "gpu") || SensorMap.Has(s.Name, "graphics"))) return true;

                string? matched = SensorMatcher.Match(hw, s);
                if (string.IsNullOrEmpty(matched)) continue;
                if (metric == "Load" && matched == "GPU.Load") return true;
                if (metric == "Temp" && matched == "GPU.Temp") return true;
                if (metric == "VRAM" && matched.StartsWith("GPU.VRAM.", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool SupportsDiskMetric(IHardware hw, string metric)
        {
            if (metric == "Temp") return DiskManager.FindBestTempSensor(hw) != null;
            foreach (var s in hw.Sensors)
            {
                if (s.SensorType != SensorType.Throughput) continue;
                if (metric == "Read" && SensorMap.Has(s.Name, "read")) return true;
                if (metric == "Write" && SensorMap.Has(s.Name, "write")) return true;
            }
            return false;
        }

        private static bool SupportsCpuMetric(IHardware hw, string metric)
        {
            foreach (var s in hw.Sensors)
            {
                if (metric == "Load" && s.SensorType == SensorType.Load) return true;
                if (metric == "Temp" && s.SensorType == SensorType.Temperature) return true;
            }
            return false;
        }
    }
}
