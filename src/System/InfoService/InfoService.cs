using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Runtime.InteropServices; // [Added] For P/Invoke
using System.Diagnostics; // [Added] For Process
using System.Net.NetworkInformation; // [Added] For NetworkChange
using PCMonitoring.src.SystemServices;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.SystemServices.InfoService
{
    /// <summary>



    /// </summary>
    public class InfoService
    {
        #region Singleton
        private static InfoService _instance = null!;
        public static InfoService Instance => _instance ??= new InfoService();
        private InfoService() { Initialize(); }
        #endregion

        // === Constants ===
        private const string KEY_HOST = "HOST";
        private const string KEY_IP   = "IP";
        private const string KEY_TIME = "Time";
        private const string KEY_UPTIME = "Uptime";

        // Default Values (User Friendly)
        private const string DEFAULT_IP   = "0.0.0.0";


        // Update Intervals (For IP/Host only, NOT for Uptime/Time)
        private const int INTERVAL_SLOW = 60000; // 1 min (Stable state: IP found)
        private const int INTERVAL_FAST = 2000;  // 2 sec (Retry state: IP missing)

        // === State ===
        private readonly Dictionary<string, string> _data = new();
        private readonly object _lock = new();

        private long _lastUpdateTick = 0;
        private int _currentInterval = INTERVAL_FAST;

        // [Optimization] Cache time strings to avoid allocs every tick
        private string _lastTimeStr = "";
        private int _lastSecond = -1;
        private string _lastUptimeStr = "";
        private int _lastUptimeMinute = -1;

        // [Fix] Offset for Fast Startup handling
        private long _uptimeOffsetTicks = 0;


        [DllImport("kernel32.dll")]
        private static extern bool QueryUnbiasedInterruptTime(out ulong UnbiasedTime);

        /// <summary>

        /// </summary>
        private void Initialize()
        {
            lock (_lock)
            {
                _data[KEY_HOST] = Environment.MachineName; // Hostname always available
                _data[KEY_IP]   = DEFAULT_IP;
                _data[KEY_TIME] = DateTime.Now.ToString("ddd HH:mm:ss");
            }


            NetworkChange.NetworkAddressChanged += (s, e) => {
                _currentInterval = INTERVAL_FAST;
                _lastUpdateTick = 0;
            };


            Task.Run(() =>
            {
                CalculateUptimeOffset();

                _lastUptimeMinute = -1;

                UpdateTimeInfo();
            });

            // [Fix] Calculate Uptime immediately so it's ready for first render
            // (Initial value might be uncorrected for a few ms, which is acceptable)
            UpdateTimeInfo();

            // Trigger first async update
            UpdateData();
        }

        /// <summary>

        /// </summary>
        private void CalculateUptimeOffset()
        {
            try
            {


                long minStart = long.MaxValue;
                foreach (var name in new[] { "explorer", "sihost", "taskhostw" })
                {
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        try { if (p.StartTime.Ticks < minStart) minStart = p.StartTime.Ticks; }
                        catch { }
                        p.Dispose();
                    }
                }

                if (minStart == long.MaxValue) return;

                long sessionTicks = DateTime.Now.Ticks - minStart;



                if (sessionTicks > 600L * 1000 * 10000) return;


                if (!QueryUnbiasedInterruptTime(out ulong unbiasedVal))
                    unbiasedVal = (ulong)Environment.TickCount64 * 10000;
                long unbiasedTicks = (long)unbiasedVal;




                long wallClockTicks = Environment.TickCount64 * 10000;








                if (wallClockTicks > unbiasedTicks + 1800L * 1000 * 10000)
                {

                    _uptimeOffsetTicks = unbiasedTicks - sessionTicks;
                }
            }
            catch { }
        }

        /// <summary>

        /// </summary>
        public string GetValue(string key)
        {
            lock (_lock)
            {
                return _data.TryGetValue(key, out var val) ? val : "";
            }
        }

        /// <summary>

        /// </summary>
        public void InjectValue(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            // [Optimization] Intern keys and values from external injections
            SetData(UIUtils.Intern(key), value);
        }

        /// <summary>

        /// </summary>
        public void InjectIP(string ip)
        {
            if (string.IsNullOrEmpty(ip) || ip == DEFAULT_IP) return;

            SetData(KEY_IP, ip);
            // If valid IP injected, switch to slow update immediately
            _currentInterval = INTERVAL_SLOW;
        }

        public void RemoveDataByPrefix(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return;
            lock (_lock)
            {
                var keysToRemove = _data.Keys.Where(k => k.StartsWith(prefix)).ToList();
                foreach (var k in keysToRemove)
                {
                    _data.Remove(k);
                }
            }
        }

        /// <summary>

        /// </summary>
        public void Update()
        {
            // 1. High Frequency: Time (Every tick)
            UpdateTimeInfo();

            // 2. Low Frequency: Network/Host (Based on interval)
            long now = Environment.TickCount64;
            if (now - _lastUpdateTick > _currentInterval)
            {
                _lastUpdateTick = now;
                UpdateData();
            }
        }

        private void UpdateTimeInfo()
        {
            var now = DateTime.Now;

            bool isNewSecond = now.Second != _lastSecond;

            // [Optimization] Only format time if second changed
            if (isNewSecond)
            {
                _lastSecond = now.Second;
                _lastTimeStr = now.ToString("ddd HH:mm:ss");
                SetData(KEY_TIME, _lastTimeStr);
            }

            // Uptime
            // [Optimization] Update every minute, hide seconds

            TimeSpan ts;
            try
            {
                if (QueryUnbiasedInterruptTime(out ulong ticks))
                {

                    long realTicks = (long)ticks - _uptimeOffsetTicks;
                    if (realTicks < 0) realTicks = 0;
                    ts = TimeSpan.FromTicks(realTicks);
                }
                else
                {


                    ts = TimeSpan.FromMilliseconds(Environment.TickCount64);
                }
            }
            catch
            {
                 ts = TimeSpan.FromMilliseconds(Environment.TickCount64);
            }

            if (now.Minute != _lastUptimeMinute || string.IsNullOrEmpty(_lastUptimeStr))
            {
                _lastUptimeMinute = now.Minute;

                if (ts.TotalDays < 1)
                {
                    _lastUptimeStr = $"{ts.Hours} ч {ts.Minutes} мин";
                }
                else
                {
                    _lastUptimeStr = $"{(int)ts.TotalDays} д {ts.Hours} ч {ts.Minutes} мин";
                }

                SetData(KEY_UPTIME, _lastUptimeStr);
            }
        }

        private void UpdateData()
        {
            // [Optimization] Host info is static, only set once or if changed
            string currentHost = Environment.MachineName;
            if (GetValue(KEY_HOST) != currentHost)
            {
                SetData(KEY_HOST, currentHost);
            }

            // IP info is potentially slow, run async
            Task.Run(UpdateIPInfo);
        }

        private void UpdateIPInfo()
        {
            try
            {
                // Delegate to HardwareMonitor's NetworkManager (handles caching & multi-interface logic)
                string? ip = HardwareMonitor.Instance?.GetNetworkIP();

                // Validate IP
                if (!string.IsNullOrEmpty(ip) && ip != DEFAULT_IP)
                {
                    // [Optimization] Only update if changed
                    if (GetValue(KEY_IP) != ip)
                    {
                        SetData(KEY_IP, ip);
                    }
                    _currentInterval = INTERVAL_SLOW; // Success -> Relax
                }
                else
                {
                    // Failed -> Retry fast
                    _currentInterval = INTERVAL_FAST;
                }
            }
            catch
            {
                _currentInterval = INTERVAL_FAST;
            }
        }

        private void SetData(string key, string value)
        {
            lock (_lock)
            {
                // [Optimization] Intern values to reduce duplicates (e.g. "KB/s", "luffy-pc")
                // [Fix] Do NOT intern dynamic time strings (Time, Uptime) as they change constantly and pollute the pool
                if (key == KEY_TIME || key == KEY_UPTIME)
                {
                    _data[key] = value;
                }
                else
                {
                    _data[key] = UIUtils.Intern(value);
                }
            }
        }
    }
}
