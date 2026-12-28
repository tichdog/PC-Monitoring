using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace LiteMonitor
{
    public partial class DownloadWindow : Window
    {
        private static readonly Regex UrlRegex = new(@"https?://[^\s]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private readonly DownloadContext _context;
        private readonly Settings _settings;
        private readonly List<string> _sortedUrls;
        private CancellationTokenSource? _cts;
        private Stopwatch _speedWatch = new();
        private bool _downloading;

        public bool Success { get; private set; }

        public DownloadWindow(DownloadContext context, Settings settings)
        {
            InitializeComponent();
            _context = context;
            _settings = settings;
            _sortedUrls = new List<string>(context.Urls ?? Array.Empty<string>());

            var theme = ThemeManager.Current;
            var bg = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.Background));
            var text = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.TextPrimary));
            var title = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.TextTitle));
            RootGrid.Background = ThemeWpf.GetBrush(bg);
            Background = ThemeWpf.GetBrush(bg);
            TitleLabel.Foreground = ThemeWpf.GetBrush(title);
            VersionLabel.Foreground = ThemeWpf.GetBrush(text);
            ChangelogBox.Foreground = ThemeWpf.GetBrush(text);
            Progress.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarBackground));
            Progress.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarLow));

            VersionLabel.Text = _context.VersionLabel;
            TitleLabel.Text = "⚡️LiteMonitor - " + _context.Title;
            StatusLabel.Text = LanguageManager.T("Download.Ready");
            ChangelogBox.Document = BuildDocument(_context.Description ?? "");

            if (_sortedUrls.Count > 1) Task.Run(TestMirrors);
        }

        private static FlowDocument BuildDocument(string text)
        {
            var doc = new FlowDocument { PagePadding = new Thickness(4) };
            var paragraph = new Paragraph();
            int last = 0;
            foreach (Match m in UrlRegex.Matches(text))
            {
                if (m.Index > last)
                    paragraph.Inlines.Add(new Run(text.Substring(last, m.Index - last)));
                string url = m.Value.TrimEnd('.', ',', ')', ';');
                var link = new Hyperlink(new Run(url)) { NavigateUri = new Uri(url) };
                link.RequestNavigate += (_, e) =>
                {
                    try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
                    catch (Exception ex) { UiDialogs.ShowMessage(LanguageManager.T("Download.LinkError") + "\n" + ex.Message, LanguageManager.T("Download.Error"), UiMessageKind.Error); }
                };
                paragraph.Inlines.Add(link);
                last = m.Index + url.Length;
            }
            if (last < text.Length) paragraph.Inlines.Add(new Run(text.Substring(last)));
            doc.Blocks.Add(paragraph);
            return doc;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_cts != null)
            {
                _cts.Cancel();
            }
            else
            {
                Close();
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_downloading)
            {
                if (MessageBox.Show(LanguageManager.T("Download.ConfirmCancel"), LanguageManager.T("Download.ConfirmTitle"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.No)
                {
                    e.Cancel = true;
                    return;
                }
                _cts?.Cancel();
            }
            base.OnClosing(e);
        }

        private async Task TestMirrors()
        {
            if (_context.Urls.Length <= 1) return;
            try
            {
                var tasks = _context.Urls.Select(async url =>
                {
                    try
                    {
                        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        var sw = Stopwatch.StartNew();
                        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                        sw.Stop();
                        return (url, response.IsSuccessStatusCode ? sw.ElapsedMilliseconds : long.MaxValue);
                    }
                    catch
                    {
                        return (url, long.MaxValue);
                    }
                });

                var results = await Task.WhenAll(tasks);
                var sorted = results.Where(x => x.Item2 != long.MaxValue).OrderBy(x => x.Item2).Select(x => x.url).ToList();
                if (sorted.Count > 0)
                {
                    lock (_sortedUrls)
                    {
                        _sortedUrls.Clear();
                        _sortedUrls.AddRange(sorted);
                        foreach (var url in _context.Urls)
                            if (!_sortedUrls.Contains(url)) _sortedUrls.Add(url);
                    }
                }
            }
            catch { }
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            UpdateButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            _downloading = true;
            _cts = new CancellationTokenSource();
            _speedWatch = Stopwatch.StartNew();

            Progress.Value = 0;
            bool downloadSuccess = false;
            Exception? lastError = null;

            List<string> downloadList;
            lock (_sortedUrls) downloadList = new List<string>(_sortedUrls);

            try
            {
                foreach (var url in downloadList)
                {
                    if (_cts.IsCancellationRequested) break;
                    try
                    {
                        StatusLabel.Text = LanguageManager.T("Download.Connecting");
                        using var handler = new SocketsHttpHandler();
                        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("LiteMonitor/1.0");

                        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
                        if (!resp.IsSuccessStatusCode)
                            throw new HttpRequestException($"HTTP {resp.StatusCode}");

                        long totalBytes = resp.Content.Headers.ContentLength ?? -1;
                        using (var fs = new FileStream(_context.SavePath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        using (var stream = await resp.Content.ReadAsStreamAsync(_cts.Token))
                        {
                            byte[] buffer = new byte[81920];
                            long totalRead = 0;
                            long lastSpeedCheckBytes = 0;
                            long lastSpeedCheckTime = 0;
                            int bytesRead;

                            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, _cts.Token)) > 0)
                            {
                                await fs.WriteAsync(buffer, 0, bytesRead, _cts.Token);
                                totalRead += bytesRead;

                                if (totalBytes > 0)
                                {
                                    int pct = (int)((double)totalRead / totalBytes * 100);
                                    if ((int)Progress.Value != pct) Progress.Value = pct;
                                }

                                long now = _speedWatch.ElapsedMilliseconds;
                                if (now - lastSpeedCheckTime > 200)
                                {
                                    double speed = (totalRead - lastSpeedCheckBytes) / 1024.0 / 1024.0 / Math.Max(0.001, (now - lastSpeedCheckTime) / 1000.0);
                                    string downloaded = (totalRead / 1024.0 / 1024.0).ToString("F1");
                                    string total = totalBytes > 0 ? (totalBytes / 1024.0 / 1024.0).ToString("F1") : "??";
                                    SpeedLabel.Text = $"{downloaded}MB / {total}MB  -  {speed:F1} MB/s";
                                    lastSpeedCheckBytes = totalRead;
                                    lastSpeedCheckTime = now;
                                }
                            }
                        }
                        downloadSuccess = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        if (ex is OperationCanceledException) throw;
                        StatusLabel.Text = LanguageManager.T("Download.SwitchingMirror");
                    }
                }

                if (!downloadSuccess)
                    throw lastError ?? new Exception(LanguageManager.T("Download.NoMirror"));

                var ctsToDispose = _cts;
                _cts = null;
                ctsToDispose?.Dispose();
                _downloading = false;
                Success = true;
                DialogResult = true;
                Close();
            }
            catch (OperationCanceledException)
            {
                CleanupPartialFile();
                StatusLabel.Text = LanguageManager.T("Download.Canceled");
                SpeedLabel.Text = "";
                UpdateButton.IsEnabled = true;
                UpdateButton.Content = LanguageManager.T("Download.Install");
                CancelButton.IsEnabled = true;
                CancelButton.Content = LanguageManager.T("Download.Close");
                Progress.Value = 0;
            }
            catch (Exception ex)
            {
                CleanupPartialFile();
                UiDialogs.ShowMessage(LanguageManager.T("Download.ErrorMessage") + "\n" + ex.Message, LanguageManager.T("Download.Error"), UiMessageKind.Error);
                UpdateButton.IsEnabled = true;
                UpdateButton.Content = LanguageManager.T("Download.Retry");
                CancelButton.Content = LanguageManager.T("Download.Close");
                Progress.Value = 0;
            }
            finally
            {
                _downloading = false;
                _cts?.Dispose();
                _cts = null;
            }
        }

        private void CleanupPartialFile()
        {
            try
            {
                if (File.Exists(_context.SavePath)) File.Delete(_context.SavePath);
            }
            catch { }
        }
    }
}
