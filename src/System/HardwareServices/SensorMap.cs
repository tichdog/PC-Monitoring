using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>

    /// </summary>
    public class SensorMap
    {

        private readonly Dictionary<string, ISensor> _map = new();


        private readonly FanMapper _fanMapper = new FanMapper();



        public class CpuCoreSensors
        {
            public ISensor? Clock;
            public ISensor? Load;
        }
        public List<CpuCoreSensors> CpuCoreCache { get; private set; } = new();


        public IHardware? CachedGpu { get; private set; }

        public bool HasExplicitGpuSelection { get; private set; }

        public ISensor? CpuBusSpeedSensor { get; private set; }

        private DateTime _lastMapBuild = DateTime.MinValue;


        private readonly object _lock = new object();


        private Settings _cfg = null!;




        public bool EnsureFresh(Computer computer, Settings cfg)
        {
            if ((DateTime.Now - _lastMapBuild).TotalMinutes > 10)
            {
                Rebuild(computer, cfg);
                return true;
            }
            return false;
        }

        public void Clear()
        {
            lock (_lock)
            {
                _map.Clear();
                CpuCoreCache.Clear();
                CachedGpu = null;
                HasExplicitGpuSelection = false;
                CpuBusSpeedSensor = null;

            }
        }



        public bool TryGetSensor(string key, out ISensor? sensor)
        {
            lock (_lock)
            {
                return _map.TryGetValue(key, out sensor);
            }
        }

        /// <summary>

        /// </summary>
        public Dictionary<string, ISensor> GetInternalMap()
        {
            lock (_lock)
            {
                return new Dictionary<string, ISensor>(_map);
            }
        }

        public bool IsMappedGpuSensorHardware(IHardware hw)
        {
            lock (_lock)
            {
                foreach (var kv in _map)
                {
                    if (kv.Key.StartsWith("GPU.", StringComparison.OrdinalIgnoreCase) &&
                        ReferenceEquals(kv.Value.Hardware, hw))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        // =======================================================================

        // =======================================================================
        public void Rebuild(Computer computer, Settings cfg)
        {
            _cfg = cfg;

            var newMap = new Dictionary<string, ISensor>(StringComparer.OrdinalIgnoreCase);
            var newCpuCache = new List<CpuCoreSensors>();
            IHardware? newGpu = null;
            ISensor? newBusSensor = null;




            var candidatesMoboTemps = new List<ISensor>(capacity: 10);

            string preferredGpu = cfg.PreferredGpu ?? "";
            IHardware? selectedGpu = HardwareScanner.FindGpuByConfig(computer, preferredGpu);
            bool shouldWarmGpuForMapping = cfg.IsAnyEnabled("GPU") || cfg.WebServerEnabled;


            void RegisterTo(IHardware hw)
            {
                bool isGpuHardware = HardwareScanner.IsGpuHardware(hw);


                if (isGpuHardware &&
                    selectedGpu != null &&
                    !ReferenceEquals(hw, selectedGpu))
                {
                    return;
                }

                if (isGpuHardware && shouldWarmGpuForMapping)
                {
                    TryUpdateGpuForMapping(hw);
                }


                if (hw.HardwareType == HardwareType.Cpu)
                {


                    if (newBusSensor == null)
                    {
                        newBusSensor = hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Clock && s.Name.Contains("Bus Speed"));
                    }


                    var clocks = hw.Sensors.Where(s => s.SensorType == SensorType.Clock && Has(s.Name, "core") && !Has(s.Name, "bus"));

                    foreach (var clock in clocks)
                    {


                        var load = hw.Sensors.FirstOrDefault(s =>
                            s.SensorType == SensorType.Load &&
                            s.Name.EndsWith(clock.Name, StringComparison.OrdinalIgnoreCase));

                        newCpuCache.Add(new CpuCoreSensors { Clock = clock, Load = load });
                    }
                }


                if (isGpuHardware)
                {



                    if (newGpu == null)
                    {
                        newGpu = hw;
                    }


                    var fan = hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Fan);
                    if (fan == null) fan = hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Control);
                    if (fan != null) newMap.TryAdd("GPU.Fan", fan);
                }


                if (hw.HardwareType == HardwareType.Motherboard || hw.HardwareType == HardwareType.SuperIO)
                {
                    foreach (var s in hw.Sensors)
                    {

                        if (s.SensorType == SensorType.Temperature) candidatesMoboTemps.Add(s);
                    }
                }


                foreach (var s in hw.Sensors)
                {
                    string? key = SensorMatcher.Match(hw, s);
                    if (!string.IsNullOrEmpty(key))
                    {
                        if (!newMap.ContainsKey(key))
                        {
                            newMap[key] = s;
                        }
                        else
                        {


                            var existing = newMap[key];




                            if (HardwareRules.GetHwPriority(existing.Hardware) < HardwareRules.GetHwPriority(hw))
                            {
                                continue;
                            }



                            bool existingIsD3D = existing.Name.Contains("D3D", StringComparison.OrdinalIgnoreCase);
                            bool newIsD3D = s.Name.Contains("D3D", StringComparison.OrdinalIgnoreCase);


                            if (existingIsD3D && !newIsD3D)
                            {
                                newMap[key] = s;
                            }

                        }
                    }
                }

                foreach (var sub in hw.SubHardware) RegisterTo(sub);
            }


            var ordered = computer.Hardware.OrderBy(h => HardwareRules.GetHwPriority(h));
            foreach (var hw in ordered) RegisterTo(hw);

            // ============================================

            // ============================================


            if (!newMap.ContainsKey("MOBO.Temp") && candidatesMoboTemps.Count > 0)
            {

                var best = candidatesMoboTemps.FirstOrDefault(x => Has(x.Name, "System"));
                if (best == null) best = candidatesMoboTemps.FirstOrDefault(x => Has(x.Name, "Motherboard"));


                if (best == null) best = candidatesMoboTemps.FirstOrDefault(x => Has(x.Name, "Chipset") || Has(x.Name, "PCH"));


                if (best == null)
                {




                    ISensor? bestSafe = null;
                    float maxSafe = -999f;

                    ISensor? bestFallback = null;
                    float maxFallback = -999f;

                    foreach (var t in candidatesMoboTemps)
                    {
                        if (!t.Value.HasValue) continue;
                        float v = t.Value.Value;


                        if (v > 0 && v < 95 && v > maxFallback)
                        {
                            maxFallback = v;
                            bestFallback = t;
                        }



                        if (v >= 15 && v <= 68 && v > maxSafe)
                        {
                            maxSafe = v;
                            bestSafe = t;
                        }
                    }


                    best = bestSafe ?? bestFallback;
                }

                if (best != null) newMap["MOBO.Temp"] = best;
            }


            if (cfg.IsAnyEnabled("CPU.Fan") ||
                cfg.IsAnyEnabled("CPU.Pump") ||
                cfg.IsAnyEnabled("CASE.Fan"))
            {
                _fanMapper.ScanAndMapFans(computer, cfg, newMap);
            }


            lock (_lock)
            {
                _map.Clear();
                foreach (var kv in newMap) _map[kv.Key] = kv.Value;

                CpuCoreCache = newCpuCache;
                CachedGpu = newGpu;
                HasExplicitGpuSelection = selectedGpu != null;
                CpuBusSpeedSensor = newBusSensor;

                _lastMapBuild = DateTime.Now;

            }
        }


        public static bool Has(string source, string sub) => HardwareRules.Has(source, sub);

        private static void TryUpdateGpuForMapping(IHardware hw)
        {
            try
            {
                hw.Update();
            }
            catch
            {

            }
        }
    }
}
