using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Principal;
using System.Threading.Tasks;
using Microsoft.Win32;


namespace PCMonitoring.src.SystemServices
{
    /// <summary>



    /// </summary>
    public class FpsCounter : IDisposable
    {

        private bool _isRunning = false;
        private bool _isRestarting = false;


        private static bool _isSystemShuttingDown = false;

        static FpsCounter()
        {

            try { SystemEvents.SessionEnding += (s, e) => _isSystemShuttingDown = true; } catch { }
        }


        private bool _isStarting = false;
        private DateTime _lastAccessTime = DateTime.MinValue;

        private Process? _presentMonProc;
        private DateTime _lastDataTime = DateTime.MinValue;


        private readonly DriverInstaller _driverInstaller;


        private Stopwatch _cycleTimer = new Stopwatch();


        private readonly ConcurrentDictionary<int, int> _processFrameCounts = new();



        private readonly ConcurrentDictionary<int, Queue<FrameSample>> _accumulatorHistory = new();


        private readonly ConcurrentDictionary<int, Queue<float>> _olympicHistory = new();


        private readonly ConcurrentDictionary<int, float> _calculatedProcessFps = new();


        private readonly ConcurrentDictionary<int, string> _processNameCache = new();


        private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "PC-Monitoring", "PC-MonitoringFPS", "PresentMon", "Unknown"
        };


        private int _currentFocusPid = 0;
        private int _pendingPid = 0;
        private int _pendingCount = 0;


        private const string SESSION_NAME = "PC-Monitoring_Golden_Session";


        private const int ACCUMULATOR_SIZE = 4;


        private const int OLYMPIC_SIZE = 6;


        private static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;

        private static readonly string AssetDir = Path.Combine(BaseDir, "resources");
        private static readonly string ExePath = Path.Combine(AssetDir, "PC-MonitoringFPS.exe");
        private static readonly string LogPath = Path.Combine(BaseDir, "fps_debug.log");

        /// <summary>


        /// </summary>
        private struct FrameSample
        {
            public int Count;
            public double Duration;
        }

        /// <summary>


        /// </summary>

        public FpsCounter(DriverInstaller installer)
        {
            _driverInstaller = installer;


            try { if (!Directory.Exists(AssetDir)) Directory.CreateDirectory(AssetDir); } catch { }


            try { File.Delete(LogPath); } catch { }


            Task.Run(async () =>
            {
                _cycleTimer.Start();
                while (true)
                {
                    await Task.Delay(500);
                    CalculateFps();
                }
            });


            Task.Run(async () =>
            {
                while (true)
                {
                    await Task.Delay(3000);
                    CheckHealth();
                }
            });


        }

        private void Log(string msg)
        {
            try { File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {msg}\n"); } catch { }
        }

        /// <summary>


        /// </summary>

        public float? GetFps()
        {

            _lastAccessTime = DateTime.Now;


            if (!_isRunning && !_isStarting && !_isRestarting)
            {
                _isStarting = true;
                Task.Run(() => StartService());
            }

            if (!_isRunning) return 0f;
            if (_calculatedProcessFps.IsEmpty)
            {
                _currentFocusPid = 0;
                return 0f;
            }


            int challengerPid = 0;
            float challengerFps = -1f;
            foreach (var pair in _calculatedProcessFps)
            {
                if (pair.Value > challengerFps)
                {
                    challengerFps = pair.Value;
                    challengerPid = pair.Key;
                }
            }

            if (challengerPid == 0) return 0f;


            if (_currentFocusPid == 0 || !_calculatedProcessFps.ContainsKey(_currentFocusPid))
            {

                _currentFocusPid = challengerPid;
                _pendingCount = 0;
            }
            else if (challengerPid != _currentFocusPid)
            {

                float currentFps = _calculatedProcessFps[_currentFocusPid];


                bool isChallengerDwm = IsDwm(challengerPid);


                float thresholdRatio = isChallengerDwm ? 1.2f : 1.1f;

                if (challengerFps > currentFps * thresholdRatio)
                {
                    if (_pendingPid == challengerPid)
                    {

                        _pendingCount++;

                        if (challengerFps > currentFps * 2.0f) _pendingCount += 10;


                        if (_pendingCount >= 2)
                        {
                            _currentFocusPid = challengerPid;
                            _pendingCount = 0;
                        }
                    }
                    else
                    {

                        _pendingPid = challengerPid;
                        _pendingCount = 1;
                    }
                }
                else
                {

                    _pendingCount = 0;
                }
            }
            else
            {

                _pendingCount = 0;
            }


            if (_calculatedProcessFps.TryGetValue(_currentFocusPid, out float val))
            {
                // Keep fractional FPS in history so the frame-time graph (1000 / FPS)
                // is accurate; UI formatting still rounds FPS to whole numbers.
                return val;
            }

            return 0f;
        }

        /// <summary>

        /// </summary>


        private bool IsDwm(int pid)
        {
            return GetProcessName(pid).Equals("dwm", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>

        /// </summary>
        private void CheckHealth()
        {
            if (_isRestarting || _isStarting) return;


            if (_isRunning && (DateTime.Now - _lastAccessTime).TotalSeconds > 5)
            {
                Dispose();
                return;
            }


            if (_isRunning && (DateTime.Now - _lastAccessTime).TotalSeconds <= 5)
            {

                bool isDead = (DateTime.Now - _lastDataTime).TotalSeconds > 3;
                if (_presentMonProc == null || _presentMonProc.HasExited) isDead = true;


                if (isDead) Task.Run(() => RestartService());
            }
        }

        /// <summary>

        /// </summary>
        private async Task RestartService()
        {
            _isRestarting = true;
            try
            {

                Dispose();

                await Task.Delay(1000);

                StartService();
            }
            finally { _isRestarting = false; }
        }

        /// <summary>


        /// </summary>
        private void StartService()
        {
            try
            {
                _isStarting = true;


                if (!IsAdministrator()) return;


                if (!File.Exists(ExePath))
                {
                    var downloadTask = _driverInstaller.CheckAndDownloadPresentMon(silent: true);
                    downloadTask.Wait();
                }

                if (!File.Exists(ExePath)) return;


                ForceKillZombies();


                var psi = new ProcessStartInfo
                {
                    FileName = ExePath,
                    Arguments = $"-session_name {SESSION_NAME} -stop_existing_session -output_stdout",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };


                _presentMonProc = Process.Start(psi);
                if (_presentMonProc == null) return;


                _isRunning = true;
                _lastDataTime = DateTime.Now;

                _presentMonProc.ErrorDataReceived += (s, e) => { };
                _presentMonProc.BeginErrorReadLine();


                Task.Run(async () => { await _presentMonProc.WaitForExitAsync(); _isRunning = false; });


                Task.Run(async () =>
                {
                    try
                    {
                        while (!_presentMonProc.StandardOutput.EndOfStream)
                        {
                            string? line = await _presentMonProc.StandardOutput.ReadLineAsync();
                            if (!string.IsNullOrWhiteSpace(line))
                            {

                                ParseLine(line);

                                _lastDataTime = DateTime.Now;
                            }
                        }
                    }
                    catch { }
                });
            }
            catch { }
            finally
            {
                _isStarting = false;
            }
        }

        /// <summary>


        /// </summary>

        private void ParseLine(string line)
        {
            try
            {

                if (line.Length == 0 || line[0] == 'A') return;


                int firstComma = line.IndexOf(',');
                if (firstComma == -1) return;

                int secondComma = line.IndexOf(',', firstComma + 1);
                int length = (secondComma == -1) ? line.Length - firstComma - 1 : secondComma - firstComma - 1;

                if (length > 0)
                {

                    ReadOnlySpan<char> pidSpan = line.AsMemory(firstComma + 1, length).Span;
                    if (int.TryParse(pidSpan, out int pid))
                    {
                        _processFrameCounts.AddOrUpdate(pid, 1, (k, v) => v + 1);
                    }
                }
            }
            catch { }
        }

        /// <summary>


        /// </summary>
        private void CalculateFps()
        {
            if (!_isRunning) return;


            double elapsedSeconds = _cycleTimer.Elapsed.TotalSeconds;
            _cycleTimer.Restart();

            if (elapsedSeconds <= 0) return;


            if (_processFrameCounts.IsEmpty)
            {
                 if (!_calculatedProcessFps.IsEmpty) _calculatedProcessFps.Clear();
                 return;
            }


            foreach (var kv in _processFrameCounts)
            {
                int pid = kv.Key;
                int currentCount = kv.Value;
                _processFrameCounts[pid] = 0;


                string pName = GetProcessName(pid);
                if (ExcludedProcesses.Contains(pName))
                {
                    _calculatedProcessFps.TryRemove(pid, out _);
                    continue;
                }


                var accHistory = _accumulatorHistory.GetOrAdd(pid, new Queue<FrameSample>());


                accHistory.Enqueue(new FrameSample { Count = currentCount, Duration = elapsedSeconds });
                while (accHistory.Count > ACCUMULATOR_SIZE) accHistory.Dequeue();


                long totalCount = 0;
                double totalTime = 0;
                foreach (var sample in accHistory)
                {
                    totalCount += sample.Count;
                    totalTime += sample.Duration;
                }


                float rawStableFps = 0;
                if (totalTime > 0) rawStableFps = (float)(totalCount / totalTime);


                if (accHistory.Count < 2 && (currentCount / elapsedSeconds) > 100)
                {
                    rawStableFps = (float)(currentCount / elapsedSeconds);
                }


                var olyHistory = _olympicHistory.GetOrAdd(pid, new Queue<float>());
                olyHistory.Enqueue(rawStableFps);
                while (olyHistory.Count > OLYMPIC_SIZE) olyHistory.Dequeue();


                float finalFps = 0;
                int count = olyHistory.Count;
                if (count >= 4)
                {
                    float min = float.MaxValue;
                    float max = float.MinValue;
                    float sum = 0;
                    foreach (var f in olyHistory)
                    {
                        if (f < min) min = f;
                        if (f > max) max = f;
                        sum += f;
                    }

                    finalFps = (sum - min - max) / (count - 2);
                }
                else
                {

                    float sum = 0;
                    foreach (var f in olyHistory) sum += f;
                    finalFps = sum / count;
                }


                if (finalFps < 1.0f)
                {

                    _calculatedProcessFps.TryRemove(pid, out _);
                    _processNameCache.TryRemove(pid, out _);
                    if (currentCount == 0 && totalCount == 0)
                    {

                        _accumulatorHistory.TryRemove(pid, out _);
                        _olympicHistory.TryRemove(pid, out _);
                    }
                }
                else
                {

                    _calculatedProcessFps[pid] = finalFps;
                }
            }
        }

        /// <summary>

        /// </summary>


        private string GetProcessName(int pid)
        {
            if (_processNameCache.TryGetValue(pid, out string? cachedName)) return cachedName;

            try
            {
                string name = Process.GetProcessById(pid).ProcessName;
                _processNameCache.TryAdd(pid, name);
                return name;
            }
            catch { return "Unknown"; }
        }

        /// <summary>

        /// </summary>
        public static void ForceKillZombies()
        {

            if (_isSystemShuttingDown) return;

            try
            {

                foreach (var p in Process.GetProcessesByName("PC-MonitoringFPS")) { try { p.Kill(); } catch { } }



                if (!Environment.HasShutdownStarted)
                {
                    Process.Start(new ProcessStartInfo { FileName = "logman", Arguments = $"stop {SESSION_NAME} -ets", UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(100);
                }
            }
            catch { }
        }

        /// <summary>

        /// </summary>

        public static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent()) {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        /// <summary>

        /// </summary>
        public void Dispose()
        {
            try {

                _presentMonProc?.Kill();
                ForceKillZombies();
                _isRunning = false;
            } catch { }
        }
    }
}