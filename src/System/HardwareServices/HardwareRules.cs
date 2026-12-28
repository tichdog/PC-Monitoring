using System;
using LibreHardwareMonitor.Hardware;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>



    /// </summary>
    public static class HardwareRules
    {

        public static bool Has(string source, string sub)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(sub)) return false;
            return source.AsSpan().Contains(sub.AsSpan(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>


        /// </summary>
        public static int GetHwPriority(IHardware hw)
        {
            string name = hw.Name;


            if (name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase)) return 100;


            if (hw.HardwareType == HardwareType.GpuNvidia) return 0;


            if (hw.HardwareType == HardwareType.GpuAmd)
            {

                if (name.Equals("AMD Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase)) return 2;

                return 0;
            }


            if (hw.HardwareType == HardwareType.GpuIntel)
            {

                if (name.Contains("Arc", StringComparison.OrdinalIgnoreCase))
                {

                    if (IsDiscreteArc(name)) return 0;

                    return 1;
                }


                if (name.Contains("Iris", StringComparison.OrdinalIgnoreCase)) return 2;


                if (name.Contains("UHD", StringComparison.OrdinalIgnoreCase)) return 3;
            }


            return 4;
        }

        /// <summary>

        /// </summary>
        public static bool IsDiscreteArc(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!name.Contains("Arc", StringComparison.OrdinalIgnoreCase)) return false;




            return Has(name, " A") || Has(name, " B") || Has(name, " Pro");
        }

        /// <summary>

        /// </summary>
        public static bool ShouldUseSharedMemory(IHardware hw)
        {


            if (hw.HardwareType == HardwareType.GpuIntel)
            {

                if (IsDiscreteArc(hw.Name)) return false;


                return true;
            }

            return false;
        }
    }
}
