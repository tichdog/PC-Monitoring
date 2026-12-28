using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace PCMonitoring
{
    public static class NetworkSpeedTester
    {

        private static readonly HttpClient http = new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
            MaxConnectionsPerServer = 32
        })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };

        private static readonly Random _rng = new Random();
        private static string Rand() { lock (_rng) return _rng.NextDouble().ToString("0.0000000000"); }

        // Глобальные источники загрузки (без китайских зеркал и China-optimized маршрутов)
        private static readonly string[] DownloadSources =
        {
            "https://speed.cloudflare.com/__down?during=download&bytes=50000000&r=",
            "https://hnd-jp-ping.vultr.com/vultr.com.100MB.bin?r=",
            "https://sgp-ping.vultr.com/vultr.com.100MB.bin?r=",
            "https://tyo.speedtest.clouvider.net/backend/garbage.php?cors=true&size=25000000&r=",
            "https://la.speedtest.clouvider.net/backend/garbage.php?cors=true&size=25000000&r=",
            "https://ams.speedtest.clouvider.net/backend/garbage.php?cors=true&size=25000000&r=",
            "https://atl.speedtest.clouvider.net/backend/garbage.php?cors=true&size=25000000&r=",
        };

        // Глобальные источники отдачи
        private static readonly string[] UploadSources =
        {
            "https://speed.cloudflare.com/__up?measId=",
            "https://tyo.speedtest.clouvider.net/backend/empty.php?cors=true&r=",
            "https://la.speedtest.clouvider.net/backend/empty.php?cors=true&r=",
            "https://los-angeles-ca-speedtest.reliablesite.net/empty.php?r=",
            "https://ams.speedtest.clouvider.net/backend/empty.php?cors=true&r=",
            "https://atl.speedtest.clouvider.net/backend/empty.php?cors=true&r=",
        };


        private static string currentBestDownloadUrl = DownloadSources[0];
        private static string currentBestUploadUrl = UploadSources[0];


        private static void Log(string message)
        {
            Debug.WriteLine($"[NetworkSpeedTester] {DateTime.Now:HH:mm:ss.fff} - {message}");
        }

        // ======================================================

        // ======================================================
        private static async Task<string> PickFastestAsync(string[] urls, int raceTimeMs, bool isDownload = true)
        {
            var tasks = new List<Task<(string url, long bytes, bool success)>>();

            foreach (var url in urls)
            {

                if (Array.IndexOf(urls, url) > 6 && Array.IndexOf(urls, url) % 2 == 0) continue;

                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        byte[] buf = new byte[256 * 1024];
                        long bytes = 0;
                        int attempts = 0;
                        const int maxAttempts = 2;

                        while (attempts < maxAttempts)
                        {
                            try
                            {

                                using var cts = new CancellationTokenSource(raceTimeMs + 2000);
                                using var req = new HttpRequestMessage(HttpMethod.Get, url + Rand());


                                req.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36");
                                req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };

                                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);

                                if (!resp.IsSuccessStatusCode)
                                {
                                    Log($"{url} - HTTP {resp.StatusCode}");
                                    attempts++;
                                    continue;
                                }

                                using var stream = await resp.Content.ReadAsStreamAsync();
                                var sw = Stopwatch.StartNew();


                                while (sw.ElapsedMilliseconds < raceTimeMs)
                                {
                                    int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                                    if (n <= 0) break;
                                    bytes += n;
                                }

                                Log($"{url} - Success: {bytes / 1024.0 / 1024.0:F2} MB in {sw.ElapsedMilliseconds}ms");
                                return (url, bytes, true);
                            }
                            catch (Exception ex)
                            {
                                Log($"{url} - Attempt {attempts + 1} failed: {ex.Message}");
                                attempts++;
                                if (attempts >= maxAttempts) break;


                                await Task.Delay(50);
                            }
                        }

                        return (url, 0, false);
                    }
                    catch (Exception ex)
                    {
                        Log($"{url} - Critical error: {ex.Message}");
                        return (url, 0, false);
                    }
                }));
            }

            var results = await Task.WhenAll(tasks);
            var successfulResults = results.Where(r => r.success).ToArray();

            if (successfulResults.Length == 0)
            {
                Log("All download sources failed, using fallback");
                return urls[0];
            }

            Array.Sort(successfulResults, (a, b) => b.bytes.CompareTo(a.bytes));
            var best = successfulResults[0];
            Log($"Best { (isDownload ? "download" : "upload") } source: {best.url} - {best.bytes / 1024.0 / 1024.0:F2} MB");

            return best.url;
        }

        // ======================================================

        // ======================================================
        public static async Task<double> TestDownloadAsync(
            int durationSec = 15,
            int threads = 16,
            Action<double>? progress = null)
        {
            Log("Starting download test...");
            Interlocked.Exchange(ref currentBestDownloadUrl, DownloadSources[0]);

            long totalBytes = 0;
            var sw = Stopwatch.StartNew();
            List<Task> worker = new();
            var cts = new CancellationTokenSource();


            var managerTask = Task.Run(async () =>
            {
                while (sw.Elapsed.TotalSeconds < durationSec && !cts.Token.IsCancellationRequested)
                {
                    try
                    {

                        string best = await PickFastestAsync(DownloadSources, raceTimeMs: 2000, isDownload: true);
                        Interlocked.Exchange(ref currentBestDownloadUrl, best);


                        await Task.Delay(1500, cts.Token);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Log($"Manager task error: {ex.Message}");
                    }
                }
            });


            for (int i = 0; i < threads; i++)
            {
                worker.Add(Task.Run(async () =>
                {

                    byte[] buf = new byte[512 * 1024];

                    while (sw.Elapsed.TotalSeconds < durationSec && !cts.Token.IsCancellationRequested)
                    {
                        try
                        {
                            string dynamicUrl = currentBestDownloadUrl;


                            using var req = new HttpRequestMessage(HttpMethod.Get, dynamicUrl + Rand());
                            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };


                            using var workerCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, new CancellationTokenSource(20000).Token);

                            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, workerCts.Token);
                            resp.EnsureSuccessStatusCode();

                            using var stream = await resp.Content.ReadAsStreamAsync();

                            while (sw.Elapsed.TotalSeconds < durationSec && !cts.Token.IsCancellationRequested)
                            {
                                int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                                if (n <= 0) break;

                                long now = Interlocked.Add(ref totalBytes, n);
                                double speedMbps = (now * 8.0 / 1_000_000) / Math.Max(sw.Elapsed.TotalSeconds, 0.1);
                                progress?.Invoke(speedMbps);
                            }
                        }
                        catch (TaskCanceledException)
                        {
                            break;
                        }
                        catch (Exception ex)
                        {
                            Log($"Worker error: {ex.Message}");
                            await Task.Delay(500, cts.Token);
                        }
                    }
                }));
            }

            try
            {

                await Task.Delay(TimeSpan.FromSeconds(durationSec), cts.Token);
            }
            catch (TaskCanceledException) { }


            cts.Cancel();


            try
            {

                await Task.WhenAll(worker.Concat(new[] { managerTask }))
                          .WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
                 Log("Download cleanup timed out, exiting gracefully.");
            }
            catch (Exception ex)
            {
                Log($"Final download await error: {ex.Message}");
            }

            double finalSpeed = Math.Round((totalBytes * 8.0 / 1_000_000) / Math.Max(sw.Elapsed.TotalSeconds, 0.1), 1);
            Log($"Download test completed: {finalSpeed} Mbps, Total: {totalBytes / 1024.0 / 1024.0:F2} MB");


            worker.Clear();
            GC.Collect();
            GC.WaitForPendingFinalizers();

            return finalSpeed;
        }

        // ======================================================

        // ======================================================
        public static async Task<double> TestUploadAsync(
            int durationSec = 5,
            int threads = 8,
            Action<double>? progress = null)
        {
            Log("Starting upload test...");
            Interlocked.Exchange(ref currentBestUploadUrl, UploadSources[0]);


            byte[] payload = new byte[512 * 1024];
            _rng.NextBytes(payload);

            long totalBytes = 0;
            var sw = Stopwatch.StartNew();
            List<Task> worker = new();
            var cts = new CancellationTokenSource();


            var managerTask = Task.Run(async () =>
            {
                while (sw.Elapsed.TotalSeconds < durationSec && !cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        string best = await PickFastestAsync(UploadSources, raceTimeMs: 2000, isDownload: false);
                        Interlocked.Exchange(ref currentBestUploadUrl, best);

                        await Task.Delay(1500, cts.Token);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Log($"Upload manager error: {ex.Message}");
                    }
                }
            });

            for (int i = 0; i < threads; i++)
            {
                worker.Add(Task.Run(async () =>
                {
                    var contentType = new MediaTypeHeaderValue("application/octet-stream");

                    while (sw.Elapsed.TotalSeconds < durationSec && !cts.Token.IsCancellationRequested)
                    {

                        using var uploadTimeoutCts = new CancellationTokenSource(5000);

                        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, uploadTimeoutCts.Token);
                        string url = currentBestUploadUrl + Rand();
                        try
                        {
                            var content = new ByteArrayContent(payload);
                            content.Headers.ContentType = contentType;


                            using var resp = await http.PostAsync(url, content, linkedCts.Token);
                            resp.EnsureSuccessStatusCode();

                            long now = Interlocked.Add(ref totalBytes, payload.Length);
                            double speedMbps = (now * 8.0 / 1_000_000) / Math.Max(sw.Elapsed.TotalSeconds, 0.1);
                            progress?.Invoke(speedMbps);
                        }
                        catch (TaskCanceledException ex) when (uploadTimeoutCts.IsCancellationRequested)
                        {

                            Log($"Upload request timed out for worker: {url}");
                            await Task.Delay(500, cts.Token);
                        }
                        catch (TaskCanceledException)
                        {
                            break;
                        }
                        catch (Exception ex)
                        {
                            Log($"Upload worker error: {ex.Message}");
                            await Task.Delay(500, cts.Token);
                        }
                    }
                }));
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(durationSec), cts.Token);
            }
            catch (TaskCanceledException) { }

            cts.Cancel();


            try
            {
                await Task.WhenAll(worker.Concat(new[] { managerTask }))
                          .WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
                Log("Upload cleanup timed out, exiting gracefully.");
            }
            catch (Exception ex)
            {
                Log($"Upload final await error: {ex.Message}");
            }

            double finalSpeed = Math.Round((totalBytes * 8.0 / 1_000_000) / Math.Max(sw.Elapsed.TotalSeconds, 0.1), 1);
            Log($"Upload test completed: {finalSpeed} Mbps, Total: {totalBytes / 1024.0 / 1024.0:F2} MB");


            worker.Clear();
            GC.Collect();
            GC.WaitForPendingFinalizers();

            return finalSpeed;
        }
    }
}
