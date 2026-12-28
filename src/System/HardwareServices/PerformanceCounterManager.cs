using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>



    /// </summary>
    public class PerformanceCounterManager : IDisposable
    {

        private PerformanceCounter? _cpuLoadCounter;
        private PerformanceCounter? _cpuActualFreqCounter;
        private PerformanceCounter? _cpuProcessorFreqCounter;
        private PerformanceCounter? _cpuFreqCounter;
        private PerformanceCounter? _ramAvailableCounter;
        private PerformanceCounter? _diskReadCounter;
        private PerformanceCounter? _diskWriteCounter;
        private PerformanceCounter? _diskActiveCounter;
        private PerformanceCounter? _uptimeCounter;






        private PerformanceCounter? _smbClientReadCounter;
        private PerformanceCounter? _smbClientWriteCounter;
        private PerformanceCounter? _smbServerReadCounter;
        private PerformanceCounter? _smbServerWriteCounter;


        private float _cpuBaseFreq = 0;
        private float _totalMemoryMB = 0;

        /// <summary>

        /// </summary>
        public bool IsInitialized { get; private set; } = false;

        /// <summary>

        /// </summary>
        public float TotalMemoryGB => _totalMemoryMB / 1024f;

        /// <summary>


        /// </summary>
        public void InitializeAsync()
        {
            Task.Run(() =>
            {
                try
                {

                    InitStaticHardwareInfo();







                    _cpuLoadCounter = CreateCounter("Processor Information", "% Processor Utility", "_Total");

                    if (_cpuLoadCounter == null)
                        _cpuLoadCounter = CreateCounter("Processor Information", "% Processor Time", "_Total");

                    if (_cpuLoadCounter == null)
                        _cpuLoadCounter = CreateCounter("Processor", "% Processor Time", "_Total");


                    _cpuActualFreqCounter = CreateCounter("Processor Information", "Actual Frequency", "_Total");
                    _cpuProcessorFreqCounter = CreateCounter("Processor Information", "Processor Frequency", "_Total");
                    _cpuFreqCounter = CreateCounter("Processor Information", "% Processor Performance", "_Total");
                    if (_cpuFreqCounter == null)
                        _cpuFreqCounter = CreateCounter("Processor", "% Processor Performance", "_Total");


                    _ramAvailableCounter = CreateCounter("Memory", "Available MBytes");


                    _diskReadCounter = CreateCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
                    _diskWriteCounter = CreateCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
                    _diskActiveCounter = CreateCounter("PhysicalDisk", "% Disk Time", "_Total");


                    _uptimeCounter = CreateCounter("System", "System Up Time");


                    // Client: Read/Write Bytes/sec
                    _smbClientReadCounter = CreateCounter("SMB Client Shares", "Read Bytes/sec", "_Total");
                    _smbClientWriteCounter = CreateCounter("SMB Client Shares", "Write Bytes/sec", "_Total");

                    // Server: Received/Sent Bytes/sec
                    _smbServerReadCounter = CreateCounter("SMB Server Shares", "Received Bytes/sec", "_Total");
                    _smbServerWriteCounter = CreateCounter("SMB Server Shares", "Sent Bytes/sec", "_Total");







                    SafeRead(_cpuLoadCounter);
                    SafeRead(_cpuActualFreqCounter);
                    SafeRead(_cpuProcessorFreqCounter);
                    SafeRead(_cpuFreqCounter);
                    SafeRead(_ramAvailableCounter);
                    SafeRead(_diskReadCounter);
                    SafeRead(_diskWriteCounter);
                    SafeRead(_diskActiveCounter);
                    SafeRead(_uptimeCounter);

                    SafeRead(_smbClientReadCounter);
                    SafeRead(_smbClientWriteCounter);
                    SafeRead(_smbServerReadCounter);
                    SafeRead(_smbServerWriteCounter);

                    IsInitialized = true;
                }
                catch
                {


                }
            });
        }

        /// <summary>

        /// </summary>
        private PerformanceCounter? CreateCounter(string category, string counter, string instance = "")
        {
            try
            {
                if (!PerformanceCounterCategory.Exists(category)) return null;
                return string.IsNullOrEmpty(instance)
                    ? new PerformanceCounter(category, counter)
                    : new PerformanceCounter(category, counter, instance);
            }
            catch
            {
                return null;
            }
        }

        private void InitStaticHardwareInfo()
        {

            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                    if (key != null)
                    {
                        var val = key.GetValue("~MHz");
                        if (val is int freq) _cpuBaseFreq = freq;
                    }
                }
            }
            catch { }

            if (_cpuBaseFreq <= 0) _cpuBaseFreq = 2500;


            try
            {
                MEMORYSTATUSEX memStatus = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(memStatus))
                {
                    _totalMemoryMB = memStatus.ullTotalPhys / 1024f / 1024f;
                }
            }
            catch { }

            if (_totalMemoryMB <= 0) _totalMemoryMB = 16 * 1024;
        }

        // ==========================================

        // ==========================================

        public float? GetCpuLoad()
        {
            var val = SafeRead(_cpuLoadCounter);

            return val > 100f ? 100f : val;
        }

        public float? GetCpuFreq()
        {
            var actualFreq = SafeRead(_cpuActualFreqCounter);
            if (IsValidCpuFrequency(actualFreq)) return actualFreq;

            var processorFreq = SafeRead(_cpuProcessorFreqCounter);
            var percent = SafeRead(_cpuFreqCounter);
            return ResolveCpuFrequency(processorFreq, percent, _cpuBaseFreq);
        }

        private static float? ResolveCpuFrequency(float? processorFreq, float? percent, float registryFreq)
        {

            float baseFreq = IsValidCpuFrequency(processorFreq) ? processorFreq!.Value : registryFreq;
            if (percent.HasValue)
            {
                if (!float.IsFinite(percent.Value) || percent.Value <= 0 || !IsValidCpuFrequency(baseFreq)) return null;
                float calculated = baseFreq * (percent.Value / 100.0f);
                return IsValidCpuFrequency(calculated) ? calculated : null;
            }


            return IsValidCpuFrequency(processorFreq) ? processorFreq : null;
        }

        private static bool IsValidCpuFrequency(float? value)
        {
            return value.HasValue &&
                   value.Value > 0f &&
                   value.Value < 10000f &&
                   !float.IsNaN(value.Value) &&
                   !float.IsInfinity(value.Value);
        }

        /// <summary>


        /// </summary>
        public (float? Load, float? UsedGB) GetMemoryData()
        {
            var availableMB = SafeRead(_ramAvailableCounter);
            if (availableMB.HasValue && _totalMemoryMB > 0)
            {
                float usedMB = _totalMemoryMB - availableMB.Value;
                float load = (usedMB / _totalMemoryMB) * 100f;
                float usedGB = usedMB / 1024f;
                return (load, usedGB);
            }
            return (null, null);
        }

        public float? GetDiskRead() => SafeRead(_diskReadCounter);
        public float? GetDiskWrite() => SafeRead(_diskWriteCounter);
        public float? GetDiskActive() => SafeRead(_diskActiveCounter);
        public float? GetUptime() => SafeRead(_uptimeCounter);

        /// <summary>

        /// </summary>

        public (long UpBytes, long DownBytes) GetEstimatedSmbBytes(double seconds)
        {
            var rate = GetSmbTrafficRate();






            const double OverheadFactor = 1.2;

            long up = (long)(rate.UpRate * seconds * OverheadFactor);
            long down = (long)(rate.DownRate * seconds * OverheadFactor);

            return (up, down);
        }

        /// <summary>


        /// </summary>
        private (float UpRate, float DownRate) GetSmbTrafficRate()
        {
            float up = 0;
            float down = 0;

            // 1. Client (Redirector)
            // Upload = Transmitted
            if (_smbClientWriteCounter != null) up += (SafeRead(_smbClientWriteCounter) ?? 0);
            // Download = Received
            if (_smbClientReadCounter != null) down += (SafeRead(_smbClientReadCounter) ?? 0);

            // 2. Server

            if (_smbServerWriteCounter != null) up += (SafeRead(_smbServerWriteCounter) ?? 0);

            if (_smbServerReadCounter != null) down += (SafeRead(_smbServerReadCounter) ?? 0);

            return (up, down);
        }

        /// <summary>

        /// </summary>
        private float? SafeRead(PerformanceCounter? pc)
        {
            if (pc == null) return null;
            try
            {
                var val = pc.NextValue();
                return val;
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {

            _cpuLoadCounter?.Dispose();
            _cpuActualFreqCounter?.Dispose();
            _cpuProcessorFreqCounter?.Dispose();
            _cpuFreqCounter?.Dispose();
            _ramAvailableCounter?.Dispose();
            _diskReadCounter?.Dispose();
            _diskWriteCounter?.Dispose();
            _diskActiveCounter?.Dispose();
            _uptimeCounter?.Dispose();


            _smbClientReadCounter?.Dispose();
            _smbClientWriteCounter?.Dispose();
            _smbServerReadCounter?.Dispose();
            _smbServerWriteCounter?.Dispose();
        }


        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);
    }
}
