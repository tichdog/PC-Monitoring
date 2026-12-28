using System;
using System.Collections.Generic;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.SystemServices
{
    /// <summary>

    /// </summary>
    public static class BatteryService
    {
        /// <summary>

        /// </summary>
        public static float? GetBatteryValue(string key, Dictionary<string, ISensor> sensorCache)
        {

            bool simulateBattery = false;
            if (simulateBattery)
            {
                return GetSimulatedValue(key);
            }


            if (sensorCache.TryGetValue(key, out var sensor) && sensor.Value.HasValue)
            {
                float val = sensor.Value.Value;


                if (key == "BAT.Power" || key == "BAT.Current")
                {
                    var powerStatus = MetricUtils.GetPowerStatus();





                    if (powerStatus.AcOnline)
                    {

                        val = Math.Abs(val);
                    }
                    else
                    {


                        val = -Math.Abs(val);


                    }
                }
                return val;
            }

            return null;
        }

        private static float? GetSimulatedValue(string key)
        {
            var now = DateTime.Now;
            int sec = now.Second;


            bool isCharging = sec >= 30;

            float voltage = isCharging
                ? 15.5f + ((sec - 30) * 0.05f)
                : 16.8f - (sec * 0.06f);

            float power = isCharging ? -65.0f - (sec % 5) * 4.0f : 25.0f + (sec % 3) * 5.0f;
            float current = power / voltage;
            float percent = isCharging ? (sec - 30) * (100.0f / 30.0f) : 100.0f - (sec * (100.0f / 30.0f));

            return key switch
            {
                "BAT.Percent" => Math.Clamp(percent, 0f, 100f),
                "BAT.Power" => power,
                "BAT.Voltage" => voltage,
                "BAT.Current" => current,
                _ => null
            };
        }
    }
}
