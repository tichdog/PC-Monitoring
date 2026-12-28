using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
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


        private sealed class FpsHistory
        {
            public readonly object Sync = new();
            public readonly Queue<FrameTimingSample> Samples = new();
            public double LastTimeSeconds;
            public DateTime LastDataUtc = DateTime.MinValue;
        }

        private readonly ConcurrentDictionary<int, FpsHistory> _fpsHistories = new();
        private readonly ConcurrentDictionary<int, float> _calculatedProcessFps = new();
        private volatile PresentMonColumns? _csvColumns;

        private readonly ConcurrentDictionary<int, string> _processNameCache = new();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "PC-Monitoring", "PC-MonitoringFPS", "PresentMon", "Unknown"
        };


        private int _currentFocusPid = 0;
        private int _pendingPid = 0;
        private int _pendingCount = 0;


        private const string SESSION_NAME = "PC-Monitoring_Golden_Session";

        private static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;

        private static readonly string AssetDir = Path.Combine(BaseDir, "resources");
        private static readonly string ExePath = Path.Combine(AssetDir, "PC-MonitoringFPS.exe");
        private static readonly string LogPath = Path.Combine(BaseDir, "fps_debug.log");

        /// <summary>


        /// </summary>

        public FpsCounter(DriverInstaller installer)
        {
            _driverInstaller = installer;


            try { if (!Directory.Exists(AssetDir)) Directory.CreateDirectory(AssetDir); } catch { }


            try { File.Delete(LogPath); } catch { }


            Task.Run(async () =>
            {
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

            // Prefer the FPS of the actual foreground application/game (same source of truth as
            // Steam/in-game counters) instead of picking whichever process renders the most frames.
            int foregroundPid = GetForegroundProcessId();
            if (foregroundPid > 0 &&
                _calculatedProcessFps.TryGetValue(foregroundPid, out float foregroundFps) &&
                foregroundFps >= 1f &&
                !ExcludedProcesses.Contains(GetProcessName(foregroundPid)))
            {
                _currentFocusPid = foregroundPid;
                _pendingPid = 0;
                _pendingCount = 0;
                return foregroundFps;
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

        private static int GetForegroundProcessId()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return 0;
                GetWindowThreadProcessId(hwnd, out uint pid);
                return (int)pid;
            }
            catch { return 0; }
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

                _csvColumns = null;
                _fpsHistories.Clear();
                _calculatedProcessFps.Clear();
                _processNameCache.Clear();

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
                if (string.IsNullOrWhiteSpace(line)) return;

                var columns = _csvColumns;
                if (columns == null)
                {
                    if (PresentMonCsv.TryParseHeader(line, out var parsed) && parsed != null)
                        _csvColumns = parsed;
                    return;
                }

                if (!PresentMonCsv.TryParseFrame(line, columns, out PresentMonFrame frame))
                    return;
                // Dropped presents never reached the display; counting them inflated FPS above the real value.
                if (frame.Dropped) return;

                var history = _fpsHistories.GetOrAdd(frame.ProcessId, _ => new FpsHistory());
                double frameMs = frame.MsBetweenDisplayChange;
                if (!(frameMs > 0.05 && frameMs < 1000.0)) frameMs = 0;

                lock (history.Sync)
                {
                    if (frame.TimeSeconds + 0.5 < history.LastTimeSeconds)
                        history.Samples.Clear();
                    history.Samples.Enqueue(new FrameTimingSample
                    {
                        TimeSeconds = frame.TimeSeconds,
                        FrameMs = frameMs
                    });
                    while (history.Samples.Count > 0 && frame.TimeSeconds - history.Samples.Peek().TimeSeconds > 2.5)
                        history.Samples.Dequeue();
                    while (history.Samples.Count > 5000)
                        history.Samples.Dequeue();
                    history.LastTimeSeconds = Math.Max(history.LastTimeSeconds, frame.TimeSeconds);
                    history.LastDataUtc = DateTime.UtcNow;
                }
            }
            catch { }
        }

        private void CalculateFps()
        {
            if (!_isRunning) return;

            DateTime nowUtc = DateTime.UtcNow;
            foreach (var kv in _fpsHistories)
            {
                int pid = kv.Key;
                var history = kv.Value;
                bool stale;
                double fps = 0;
                lock (history.Sync)
                {
                    stale = (nowUtc - history.LastDataUtc).TotalSeconds > 2.5 || history.Samples.Count == 0;
                    if (!stale)
                    {
                        fps = PresentMonCsv.ComputeRollingFps(history.Samples, history.LastTimeSeconds, 1.25);
                    }
                }

                if (stale)
                {
                    _fpsHistories.TryRemove(pid, out _);
                    _calculatedProcessFps.TryRemove(pid, out _);
                    _processNameCache.TryRemove(pid, out _);
                    continue;
                }

                string pName = GetProcessName(pid);
                if (ExcludedProcesses.Contains(pName))
                {
                    _calculatedProcessFps.TryRemove(pid, out _);
                    continue;
                }

                if (fps >= 1.0)
                    _calculatedProcessFps[pid] = (float)fps;
                else
                    _calculatedProcessFps.TryRemove(pid, out _);
            }

            foreach (var pid in _calculatedProcessFps.Keys)
            {
                if (!_fpsHistories.ContainsKey(pid))
                    _calculatedProcessFps.TryRemove(pid, out _);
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