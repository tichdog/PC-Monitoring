using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.Core;
using Debug = System.Diagnostics.Debug;

namespace PCMonitoring.src.SystemServices
{
    public class HardwareValueProvider : IDisposable
    {
        private readonly Computer _computer;
        private readonly Settings _cfg;
        private readonly SensorMap _sensorMap;
        private readonly NetworkManager _networkManager;
        private readonly DiskManager _diskManager;
        private readonly FpsCounter _fpsCounter;
        private readonly object _lock;
        private readonly Dictionary<string, float> _lastValidMap;


        private readonly PerformanceCounterManager _perfManager;
        private readonly ComponentProcessor _componentProcessor;


        private readonly Dictionary<string, float> _tickCache = new();


        private Dictionary<string, ISensor> _manualSensorCache = new();
        private Dictionary<string, IHardware> _deviceHardware = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Dictionary<string, ISensor>> _deviceSensors = new(StringComparer.OrdinalIgnoreCase);

        private const float AutoMoboTempHardMax = 95f;
        private const float ManualMoboTempHardMax = 125f;


        private string _lastPrefCpuFan = "";
        private string _lastPrefCpuPump = "";
        private string _lastPrefCaseFan = "";
        private string _lastPrefMoboTemp = "";
        private string _lastPrefDisk = "";
        private string _lastPrefNet = "";
        private string _lastPrefGpu = "";

        public HardwareValueProvider(Computer c, Settings s, SensorMap map, NetworkManager net, DiskManager disk, FpsCounter fpsCounter,PerformanceCounterManager perfManager, object syncLock, Dictionary<string, float> lastValid)
        {
            _computer = c;
            _cfg = s;
            _sensorMap = map;
            _networkManager = net;
            _diskManager = disk;
            _fpsCounter = fpsCounter;
            _perfManager = perfManager;
            _lock = syncLock;
            _lastValidMap = lastValid;


            _componentProcessor = new ComponentProcessor(c, s, map);
        }


        public void PreCacheAllSensors(SensorMap map)
        {
            var newCache = map.GetInternalMap();


            _lastPrefCpuFan = _cfg.PreferredCpuFan;
            _lastPrefCpuPump = _cfg.PreferredCpuPump;
            _lastPrefCaseFan = _cfg.PreferredCaseFan;
            _lastPrefMoboTemp = _cfg.PreferredMoboTemp;
            _lastPrefDisk = _cfg.PreferredDisk;
            _lastPrefNet = _cfg.PreferredNetwork;
            _lastPrefGpu = _cfg.PreferredGpu ?? "";


            string[] preferredKeys = { "CPU.Fan", "CPU.Pump", "CASE.Fan", "MOBO.Temp" };
            foreach (var key in preferredKeys)
            {
                string pref = (key == "CPU.Fan") ? _lastPrefCpuFan :
                             (key == "CPU.Pump") ? _lastPrefCpuPump :
                             (key == "CASE.Fan") ? _lastPrefCaseFan : _lastPrefMoboTemp;

                SensorType type = (key == "MOBO.Temp") ? SensorType.Temperature : SensorType.Fan;

                if (!string.IsNullOrEmpty(pref) && !pref.Contains("Auto"))
                {
                    var s = FindSensorReverse(pref, type);
                    if (s != null) newCache[key] = s;
                }
            }


            if (!string.IsNullOrEmpty(_lastPrefDisk))
            {
                var disk = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Storage && h.Name.Equals(_lastPrefDisk, StringComparison.OrdinalIgnoreCase));
                if (disk != null)
                {
                    foreach (var s in disk.Sensors)
                    {
                        if (s.SensorType == SensorType.Throughput)
                        {
                            if (SensorMap.Has(s.Name, "read")) newCache["DISK.Read"] = s;
                            else if (SensorMap.Has(s.Name, "write")) newCache["DISK.Write"] = s;
                        }
                    }


                    var bestTemp = DiskManager.FindBestTempSensor(disk);
                    if (bestTemp != null) newCache["DISK.Temp"] = bestTemp;
                }
            }


            if (!string.IsNullOrEmpty(_lastPrefNet))
            {
                var net = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Network && h.Name.Equals(_lastPrefNet, StringComparison.OrdinalIgnoreCase));
                if (net != null)
                {
                    foreach (var s in net.Sensors)
                    {
                        if (s.SensorType == SensorType.Throughput)
                        {
                            if (SensorMap.Has(s.Name, "upload") || SensorMap.Has(s.Name, "sent") || SensorMap.Has(s.Name, "up")) newCache["NET.Up"] = s;
                            else if (SensorMap.Has(s.Name, "download") || SensorMap.Has(s.Name, "received") || SensorMap.Has(s.Name, "down")) newCache["NET.Down"] = s;
                        }
                    }
                }
            }


            lock (_lock)
            {
                _manualSensorCache = newCache;
                _tickCache.Clear();
                _componentProcessor.ClearCache();
                RebuildDeviceCachesLocked();
            }
        }

        /// <summary>

        /// </summary>
        private ISensor? FindSensorReverse(string savedString, SensorType type)
        {
            if (string.IsNullOrEmpty(savedString) || savedString.Contains("Auto"))
                return null;

            int idx = savedString.LastIndexOf('[');
            if (idx < 0) return null;

            string targetSensorName = savedString.Substring(0, idx).Trim();
            string targetHardwareName = savedString.Substring(idx + 1).TrimEnd(']');

            ISensor? SearchBranch(IHardware h)
            {
                foreach (var s in h.Sensors)
                {
                    if (s.SensorType == type && s.Name == targetSensorName)
                        return s;
                }
                foreach (var sub in h.SubHardware)
                {
                    var s = SearchBranch(sub);
                    if (s != null) return s;
                }
                return null;
            }

            foreach (var hw in _computer.Hardware)
            {
                if (hw.Name == targetHardwareName)
                {
                    return SearchBranch(hw);
                }
            }
            return null;
        }

        public void ClearCache()
        {
            lock (_lock)
            {
                _manualSensorCache.Clear();
                _deviceHardware.Clear();
                _deviceSensors.Clear();
                _tickCache.Clear();
                _componentProcessor.ClearCache();
            }
        }

        /// <summary>

        /// </summary>
        public void OnUpdateTickStarted()
        {
            lock (_lock)
            {
                _tickCache.Clear();

                bool gpuChanged = _lastPrefGpu != (_cfg.PreferredGpu ?? "");
                if (gpuChanged)
                {
                    _sensorMap.Rebuild(_computer, _cfg);
                }


                if (gpuChanged ||
                    _lastPrefCpuFan != _cfg.PreferredCpuFan ||
                    _lastPrefCpuPump != _cfg.PreferredCpuPump ||
                    _lastPrefCaseFan != _cfg.PreferredCaseFan ||
                    _lastPrefMoboTemp != _cfg.PreferredMoboTemp ||
                    _lastPrefDisk != _cfg.PreferredDisk ||
                    _lastPrefNet != _cfg.PreferredNetwork)
                {
                    PreCacheAllSensors(_sensorMap);
                }
            }
        }


        // ===========================================================

        // ===========================================================
        public float? GetStartupValue(string key)
        {
            if (_lastValidMap.TryGetValue(key, out float lastVal)) return lastVal;

            bool useCounter = _cfg.UseWinPerCounters && _perfManager.IsInitialized;
            if (!useCounter) return null;

            if (key == "CPU.Load")
            {
                var cpuLoad = _perfManager.GetCpuLoad();
                return cpuLoad.HasValue ? Math.Clamp(cpuLoad.Value, 0f, 100f) : null;
            }

            if (key == "CPU.Clock")
            {
                return _perfManager.GetCpuFreq();
            }

            if (key == "MEM.Load")
            {
                var memData = _perfManager.GetMemoryData();
                if (memData.Load.HasValue && Settings.DetectedRamTotalGB <= 0 && _perfManager.TotalMemoryGB > 0.1f)
                {
                    Settings.DetectedRamTotalGB = _perfManager.TotalMemoryGB;
                }
                return memData.Load;
            }

            if (key == "DISK.Read") return _perfManager.GetDiskRead();
            if (key == "DISK.Write") return _perfManager.GetDiskWrite();
            if (key == "DISK.Activity")
            {
                var diskActive = _perfManager.GetDiskActive();
                return diskActive.HasValue ? Math.Clamp(diskActive.Value, 0f, 100f) : null;
            }

            return null;
        }

        public float? GetValue(string key)
        {


            bool lockTaken = false;
            try
            {
                Monitor.TryEnter(_lock, 10, ref lockTaken);
                if (!lockTaken)
                {




                    if (_lastValidMap.TryGetValue(key, out float lastVal)) return lastVal;
                    return null;
                }


                if (_tickCache.TryGetValue(key, out float cachedVal)) return cachedVal;

                if (DeviceKeys.TryParse(key, out string devPrefix, out string devToken, out string devMetric))
                {
                    float? deviceResult = GetDeviceValue(key, devPrefix, devToken, devMetric);
                    if (deviceResult.HasValue)
                    {
                        _lastValidMap[key] = deviceResult.Value;
                        _tickCache[key] = deviceResult.Value;
                        return deviceResult.Value;
                    }
                    if (_lastValidMap.TryGetValue(key, out float lastDeviceVal)) return lastDeviceVal;
                    return null;
                }


                float? result = null;
                bool skipGenericFallback = false;



                bool useCounter = _cfg.UseWinPerCounters && _perfManager.IsInitialized;


                switch (key)
                {
                    // 1. CPU.Load
                    case "CPU.Load":
                        if (useCounter)
                        {
                            result = _perfManager.GetCpuLoad();
                            if (result.HasValue && result.Value > 100f) result = 100f;
                        }

                        if (result == null)
                        {


                            if (_manualSensorCache.TryGetValue("CPU.Load", out var totalSensor) && totalSensor.Value.HasValue)
                            {
                                result = totalSensor.Value.Value;
                            }


                            if (result == null)
                            {
                                result = _componentProcessor.GetCpuLoad();
                            }

                            if (result == null) result = 0f;
                        }
                        break;

                    // 2. CPU.Temp
                    case "CPU.Temp":
                        result = _componentProcessor.GetCpuTemp();
                        if (result == null && _manualSensorCache.TryGetValue("CPU.Temp", out var fallbackT))
                        {
                            result = fallbackT.Value;
                        }
                        if (result == null) result = 0f;
                        break;


                    case "DATA.DayUp":
                        result = TrafficLogger.GetTodayStats().up;
                        break;
                    case "DATA.DayDown":
                        result = TrafficLogger.GetTodayStats().down;
                        break;


                    case "MEM.Load":
                        if (useCounter)
                        {
                            var memData = _perfManager.GetMemoryData();
                            if (memData.Load.HasValue)
                            {
                                result = memData.Load.Value;
                                if (Settings.DetectedRamTotalGB <= 0 && _perfManager.TotalMemoryGB > 0.1f)
                                {
                                    Settings.DetectedRamTotalGB = _perfManager.TotalMemoryGB;
                                }
                            }
                        }

                        if (result == null)
                        {


                            float? usedVal = null;
                            float? availVal = null;
                            if (_manualSensorCache.TryGetValue("MEM.Used", out var u) && u.Value.HasValue) usedVal = u.Value.Value;
                            if (_manualSensorCache.TryGetValue("MEM.Available", out var a) && a.Value.HasValue) availVal = a.Value.Value;



                            if (usedVal.HasValue && availVal.HasValue)
                            {
                                float memTotal = usedVal.Value + availVal.Value;
                                if (memTotal > 0)
                                {

                                    if (Settings.DetectedRamTotalGB <= 0)
                                    {
                                        Settings.DetectedRamTotalGB = memTotal > 512.0f ? memTotal / 1024.0f : memTotal;
                                    }


                                    result = (usedVal.Value / memTotal) * 100.0f;
                                }
                            }


                            if (result == null && _manualSensorCache.TryGetValue("MEM.Load", out var sLoad) && sLoad.Value.HasValue)
                            {
                                result = sLoad.Value.Value;
                            }
                        }
                        else
                        {
                            break;
                        }
                        break;


                    case "GPU.VRAM":
                        float? used = GetValue("GPU.VRAM.Used");
                        float? total = GetValue("GPU.VRAM.Total");
                        if (used.HasValue && total.HasValue && total > 0)
                        {
                            if (Settings.DetectedGpuVramTotalGB <= 0) Settings.DetectedGpuVramTotalGB = total.Value / 1024f;
                            if (total > 10485760) { used /= 1048576f; total /= 1048576f; }
                            result = used / total * 100f;
                        }
                        else
                        {
                            if (_manualSensorCache.TryGetValue("GPU.VRAM.Load", out var s) && s.Value.HasValue) result = s.Value;
                        }
                        break;


                    case "CPU.Fan":
                    case "CPU.Pump":
                    case "CASE.Fan":
                    case "GPU.Fan":
                        if (_manualSensorCache.TryGetValue(key, out var sFan))
                        {
                            result = sFan.Value;
                        }
                        else
                        {
                            if (_manualSensorCache.TryGetValue(key, out var autoS) && autoS.Value.HasValue)
                                result = autoS.Value.Value;
                        }
                        if (result.HasValue && result.Value < 10000f)
                            _cfg.UpdateMaxRecord(key, result.Value);
                        break;


                    case "MOBO.Temp":
                        skipGenericFallback = true;
                        if (_manualSensorCache.TryGetValue(key, out var sMobo))
                        {
                            result = ReadMoboTemperature(sMobo);
                        }
                        break;

                    case "FPS":
                        result = _fpsCounter.GetFps();
                        break;


                    case "BAT.Percent":
                    case "BAT.Power":
                    case "BAT.Voltage":
                    case "BAT.Current":
                        result = BatteryService.GetBatteryValue(key, _manualSensorCache);
                        break;


                    default:
                        if (key.StartsWith("NET"))
                        {
                            if (_manualSensorCache.TryGetValue(key, out var sNet))
                            {
                                result = sNet.Value;
                            }

                            if (result == null)
                            {
                                result = _networkManager.GetBestValue(key, _computer, _cfg, _lastValidMap, _lock);
                            }
                        }
                        else if (key.StartsWith("DISK"))
                        {
                            bool isSpecificDisk = !string.IsNullOrEmpty(_cfg.PreferredDisk);
                            if (useCounter && !isSpecificDisk)
                            {
                                if (key == "DISK.Read") result = _perfManager.GetDiskRead();
                                else if (key == "DISK.Write") result = _perfManager.GetDiskWrite();
                                else if (key == "DISK.Activity")
                                {
                                    result = _perfManager.GetDiskActive();
                                    if (result.HasValue) result = Math.Clamp(result.Value, 0f, 100f);
                                }
                            }

                            if (result == null && _manualSensorCache.TryGetValue(key, out var sDisk))
                            {
                                result = sDisk.Value;
                            }

                            if (result == null)
                            {
                                result = _diskManager.GetBestValue(key, _computer, _cfg, _lastValidMap, _lock);
                            }
                        }
                        else if (key.Contains("Clock") || key.Contains("Power"))
                        {
                            if (useCounter && key == "CPU.Clock")
                            {
                                result = _perfManager.GetCpuFreq();
                            }

                            if (result == null)
                            {
                                result = _componentProcessor.GetCompositeValue(key, _manualSensorCache);
                            }
                        }
                        break;
                }



                if (!skipGenericFallback && result == null && _manualSensorCache.TryGetValue(key, out var sGen))
                {
                    var val = sGen.Value;
                    if (val.HasValue && !float.IsNaN(val.Value))
                    {
                        _lastValidMap[key] = val.Value;
                        result = val.Value;
                    }
                    else if (_lastValidMap.TryGetValue(key, out var last))
                    {
                        result = last;
                    }
                }


                if (result.HasValue)
                {
                    _tickCache[key] = result.Value;
                    return result.Value;
                }

                return null;
            }
            finally
            {
                if (lockTaken) Monitor.Exit(_lock);
            }
        }

        private float? ReadMoboTemperature(ISensor sensor)
        {
            bool manualSensor = IsManualMoboTemperatureSelected();
            var raw = sensor.Value;
            if (!raw.HasValue || float.IsNaN(raw.Value) || float.IsInfinity(raw.Value) || raw.Value <= 0f)
            {
                return GetLastValidMoboTemperature(manualSensor);
            }

            float value = raw.Value;
            bool overHardMax = manualSensor ? value > ManualMoboTempHardMax : value >= AutoMoboTempHardMax;
            if (overHardMax)
            {
                return GetLastValidMoboTemperature(manualSensor);
            }

            _lastValidMap["MOBO.Temp"] = value;
            return value;
        }

        private bool IsManualMoboTemperatureSelected()
        {
            string pref = _cfg.PreferredMoboTemp ?? "";
            return !string.IsNullOrWhiteSpace(pref) &&
                   !pref.Contains("Auto", StringComparison.OrdinalIgnoreCase);
        }

        private float? GetLastValidMoboTemperature(bool manualSensor)
        {
            float max = manualSensor ? ManualMoboTempHardMax : AutoMoboTempHardMax;
            return _lastValidMap.TryGetValue("MOBO.Temp", out float last) &&
                   last > 0f &&
                   last <= max
                ? last
                : null;
        }

        private void RebuildDeviceCachesLocked()
        {
            var hardware = new Dictionary<string, IHardware>(StringComparer.OrdinalIgnoreCase);
            var sensors = new Dictionary<string, Dictionary<string, ISensor>>(StringComparer.OrdinalIgnoreCase);

            foreach (var hw in _computer.Hardware)
            {
                if (HardwareScanner.IsGpuHardware(hw))
                {
                    string lookup = DeviceKeys.MakeLookupKey("GPU", DeviceKeys.GetToken(hw));
                    hardware[lookup] = hw;
                    var map = new Dictionary<string, ISensor>(StringComparer.OrdinalIgnoreCase);
                    foreach (var s in hw.Sensors)
                    {
                        string? matched = SensorMatcher.Match(hw, s);
                        if (!string.IsNullOrEmpty(matched) && matched.StartsWith("GPU.", StringComparison.OrdinalIgnoreCase))
                        {
                            string m = matched.Substring(4);
                            if (!map.ContainsKey(m) || (m == "Temp" && SensorMap.Has(s.Name, "core") && !SensorMap.Has(map[m].Name, "core")))
                                map[m] = s;
                        }
                        if (s.SensorType == SensorType.Fan || s.SensorType == SensorType.Control)
                        {
                            if (!map.ContainsKey("Fan")) map["Fan"] = s;
                        }
                        if (s.SensorType == SensorType.Clock && !map.ContainsKey("Clock") &&
                            (SensorMap.Has(s.Name, "core") || SensorMap.Has(s.Name, "gpu") || SensorMap.Has(s.Name, "graphics")))
                        {
                            map["Clock"] = s;
                        }
                        if (s.SensorType == SensorType.Power && !map.ContainsKey("Power"))
                        {
                            map["Power"] = s;
                        }
                    }
                    sensors[lookup] = map;
                }
                else if (hw.HardwareType == HardwareType.Storage)
                {
                    string lookup = DeviceKeys.MakeLookupKey("DISK", DeviceKeys.GetToken(hw));
                    hardware[lookup] = hw;
                    var map = new Dictionary<string, ISensor>(StringComparer.OrdinalIgnoreCase);
                    var temp = DiskManager.FindBestTempSensor(hw);
                    if (temp != null) map["Temp"] = temp;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType != SensorType.Throughput) continue;
                        if (SensorMap.Has(s.Name, "read") && !map.ContainsKey("Read")) map["Read"] = s;
                        if (SensorMap.Has(s.Name, "write") && !map.ContainsKey("Write")) map["Write"] = s;
                    }
                    sensors[lookup] = map;
                }
                else if (hw.HardwareType == HardwareType.Cpu)
                {
                    hardware[DeviceKeys.MakeLookupKey("CPU", DeviceKeys.GetToken(hw))] = hw;
                }
            }

            _deviceHardware = hardware;
            _deviceSensors = sensors;
        }

        private static float? ReadSensorValue(ISensor? sensor)
        {
            if (sensor?.Value is float v && !float.IsNaN(v) && !float.IsInfinity(v)) return v;
            return null;
        }

        private float? GetDeviceValue(string key, string prefix, string token, string metric)
        {
            string lookup = DeviceKeys.MakeLookupKey(prefix, token);
            if (!_deviceHardware.TryGetValue(lookup, out var hw)) return null;

            if (prefix.Equals("GPU", StringComparison.OrdinalIgnoreCase))
            {
                if (!_deviceSensors.TryGetValue(lookup, out var map)) return null;
                if (metric.Equals("VRAM", StringComparison.OrdinalIgnoreCase))
                {
                    float? used = ReadSensorValue(map.TryGetValue("VRAM.Used", out var su) ? su : null);
                    float? total = ReadSensorValue(map.TryGetValue("VRAM.Total", out var st) ? st : null);
                    if (used.HasValue && total.HasValue && total.Value > 0f)
                    {
                        double totalGB = total.Value > 10485760f
                            ? total.Value / 1073741824.0
                            : total.Value / 1024.0;
                        if (totalGB > 0) Settings.DetectedGpuVramTotalsByKey[key] = (float)totalGB;
                        return used.Value / total.Value * 100f;
                    }
                    return ReadSensorValue(map.TryGetValue("VRAM.Load", out var sl) ? sl : null);
                }
                if (map.TryGetValue(metric, out var s)) return ReadSensorValue(s);
                return null;
            }

            if (prefix.Equals("DISK", StringComparison.OrdinalIgnoreCase))
            {
                if (!_deviceSensors.TryGetValue(lookup, out var map)) return null;
                if (map.TryGetValue(metric, out var s)) return ReadSensorValue(s);
                return null;
            }

            if (prefix.Equals("CPU", StringComparison.OrdinalIgnoreCase))
            {
                return ReadCpuDeviceValue(hw, metric);
            }
            return null;
        }

        private float? ReadCpuDeviceValue(IHardware hw, string metric)
        {
            if (metric.Equals("Load", StringComparison.OrdinalIgnoreCase))
            {
                double sum = 0; int count = 0;
                foreach (var s in hw.Sensors)
                {
                    if (s.SensorType != SensorType.Load) continue;
                    if (SensorMap.Has(s.Name, "Core") && SensorMap.Has(s.Name, "#") &&
                        !SensorMap.Has(s.Name, "Total") && !SensorMap.Has(s.Name, "SOC") &&
                        !SensorMap.Has(s.Name, "Max") && !SensorMap.Has(s.Name, "Average"))
                    {
                        float? v = ReadSensorValue(s);
                        if (v.HasValue) { sum += v.Value; count++; }
                    }
                }
                if (count > 0) return (float)(sum / count);
                foreach (var s in hw.Sensors)
                {
                    if (s.SensorType == SensorType.Load && (SensorMap.Has(s.Name, "total") || SensorMap.Has(s.Name, "package")))
                    {
                        float? v = ReadSensorValue(s);
                        if (v.HasValue) return v;
                    }
                }
                return null;
            }

            if (metric.Equals("Temp", StringComparison.OrdinalIgnoreCase))
            {
                float? max = null;
                foreach (var s in hw.Sensors)
                {
                    if (s.SensorType != SensorType.Temperature) continue;
                    if (SensorMap.Has(s.Name, "Distance") || SensorMap.Has(s.Name, "Average") || SensorMap.Has(s.Name, "Max")) continue;
                    float? v = ReadSensorValue(s);
                    if (v.HasValue && v.Value > 0 && (!max.HasValue || v.Value > max.Value)) max = v;
                }
                return max;
            }
            return null;
        }

        public void Dispose()
        {
        }
    }
}
