using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Reflection;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.Core;
using System.Linq;
using System.Threading;

namespace PCMonitoring.src.SystemServices
{
    public sealed class HardwareMonitor : IDisposable
    {
        #region Singleton & Events
        public static HardwareMonitor? Instance { get; private set; }
        public event Action? OnValuesUpdated;
        #endregion

        #region Private Fields
        private readonly Settings _cfg;
        private readonly Computer _computer;
        private readonly object _lock = new object();


        private readonly SensorMap _sensorMap;
        private readonly NetworkManager _networkManager;
        private readonly DiskManager _diskManager;
        private readonly FpsCounter _fpsCounter;
        private readonly DriverInstaller _driverInstaller;
        private readonly HardwareValueProvider _valueProvider;


        private readonly PerformanceCounterManager _perfCounterManager;

        private readonly Dictionary<string, float> _lastValidMap = new();


        private volatile bool _isReloading = false;
        private volatile bool _isOpening = false;
        private bool _gpuMapRepairAttempted = false;


        private long _tickCounter = 0;
        private double _secondAccumulator = 0;
        private long _secondsCounter = 0;
        private DateTime _lastTrafficTime = DateTime.Now;
        #endregion

        #region Public Properties

        public IComputer ComputerInstance => _computer;
        public object SyncLock => _lock;
        #endregion

        #region Constructor
        public HardwareMonitor(Settings cfg)
        {
            _cfg = cfg;
            Instance = this;


            _computer = new Computer()
            {





                IsCpuEnabled = true,

                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsNetworkEnabled = true,
                IsStorageEnabled = true,
                IsMotherboardEnabled = true,



                IsControllerEnabled = ShouldEnableController(),


                IsBatteryEnabled = true,


                IsPsuEnabled = false
            };


            _perfCounterManager = new PerformanceCounterManager();


            _sensorMap = new SensorMap();
            _networkManager = new NetworkManager(_perfCounterManager);
            _diskManager = new DiskManager();
            _driverInstaller = new DriverInstaller(cfg, ReloadComputerSafe, ReleaseComputerForDriverInstall);
            _fpsCounter = new FpsCounter(_driverInstaller);


            _valueProvider = new HardwareValueProvider(
                _computer,
                cfg,
                _sensorMap,
                _networkManager,
                _diskManager,
                _fpsCounter,
                _perfCounterManager,
                _lock,
                _lastValidMap
            );


            InitializeAsync();
        }
        #endregion

        #region Public Methods

        public float? Get(string key)
        {
            return _isOpening ? _valueProvider.GetStartupValue(key) : _valueProvider.GetValue(key);
        }

        public string GetNetworkIP() => _networkManager.GetCurrentIP();


        public Task SmartCheckDriver() => _driverInstaller.SmartCheckDriver();


        public void RefreshHardwareConfig()
        {

            bool targetState = ShouldEnableController();


            bool currentState = _computer.IsControllerEnabled;


            if (targetState == currentState) return;




            if (currentState && !targetState)
            {
                System.Diagnostics.Debug.WriteLine($"[HotSwap] Controller disable requested but ignored to avoid reload (Latch Mode).");
                return;
            }


            System.Diagnostics.Debug.WriteLine($"[HotSwap] Controller State Change: {currentState} -> {targetState}");


            Task.Run(() =>
            {

                _computer.IsControllerEnabled = targetState;





                ReloadComputerSafe();
            });
        }

        public void UpdateAll()
        {
            if (_isOpening) return;


            bool needsReload = false;

            try
            {

                double timeDelta = UpdateTiming();


                var requirements = CheckUpdateRequirements();

                _valueProvider.OnUpdateTickStarted();

                lock (_lock)
                {

                    if (_sensorMap.EnsureFresh(_computer, _cfg))
                        _valueProvider.PreCacheAllSensors(_sensorMap);


                    bool isSlowScanTick = (_secondsCounter % 3 == 0);

                    bool needDiskBgScan = (_secondsCounter % 10 == 0);
                    bool repairGpuMapAfterLoop = false;

                    foreach (var hw in _computer.Hardware)
                    {
                        if (hw.HardwareType == HardwareType.Cpu && requirements.NeedCpu) { hw.Update(); continue; }


                        if (IsGpu(hw) && requirements.NeedGpu)
                        {
                            if (!requirements.ForceAll && !requirements.NeedDeviceGpu && !ShouldUpdateGpuHardware(hw)) continue;

                            try
                            {
                                hw.Update();
                                if (ShouldRepairGpuSensorMap()) repairGpuMapAfterLoop = true;
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[GPU Error] Update failed: {ex.Message}");
                                needsReload = true;
                            }
                            continue;
                        }

                        if (hw.HardwareType == HardwareType.Memory && requirements.NeedMem) { hw.Update(); continue; }
                        if (hw.HardwareType == HardwareType.Battery && requirements.NeedBat) { hw.Update(); continue; }

                        if (hw.HardwareType == HardwareType.Network && requirements.NeedNet)
                        {

                            _networkManager.ProcessUpdate(hw, _cfg, timeDelta, isSlowScanTick);
                            continue;
                        }
                        if (hw.HardwareType == HardwareType.Storage && requirements.NeedDisk)
                        {
                            _diskManager.ProcessUpdate(hw, _cfg, isSlowScanTick, needDiskBgScan);
                            if (requirements.NeedDeviceDisk)
                            {
                                try { hw.Update(); } catch { }
                            }
                            continue;
                        }


                        if (IsMoboOrCooler(hw) && requirements.NeedMobo)
                        {



                             if (isSlowScanTick)
                             {
                                 UpdateWithSubHardware(hw);
                             }
                             continue;
                        }
                    }

                    if (repairGpuMapAfterLoop)
                    {
                        RepairGpuSensorMap();
                    }
                }


                SystemOptimizer.RunMaintenanceTasks(_secondsCounter);

                OnValuesUpdated?.Invoke();
            }
            catch { }



            if (needsReload && !_isReloading)
            {
                _isReloading = true;
                System.Diagnostics.Debug.WriteLine("[HardwareMonitor] Hardware change detected, triggering reload...");


                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(2000);
                        ReloadComputerSafe();
                    }
                    finally
                    {
                        _isReloading = false;
                    }
                });
            }
        }

        public void CleanMemory(Action<int>? onProgress = null) => SystemOptimizer.CleanMemory(onProgress);

        public bool SyncDeviceMonitorItems()
        {
            try
            {
                lock (_lock)
                {
                    if (_isOpening || _computer.Hardware.Count == 0) return false;
                    return DeviceMonitorSyncService.Sync(_computer, _cfg, saveIfChanged: true);
                }
            }
            catch { return false; }
        }

        public void Dispose()
        {

            lock (_lock)
            {
                try
                {

                    _computer.Close();
                }
                catch (Exception ex)
                {

                    System.Diagnostics.Debug.WriteLine($"Dispose Error: {ex.Message}");
                }
            }

            _valueProvider.Dispose();
            _perfCounterManager.Dispose();
            _fpsCounter.Dispose();
            _networkManager.ClearCache();
            _diskManager.ClearCache();
        }
        #endregion

        #region Private Helpers (Logic)

        private void InitializeAsync()
        {
            Task.Run(async () =>
            {
                _isOpening = true;
                try
                {

                    _perfCounterManager.InitializeAsync();

                    lock (_lock)
                    {


                        _computer.Open();
                        WarmUpMotherboardSensors();
                        WarmUpBatterySensors();


                        _sensorMap.Rebuild(_computer, _cfg);


                        _valueProvider.PreCacheAllSensors(_sensorMap);
                    }

                    _isOpening = false;


                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(3000);

                        lock (_lock)
                        {
                            DisableSensorHistory();
                        }


                        GC.Collect(2, GCCollectionMode.Forced, true, true);
                        SystemOptimizer.TrimWorkingSet();
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Init Error: {ex.Message}");
                }
                finally
                {
                    _isOpening = false;
                }
            });
        }


        private bool ShouldEnableController()
        {


            if (_cfg.IsAnyEnabled("CPU.Fan")) return true;
            if (_cfg.IsAnyEnabled("CPU.Pump")) return true;
            if (_cfg.IsAnyEnabled("CASE.Fan")) return true;
            return false;
        }

        private void WarmUpMotherboardSensors()
        {


            foreach (var hw in _computer.Hardware)
            {
                if (IsMotherboardSensorHardware(hw))
                {
                    try { UpdateWithSubHardware(hw); }
                    catch { }
                }
            }
        }

        private void WarmUpBatterySensors()
        {


            foreach (var hw in _computer.Hardware)
            {
                if (hw.HardwareType == HardwareType.Battery)
                {
                    try { hw.Update(); }
                    catch { }
                }
            }
        }

        private double UpdateTiming()
        {

            _tickCounter++;


            DateTime now = DateTime.Now;
            double timeDelta = (now - _lastTrafficTime).TotalSeconds;
            _lastTrafficTime = now;
            if (timeDelta > 5.0) timeDelta = 0;





            _secondAccumulator += timeDelta;
            while (_secondAccumulator >= 1.0)
            {
                _secondAccumulator -= 1.0;
                _secondsCounter++;
            }

            return timeDelta;
        }

        private (bool ForceAll, bool NeedCpu, bool NeedGpu, bool NeedMem, bool NeedNet, bool NeedDisk, bool NeedBat, bool NeedMobo, bool NeedDeviceGpu, bool NeedDeviceDisk, double TimeDelta) CheckUpdateRequirements()
        {

            bool useCounter = _cfg.UseWinPerCounters && _perfCounterManager.IsInitialized;

            bool forceAll = _cfg.WebServerEnabled;

            bool needDeviceGpu = _cfg.MonitorItems.Any(x =>
                (x.VisibleInPanel || x.VisibleInTaskbar) && DeviceKeys.IsDeviceKey(x.Key, "GPU"));
            bool needDeviceDisk = _cfg.MonitorItems.Any(x =>
                (x.VisibleInPanel || x.VisibleInTaskbar) && DeviceKeys.IsDeviceKey(x.Key, "DISK"));

            bool needCpu = forceAll || _cfg.IsAnyEnabled("CPU");

            bool needGpu = forceAll || _cfg.IsAnyEnabled("GPU") || needDeviceGpu;

            bool needMem = forceAll || (_cfg.IsAnyEnabled("MEM") && !useCounter);

            bool needNet = forceAll || _cfg.IsAnyEnabled("NET") || _cfg.IsAnyEnabled("DATA");

            bool needBat = forceAll || _cfg.IsAnyEnabled("BAT");

            bool needDiskTemp = _cfg.IsAnyEnabled("DISK.Temp");
            bool hasSpecificDisk = !string.IsNullOrEmpty(_cfg.PreferredDisk);
            bool needDiskSpeed = _cfg.IsAnyEnabled("DISK") && (!useCounter || hasSpecificDisk);
            bool needDisk = forceAll || needDiskSpeed || needDiskTemp || needDeviceDisk;

            bool needMobo = forceAll ||
                _cfg.IsAnyEnabled("MOBO") ||
                _cfg.IsAnyEnabled("CPU.Fan") ||
                _cfg.IsAnyEnabled("CPU.Pump") ||
                _cfg.IsAnyEnabled("CASE.Fan");

            return (forceAll, needCpu, needGpu, needMem, needNet, needDisk, needBat, needMobo, needDeviceGpu, needDeviceDisk, 0);
        }

        private void ReloadComputerSafe()
        {
            try
            {
                lock (_lock)
                {

                    _networkManager.ClearCache();
                    _diskManager.ClearCache();
                    _sensorMap.Clear();
                    _gpuMapRepairAttempted = false;

                    _valueProvider.ClearCache();


                    HardwareScanner.ClearCache();


                    UIUtils.ClearStringPool();


                    if (_computer != null)
                    {
                        _computer.Accept(new HardwareVisitor(h => { }));
                        _computer.Close();


                        _computer.Hardware.Clear();
                    }

                    _computer.Open();
                    WarmUpMotherboardSensors();
                    WarmUpBatterySensors();

                    DisableSensorHistory();


                    _sensorMap.Rebuild(_computer, _cfg);
                    _valueProvider.PreCacheAllSensors(_sensorMap);
                }


                GC.Collect();
                SystemOptimizer.TrimWorkingSet();
            }
            catch { }
        }

        private void ReleaseComputerForDriverInstall()
        {
            try
            {
                lock (_lock)
                {
                    _networkManager.ClearCache();
                    _diskManager.ClearCache();
                    _sensorMap.Clear();
                    _gpuMapRepairAttempted = false;
                    _valueProvider.ClearCache();
                    HardwareScanner.ClearCache();

                    try
                    {
                        _computer.Accept(new HardwareVisitor(h => { }));
                        _computer.Close();
                        _computer.Hardware.Clear();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[DriverInstaller] Ошибка освобождения мониторинга оборудования: {ex.Message}");
                    }
                }
            }
            catch { }
        }

        // =========================================================


        // =========================================================
        private void DisableSensorHistory()
        {
            try { _computer.Accept(new DisableHistoryVisitor()); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[MemoryFix] Failed: {ex.Message}"); }
        }


        private void UpdateWithSubHardware(IHardware hw)
        {
            hw.Update();
            foreach (var sub in hw.SubHardware) UpdateWithSubHardware(sub);
        }

        private static bool IsGpu(IHardware hw)
        {
            return hw.HardwareType == HardwareType.GpuNvidia ||
                   hw.HardwareType == HardwareType.GpuAmd ||
                   hw.HardwareType == HardwareType.GpuIntel;
        }

        private bool ShouldUpdateGpuHardware(IHardware hw)
        {
            var activeGpu = _sensorMap.CachedGpu;
            if (activeGpu == null) return true;


            if (_sensorMap.HasExplicitGpuSelection)
            {
                return ReferenceEquals(hw, activeGpu);
            }


            return ReferenceEquals(hw, activeGpu) || _sensorMap.IsMappedGpuSensorHardware(hw);
        }

        private bool ShouldRepairGpuSensorMap()
        {
            if (_gpuMapRepairAttempted || !_cfg.IsAnyEnabled("GPU")) return false;

            if (IsEnabledGpuSensorMissing("GPU.Load")) return true;
            if (IsEnabledGpuSensorMissing("GPU.Temp")) return true;
            if (IsEnabledGpuSensorMissing("GPU.Fan")) return true;

            if (_cfg.IsAnyEnabled("GPU.VRAM") &&
                !HasMappedSensor("GPU.VRAM.Used") &&
                !HasMappedSensor("GPU.VRAM.Total") &&
                !HasMappedSensor("GPU.VRAM.Load"))
            {
                return true;
            }

            return false;
        }

        private bool IsEnabledGpuSensorMissing(string key)
        {
            return _cfg.IsAnyEnabled(key) && !HasMappedSensor(key);
        }

        private bool HasMappedSensor(string key)
        {
            return _sensorMap.TryGetSensor(key, out var sensor) && sensor != null;
        }

        private void RepairGpuSensorMap()
        {
            if (_gpuMapRepairAttempted) return;

            _gpuMapRepairAttempted = true;
            _sensorMap.Rebuild(_computer, _cfg);
            _valueProvider.PreCacheAllSensors(_sensorMap);
        }

        private static bool IsMoboOrCooler(IHardware hw)
        {
            return hw.HardwareType == HardwareType.Motherboard ||
                   hw.HardwareType == HardwareType.SuperIO ||
                   hw.HardwareType == HardwareType.Cooler;
        }

        private static bool IsMotherboardSensorHardware(IHardware hw)
        {
            return hw.HardwareType == HardwareType.Motherboard ||
                   hw.HardwareType == HardwareType.SuperIO;
        }
        #endregion

        #region Static UI Helpers (Delegated to HardwareScanner)
        public static string GenerateSmartName(ISensor sensor, IHardware hardware) =>
            HardwareScanner.GenerateSmartName(sensor, hardware, Instance!._computer);

        public static List<string> ListAllNetworks() => HardwareScanner.ListAllNetworks(Instance!._computer);

        public static List<string> ListAllDisks() => HardwareScanner.ListAllDisks(Instance!._computer);

        public static List<string> ListAllGpus()
        {
            lock (Instance!._lock)
                return HardwareScanner.ListAllGpus(Instance!._computer);
        }

        public static List<HardwareScanner.GpuOption> ListAllGpuOptions()
        {
            lock (Instance!._lock)
                return HardwareScanner.ListAllGpuOptions(Instance!._computer);
        }

        public static List<string> ListAllFans() => HardwareScanner.ListAllFans(Instance!._computer, Instance!._lock);

        public static List<string> ListAllMoboTemps() => HardwareScanner.ListAllMoboTemps(Instance!._computer, Instance!._lock);
        #endregion

        #region Inner Visitors

        /// <summary>

        /// </summary>
        private class DisableHistoryVisitor : IVisitor
        {
            public void VisitComputer(IComputer computer) => computer.Traverse(this);
            public void VisitHardware(IHardware hardware)
            {
                foreach (var sub in hardware.SubHardware) sub.Accept(this);
                foreach (var sensor in hardware.Sensors) VisitSensor(sensor);
            }
            public void VisitSensor(ISensor sensor)
            {


                try
                {
                    var prop = sensor.GetType().GetProperty("ValuesTimeWindow");
                    if (prop != null && prop.CanWrite) prop.SetValue(sensor, TimeSpan.Zero);
                }
                catch { }
            }
            public void VisitParameter(IParameter parameter) { }
        }


        private class HardwareVisitor : IVisitor
        {
            private readonly Action<IHardware> _action;
            public HardwareVisitor(Action<IHardware> action) { _action = action; }
            public void VisitComputer(IComputer computer) => computer.Traverse(this);
            public void VisitHardware(IHardware hardware)
            {
                _action(hardware);
                foreach (var sub in hardware.SubHardware) sub.Accept(this);
            }
            public void VisitSensor(ISensor sensor) { }
            public void VisitParameter(IParameter parameter) { }
        }
        #endregion
    }
}
