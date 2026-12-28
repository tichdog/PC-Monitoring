using System;
using LibreHardwareMonitor.Hardware;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>



    /// </summary>
    public static class SensorMatcher
    {

        private static bool Has(string source, string sub) => HardwareRules.Has(source, sub);

        /// <summary>

        /// </summary>
        public static string? Match(IHardware hw, ISensor s)
        {
            string name = s.Name;
            var type = hw.HardwareType;

            // --- CPU ---
            if (type == HardwareType.Cpu)
            {

                if (s.SensorType == SensorType.Load)
                {
                    if (Has(name, "total") || Has(name, "package"))
                        return "CPU.Load";
                }

                if (s.SensorType == SensorType.Temperature)
                {

                    if (Has(name, "package") ||
                        Has(name, "average") ||
                        Has(name, "tctl") ||
                        Has(name, "tdie") ||
                        Has(name, "ccd") ||
                        Has(name, "cores"))
                    {
                        return "CPU.Temp";
                    }



                    if ((Has(name, "cpu") || Has(name, "core")) &&
                        !Has(name, "soc") &&
                        !Has(name, "vrm") &&
                        !Has(name, "fan") &&
                        !Has(name, "pump") &&
                        !Has(name, "liquid") &&
                        !Has(name, "coolant") &&
                        !Has(name, "distance"))
                    {
                        return "CPU.Temp";
                    }
                }
                if (s.SensorType == SensorType.Power && (Has(name, "package") || Has(name, "cores"))) return "CPU.Power";
                // [New] CPU Voltage
                if (s.SensorType == SensorType.Voltage && (Has(name, "core") || Has(name, "cpu") || Has(name, "vcore") || Has(name, "vid")))
                {
                    // Exclude distractions
                    if (!Has(name, "soc") && !Has(name, "gt") && !Has(name, "sa") && !Has(name, "aux"))
                        return "CPU.Voltage";
                }
            }

            // --- GPU ---
            if (type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            {
                if (s.SensorType == SensorType.Load && (Has(name, "core") || Has(name, "d3d 3d"))) return "GPU.Load";
                if (s.SensorType == SensorType.Temperature && (Has(name, "core") || Has(name, "hot spot") || Has(name, "soc") || Has(name, "vr"))) return "GPU.Temp";



                bool preferShared = HardwareRules.ShouldUseSharedMemory(hw);

                if (s.SensorType == SensorType.SmallData && (Has(name, "memory") || Has(name, "dedicated") || Has(name, "shared")))
                {
                    bool isShared = Has(name, "shared");
                    bool isDedicated = Has(name, "dedicated");
                    // Generic "Memory Used" (Vendor sensors often just say "Memory Used")
                    bool isGenericMem = !isShared && !isDedicated && Has(name, "memory");

                    if (preferShared)
                    {
                        // Integrated: Only accept Shared Memory
                        if (isShared && Has(name, "used")) return "GPU.VRAM.Used";
                        if (isShared && Has(name, "total")) return "GPU.VRAM.Total";



                        if (isGenericMem && Has(name, "used")) return "GPU.VRAM.Used";
                    }
                    else
                    {
                        // Discrete: Accept Dedicated or Generic Memory (Block Shared)
                        if (!isShared)
                        {
                            if (Has(name, "used")) return "GPU.VRAM.Used";
                            if (Has(name, "total")) return "GPU.VRAM.Total";
                        }
                    }
                }

                if (s.SensorType == SensorType.Load && Has(name, "memory")) return "GPU.VRAM.Load";
            }

            // --- Memory ---
            if (type == HardwareType.Memory)
            {

                if (Has(hw.Name, "virtual")) return null;



                if (s.SensorType == SensorType.Load)
                {
                     if (Has(name, "memory")) return "MEM.Load";

                     if (name.Equals("Load", StringComparison.OrdinalIgnoreCase)) return "MEM.Load";
                }


                if (s.SensorType == SensorType.Data || s.SensorType == SensorType.SmallData)
                {
                    if (Has(name, "used")) return "MEM.Used";

                    if (Has(name, "available") || Has(name, "free")) return "MEM.Available";
                }
            }

            // --- Battery ---
            if (type == HardwareType.Battery)
            {
                if (s.SensorType == SensorType.Level)
                {

                    if (Has(name, "Degradation") || Has(name, "Wear")) return null;


                    if (Has(name, "Charge")) return "BAT.Percent";


                    return "BAT.Percent";
                }
                if (s.SensorType == SensorType.Power)
                {

                    return "BAT.Power";
                }
                if (s.SensorType == SensorType.Voltage) return "BAT.Voltage";
                if (s.SensorType == SensorType.Current) return "BAT.Current";
            }

            return null;
        }
    }
}
