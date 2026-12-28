using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Threading;
using PCMonitoring.src.Core;
using PCMonitoring.src.SystemServices;

namespace PCMonitoring.src.UI.Wpf.ViewModels
{
    public sealed class SpeedTestViewModel : ObservableObject, IDisposable
    {
        private enum SpeedTestPhase { Idle, Download, Upload, Complete }

        private readonly Settings _cfg;
        private readonly DispatcherTimer _localDataTimer;
        private readonly int _downloadSeconds = 15;
        private readonly int _uploadSeconds = 7;

        private SpeedTestPhase _currentPhase = SpeedTestPhase.Idle;
        private double _lastDownload;
        private double _lastUpload;
        private double _maxLocalDownload;
        private double _maxLocalUpload;
        private bool _disposed;
        private int _runId;

        private string _status = "";
        private string _localSpeed = "";
        private string _speedLine = "";
        private double _progress;
        private bool _canRetry;

        public string Status { get => _status; private set => SetProperty(ref _status, value); }
        public string LocalSpeed { get => _localSpeed; private set => SetProperty(ref _localSpeed, value); }
        public string SpeedLine { get => _speedLine; private set => SetProperty(ref _speedLine, value); }
        public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }
        public bool CanRetry { get => _canRetry; private set => SetProperty(ref _canRetry, value); }

        public SpeedTestViewModel(Settings cfg)
        {
            _cfg = cfg;
            ResetLabels();
            _localDataTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _localDataTimer.Tick += (_, __) => UpdateLocalNetworkData();
        }

        public void Start()
        {
            _runId++;
            _maxLocalDownload = 0;
            _maxLocalUpload = 0;
            _currentPhase = SpeedTestPhase.Idle;
            CanRetry = false;
            Progress = 0;
            Status = LanguageManager.T("SpeedTest.Started");
            LocalSpeed = LanguageManager.T("SpeedTest.Connecting");
            SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), 0.0, 0.0);
            _localDataTimer.Start();
            _ = RunTestAsync(_runId);
        }

        private void ResetLabels()
        {
            Status = LanguageManager.T("SpeedTest.Title");
            LocalSpeed = LanguageManager.T("SpeedTest.Waiting");
            SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), 0.0, 0.0);
            Progress = 0;
            CanRetry = false;
        }

        private void UpdateLocalNetworkData()
        {
            if (_disposed) return;
            try
            {
                var monitor = HardwareMonitor.Instance;
                if (monitor == null) return;
                float? up = monitor.Get("NET.Up");
                float? down = monitor.Get("NET.Down");
                double currentDown = down.HasValue ? down.Value / 1024f / 1024f : 0;
                double currentUp = up.HasValue ? up.Value / 1024f / 1024f : 0;

                if (_currentPhase == SpeedTestPhase.Download && currentDown > _maxLocalDownload)
                    _maxLocalDownload = currentDown;
                if (_currentPhase == SpeedTestPhase.Upload && currentUp > _maxLocalUpload)
                    _maxLocalUpload = currentUp;

                if (_currentPhase == SpeedTestPhase.Download)
                    LocalSpeed = string.Format(CultureInfo.CurrentCulture, " ↓ {0:F1}MB/s   ↑ 0.0MB/s", currentDown);
                else if (_currentPhase == SpeedTestPhase.Upload)
                    LocalSpeed = string.Format(CultureInfo.CurrentCulture, " ↓ {0:F1}MB/s   ↑ {1:F1}MB/s", _maxLocalDownload, currentUp);
            }
            catch { }
        }

        private async Task RunTestAsync(int runId)
        {
            Status = LanguageManager.T("SpeedTest.StartingDownload");
            SpeedLine = LanguageManager.T("SpeedTest.Connecting");
            LocalSpeed = LanguageManager.T("SpeedTest.Connecting");
            _currentPhase = SpeedTestPhase.Download;
            _lastDownload = await RunDownloadPhase(runId);

            if (_runId != runId || _disposed) return;
            Status = LanguageManager.T("SpeedTest.DownloadDone");
            SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), _lastDownload, 0.0);
            LocalSpeed = string.Format(CultureInfo.CurrentCulture, " ↓ {0:F1}MB/s   ↑ 0.0MB/s", _maxLocalDownload);

            _currentPhase = SpeedTestPhase.Upload;
            Status = LanguageManager.T("SpeedTest.StartingUpload");
            SpeedLine = string.Format(CultureInfo.CurrentCulture, "Internet: ↓ {0:F1} Mbps   ↑ ...", _lastDownload);
            _lastUpload = await RunUploadPhase(runId);

            if (_runId != runId || _disposed) return;
            Status = LanguageManager.T("SpeedTest.UploadDone");
            SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), _lastDownload, _lastUpload);

            _currentPhase = SpeedTestPhase.Complete;
            Status = LanguageManager.T("SpeedTest.Complete");
            LocalSpeed = string.Format(CultureInfo.CurrentCulture, " ↓ {0:F1}MB/s   ↑ {1:F1}MB/s", _maxLocalDownload, _maxLocalUpload);
            SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), _lastDownload, _lastUpload);
            Progress = 100;
            CanRetry = true;
        }

        private async Task<double> RunDownloadPhase(int runId)
        {
            var sw = Stopwatch.StartNew();
            int totalMs = _downloadSeconds * 1000;
            long lastUiTick = 0;
            int lastSeconds = -1;

            double result = await NetworkSpeedTester.TestDownloadAsync(
                durationSec: _downloadSeconds,
                threads: 8,
                progress: speed =>
                {
                    long now = sw.ElapsedMilliseconds;
                    if (_disposed || _runId != runId) return;
                    if (now - lastUiTick < 100 && now < totalMs) return;
                    lastUiTick = now;
                    Dispatch(() =>
                    {
                        if (_disposed || _runId != runId) return;
                        SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), speed, 0.0);
                        double timeRatio = (double)now / totalMs;
                        Progress = Math.Min(70, (int)(timeRatio * 70));
                        int remaining = (int)Math.Ceiling((totalMs - now) / 1000.0);
                        if (remaining != lastSeconds)
                        {
                            lastSeconds = remaining;
                            Status = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.Downloading"), remaining);
                        }
                    });
                });
            Progress = 70;
            return result;
        }

        private async Task<double> RunUploadPhase(int runId)
        {
            var sw = Stopwatch.StartNew();
            int totalMs = _uploadSeconds * 1000;
            long lastUiTick = 0;
            int lastSeconds = -1;

            double result = await NetworkSpeedTester.TestUploadAsync(
                durationSec: _uploadSeconds,
                threads: 8,
                progress: speed =>
                {
                    long now = sw.ElapsedMilliseconds;
                    if (_disposed || _runId != runId) return;
                    if (now - lastUiTick < 100 && now < totalMs) return;
                    lastUiTick = now;
                    Dispatch(() =>
                    {
                        if (_disposed || _runId != runId) return;
                        SpeedLine = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.InternetLine"), _lastDownload, speed);
                        double timeRatio = (double)now / totalMs;
                        Progress = Math.Min(95, 70 + (int)(timeRatio * 25));
                        int remaining = (int)Math.Ceiling((totalMs - now) / 1000.0);
                        if (remaining != lastSeconds)
                        {
                            lastSeconds = remaining;
                            Status = string.Format(CultureInfo.CurrentCulture, LanguageManager.T("SpeedTest.Uploading"), remaining);
                        }
                    });
                });
            Progress = 95;
            return result;
        }

        private static void Dispatch(Action action)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return;
            if (app.Dispatcher.CheckAccess()) action();
            else app.Dispatcher.BeginInvoke(action);
        }

        public void Dispose()
        {
            _disposed = true;
            _localDataTimer.Stop();
        }
    }
}
