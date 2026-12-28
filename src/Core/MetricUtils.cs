using System;
using System.Linq;
using System.Runtime.InteropServices;
using LiteMonitor.src.SystemServices.InfoService;

namespace LiteMonitor.src.Core
{
    public enum MetricType
    {
        Percent,    // Load, BatPercent
        Temperature,// Temp
        Memory,     // Mem, Vram
        DataSize,   // Data Total
        DataSpeed,  // Net, Disk
        Frequency,  // Clock
        Power,      // Power
        Voltage,    // Voltage
        Current,    // Current
        RPM,        // Fan, Pump
        FPS,        // FPS
        Unknown
    }

    /// <summary>


    /// </summary>
    public static class MetricUtils
    {
        // =========================================================

        // =========================================================
        private static long _lastPowerCheck = 0;
        private static bool _lastAc = false;
        private static bool _lastCharging = false;

        /// <summary>



        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        public static (bool AcOnline, bool IsCharging) GetPowerStatus()
        {
            long now = Environment.TickCount64;
            if (now - _lastPowerCheck > 3000)
            {
                _lastPowerCheck = now;
                try
                {
                    if (GetSystemPowerStatus(out var s))
                    {
                        _lastAc = s.ACLineStatus == 1;
                        _lastCharging = (s.BatteryFlag & 8) == 8;
                    }
                }
                catch { }
            }
            return (_lastAc, _lastCharging);
        }

        // [Optimization] Cache data size units
        private static readonly string[] _dataSizes = { "KB", "MB", "GB", "TB", "PB" };

        public const int STATE_SAFE = 0;
        public const int STATE_WARN = 1;
        public const int STATE_CRIT = 2;

        // =========================================================

        // =========================================================
        public static MetricType GetType(string key)
        {
            if (string.IsNullOrEmpty(key)) return MetricType.Unknown;

            if (key.Equals("FPS", StringComparison.OrdinalIgnoreCase)) return MetricType.FPS;
            if (key.StartsWith("BAT", StringComparison.OrdinalIgnoreCase))
            {
                if (key.IndexOf("Percent", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Percent;
                if (key.IndexOf("Voltage", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Voltage;
                if (key.IndexOf("Current", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Current;
                if (key.IndexOf("Power", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Power;
                return MetricType.Percent;
            }
            if (key.IndexOf("MEM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf("VRAM", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Memory;

            if (key.IndexOf("LOAD", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Percent;
            if (key.IndexOf("TEMP", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Temperature;
            if (key.IndexOf("CLOCK", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Frequency;
            if (key.IndexOf("POWER", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Power;
            if (key.IndexOf("VOLTAGE", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.Voltage;
            if (key.IndexOf("FAN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf("PUMP", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.RPM;
            if (key.StartsWith("NET", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("DISK", StringComparison.OrdinalIgnoreCase)) return MetricType.DataSpeed;
            if (key.IndexOf("DATA", StringComparison.OrdinalIgnoreCase) >= 0) return MetricType.DataSize;

            return MetricType.Unknown;
        }

        // =========================================================

        // =========================================================

        private static double GetMemoryTotalGB(string key)
        {
            if (key.IndexOf("MEM", StringComparison.OrdinalIgnoreCase) >= 0)
                return Settings.DetectedRamTotalGB;
            if (Settings.DetectedGpuVramTotalsByKey.TryGetValue(key, out float keyTotal) && keyTotal > 0)
                return keyTotal;
            return Settings.DetectedGpuVramTotalGB;
        }

        private static (string val, string unit) FormatMemoryRatio(double usedBytes, double totalBytes)
        {
            var totalParts = FormatDataSizeParts(totalBytes, -1);
            int order = Array.IndexOf(_dataSizes, totalParts.unit);
            if (order < 0) order = 0;
            double divisor = Math.Pow(1024.0, order + 1);
            double usedInUnit = usedBytes / divisor;
            string usedStr = usedBytes <= 0 ? "0" : FormatValueAdaptive(usedInUnit, -1);
            return ($"{usedStr} / {totalParts.val}", totalParts.unit);
        }

        private static double GetMemoryTotalBytes(string key)
        {
            double totalGB = GetMemoryTotalGB(key);
            return totalGB > 0 ? totalGB * 1073741824.0 : 0;
        }

        /// <summary>

        /// </summary>
        public static string GetValueStr(string key, float? value, bool compact = false, string? userFormat = null)
        {
            float v = value ?? 0.0f;
            var type = GetType(key);


            if (type == MetricType.Memory)
            {
                 var cfg = Settings.Load();
                 int memMode = cfg.MemoryDisplayMode;
                 if (memMode != Settings.MemoryModePercent && !IsPercentUnitOverride(userFormat))
                 {
                     double totalBytes = GetMemoryTotalBytes(key);
                     if (totalBytes > 0)
                     {
                         double usedBytes = (v / 100.0) * totalBytes;
                         if (memMode == Settings.MemoryModeUsed)
                             return FormatDataSizeParts(usedBytes, -1).val;
                         if (memMode == Settings.MemoryModeUsedOfMax)
                             return FormatMemoryRatio(usedBytes, totalBytes).val;
                         if (memMode == Settings.MemoryModeMax)
                             return FormatDataSizeParts(totalBytes, -1).val;
                     }
                 }
            }


            if (type == MetricType.DataSpeed || type == MetricType.DataSize)
            {
                //return FormatDataSizeParts(v, compact ? -1 : 1).val;
                return FormatDataSizeParts(v,-1 ).val;
            }


            if (type == MetricType.FPS || type == MetricType.RPM) return $"{v:0}";
            if (type == MetricType.Frequency) return $"{v/1000f:F1}";



            return FormatValueAdaptive(v, -1);
        }

        private static bool IsPercentUnitOverride(string? userFormat)
        {
            if (string.IsNullOrWhiteSpace(userFormat)) return false;
            return !userFormat.Contains("{u}", StringComparison.OrdinalIgnoreCase) &&
                   userFormat.Contains("%", StringComparison.Ordinal);
        }

        /// <summary>

        /// </summary>
        private static string FormatValueAdaptive(double val, int decimals)
        {
            if (decimals >= 0)
            {

                string format = "0." + new string('0', decimals);
                if (decimals == 0) format = "0";



                if (val >= 99.95 && decimals <= 1) return val.ToString("0");

                return val.ToString(format);
            }


            if (val < 9.995) return val.ToString("0.00");   // 0.00 - 9.99
            if (val < 99.95) return val.ToString("0.0");   // 10.0 - 99.9
            return val.ToString("0");                      // 100+
        }

        public enum UnitContext
        {
            Panel,
            Taskbar,
            SettingsPanel,
            SettingsTaskbar
        }

        /// <summary>

        /// </summary>
        public static string GetUnitStr(string key, float? value, UnitContext context)
        {
            var type = GetType(key);


            if (type == MetricType.Memory)
            {
                var cfg = Settings.Load();
                int memMode = cfg.MemoryDisplayMode;
                if (memMode == Settings.MemoryModePercent) return "%";
                if (context == UnitContext.SettingsPanel || context == UnitContext.SettingsTaskbar) return "{u}";

                double totalGB = GetMemoryTotalGB(key);
                if (totalGB <= 0) return "GB";

                if (memMode == Settings.MemoryModeUsed)
                {
                    return value.HasValue
                        ? FormatDataSizeParts((value.Value / 100.0) * totalGB * 1073741824.0, -1).unit
                        : "GB";
                }

                double totalBytes = totalGB * 1073741824.0;
                return FormatDataSizeParts(totalBytes, -1).unit;
            }



            if (type == MetricType.DataSpeed || type == MetricType.DataSize)
            {


                if (context == UnitContext.SettingsPanel || context == UnitContext.SettingsTaskbar)
                {
                    if (type == MetricType.DataSpeed)
                        return context == UnitContext.SettingsTaskbar ? "{u}" : "{u}/s";
                    return "{u}";
                }




                int decimals = (context == UnitContext.Taskbar) ? 0 : -1;
                string u = FormatDataSizeParts(value ?? 0, decimals).unit;

                if (type == MetricType.DataSpeed)
                    return context == UnitContext.Taskbar ? u : u + "/s";

                return u;
            }

            if (key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
            {

                 string u = InfoService.Instance.GetValue(key + ".Unit");
                 if (!string.IsNullOrEmpty(u)) return u;
            }




            var pStatus = GetPowerStatus();
            string suffix = (
                key.StartsWith("BAT", StringComparison.OrdinalIgnoreCase)
                && pStatus.AcOnline
                && pStatus.IsCharging
                && context != UnitContext.SettingsPanel
                && context != UnitContext.SettingsTaskbar) ? "⚡" : "";


            return type switch
            {
                MetricType.Percent     => "%" + suffix,
                MetricType.Temperature => "°C",
                MetricType.Frequency   => "GHz",
                MetricType.Power       => "W" + suffix,
                MetricType.Voltage     => "V" + suffix,
                MetricType.Current     => "A" + suffix,

                MetricType.FPS         => (context == UnitContext.Taskbar || context == UnitContext.SettingsTaskbar) ? "F" : " FPS",
                MetricType.RPM         => (context == UnitContext.Taskbar || context == UnitContext.SettingsTaskbar) ? "R" : " RPM",
                _ => ""
            };
        }

        public static string GetSampleValueStr(string key)
        {
            var type = GetType(key);
            if (type == MetricType.Memory && Settings.Load().MemoryDisplayMode == Settings.MemoryModeUsedOfMax)
                return "99.9 / 99.9";

            return type switch
            {
                MetricType.Frequency => "9.9",// GHz
                // MetricType.Voltage => "1.25",// V
                MetricType.RPM => "9999", // RPM
                MetricType.DataSpeed => "9.9.",// MB
                MetricType.DataSize => "9.9.",// MB
                _ => "99.9"
            };
        }

        public static string GetDisplayUnit(string key, string calculatedUnit, string? userFormat)
        {
           if (string.IsNullOrEmpty(userFormat))
            {
                if (string.IsNullOrEmpty(userFormat) && userFormat != null) return ""; // Empty = Hide
                // [Optimization] GetUnitStr already returns the correct unit (e.g., "MB" or "MB/s") based on context.
                // We don't need to append "/s" here anymore.
                return calculatedUnit;
            }
            return userFormat.Contains("{u}") ? userFormat.Replace("{u}", calculatedUnit) : userFormat;
        }


        /// <summary>

        /// </summary>
        public static (string val, string unit) FormatDataSizeParts(double bytes, int decimals = -1)
        {
            // [Optimization] Use cached array
            // string[] sizes = { "KB", "MB", "GB", "TB", "PB" };


            double len = bytes / 1024.0;



            int order = 0;
            while (len >= 1000 && order < _dataSizes.Length - 1)
            {
                order++;
                len /= 1024.0;
            }


            return (FormatValueAdaptive(len, decimals), _dataSizes[order]);
        }

        public static string FormatDataSize(double bytes, string suffix = "", int decimals = -1)
        {
            var (val, unit) = FormatDataSizeParts(bytes, decimals);
            return $"{val}{unit}{suffix}";
        }



        // =========================================================

        // =========================================================
        public static int GetState(string key, double value)
        {
            if (double.IsNaN(value)) return STATE_SAFE;
            if (key.StartsWith("BAT", StringComparison.OrdinalIgnoreCase) && value < 0) return STATE_SAFE;

            var type = GetType(key);
            double checkValue = value;





            if (type is MetricType.Frequency or MetricType.Power or MetricType.RPM or MetricType.FPS or MetricType.Voltage or MetricType.Current)
            {
                 // [Refactor] Use GetAdaptivePercentage directly since we are already inside the adaptive type check block
                 checkValue = GetAdaptivePercentage(key, value) * 100.0;

                 if (checkValue >= 90) return STATE_CRIT;
                 if (checkValue >= 80) return STATE_WARN;
                 return STATE_SAFE;
            }
            else if (type is MetricType.DataSpeed or MetricType.DataSize)
            {
                checkValue = value / 1048576.0; // To MB
            }

            var (warn, crit) = GetThresholds(key);


            if (key.Equals("BAT.Percent", StringComparison.OrdinalIgnoreCase))
            {
                if (checkValue <= crit) return STATE_CRIT;
                if (checkValue <= warn) return STATE_WARN;
                return STATE_SAFE;
            }

            if (checkValue >= crit) return STATE_CRIT;
            if (checkValue >= warn) return STATE_WARN;

            return STATE_SAFE;
        }

        public static (double warn, double crit) GetThresholds(string key)
        {
            var cfg = Settings.Load();
            var th = cfg.Thresholds;
            var type = GetType(key);

            return type switch
            {
                MetricType.Temperature => (th.Temp.Warn, th.Temp.Crit),
                MetricType.DataSpeed => key.StartsWith("NET")
                    ? (key.IndexOf("UP", StringComparison.OrdinalIgnoreCase) >= 0 ? (th.NetUpMB.Warn, th.NetUpMB.Crit) : (th.NetDownMB.Warn, th.NetDownMB.Crit))
                    : (th.DiskIOMB.Warn, th.DiskIOMB.Crit),
                MetricType.DataSize => (key.IndexOf("UP", StringComparison.OrdinalIgnoreCase) >= 0 ? (th.DataUpMB.Warn, th.DataUpMB.Crit) : (th.DataDownMB.Warn, th.DataDownMB.Crit)),
                MetricType.Percent => key.Equals("BAT.Percent", StringComparison.OrdinalIgnoreCase) ? (60, 20) : (th.Load.Warn, th.Load.Crit),
                _ => (th.Load.Warn, th.Load.Crit)
            };
        }

        /// <summary>


        /// </summary>
        public static double GetProgressValue(string key, double value)
        {

            // [Refactor] Inlined GetUnifiedPercent logic
            var type = GetType(key);
            double rawPct;

            if (type is MetricType.Frequency or MetricType.Power or MetricType.RPM or MetricType.FPS or MetricType.Voltage or MetricType.Current)
                rawPct = GetAdaptivePercentage(key, value);
            else
                rawPct = value / 100.0;


            if (rawPct < 0) rawPct = Math.Abs(rawPct);



            return Math.Max(0.05, Math.Min(1.0, rawPct));
        }

        public static double GetAdaptivePercentage(string key, double val)
        {
            var cfg = Settings.Load();
            float max = 1.0f;
            bool isGpu = key.StartsWith("GPU", StringComparison.OrdinalIgnoreCase);
            bool isCpu = key.StartsWith("CPU", StringComparison.OrdinalIgnoreCase);

            if (key.Equals("CPU.Clock", StringComparison.OrdinalIgnoreCase) || (isCpu && key.EndsWith(".Clock", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxCpuClock;
            else if (key.Equals("CPU.Power", StringComparison.OrdinalIgnoreCase) || (isCpu && key.EndsWith(".Power", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxCpuPower;
            else if (key.Equals("GPU.Clock", StringComparison.OrdinalIgnoreCase) || (isGpu && key.EndsWith(".Clock", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxGpuClock;
            else if (key.Equals("GPU.Power", StringComparison.OrdinalIgnoreCase) || (isGpu && key.EndsWith(".Power", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxGpuPower;
            else if (key.Equals("CPU.Fan", StringComparison.OrdinalIgnoreCase) || (isCpu && key.EndsWith(".Fan", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxCpuFan;
            else if (key.Equals("CPU.Pump", StringComparison.OrdinalIgnoreCase) || (isCpu && key.EndsWith(".Pump", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxCpuPump;
            else if (key.Equals("CASE.Fan", StringComparison.OrdinalIgnoreCase)) max = cfg.RecordedMaxChassisFan;
            else if (key.Equals("GPU.Fan", StringComparison.OrdinalIgnoreCase) || (isGpu && key.EndsWith(".Fan", StringComparison.OrdinalIgnoreCase))) max = cfg.RecordedMaxGpuFan;
            else if (key.Equals("FPS", StringComparison.OrdinalIgnoreCase)) max = cfg.RecordedMaxFps;
            else if (key.Equals("CPU.Voltage", StringComparison.OrdinalIgnoreCase) || (isCpu && key.EndsWith(".Voltage", StringComparison.OrdinalIgnoreCase))) max = 1.6f;
            else if (key.Equals("BAT.Power", StringComparison.OrdinalIgnoreCase)) max = 100f;
            else if (key.Equals("BAT.Voltage", StringComparison.OrdinalIgnoreCase)) max = 20f;
            else if (key.Equals("BAT.Current", StringComparison.OrdinalIgnoreCase)) max = 5f;

            if (max < 1) max = 1;
            double pct = val / max;
            return pct > 1.0 ? 1.0 : pct;
        }

        // =========================================================

        // =========================================================
        public static int ParseInt(string s) => int.TryParse(new string(s?.Where(c => char.IsDigit(c) || c == '-').ToArray()), out int v) ? v : 0;
        public static double ParseDouble(string s) => double.TryParse(new string(s?.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray()), out double v) ? v : 0;
        public static string ToStr(double v, string format = "F1") => v.ToString(format);
    }
}
