using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LiteMonitor.src.Core;

namespace LiteMonitor
{
    public class DownloadContext
    {
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string[] Urls { get; set; } = Array.Empty<string>();
        public string SavePath { get; set; } = "";


        public string VersionLabel { get; set; } = "";
    }

    public partial class DownloadDialog : Form
    {
        private readonly List<string> _sortedUrls;
        private readonly DownloadContext _context;
        private readonly Settings _settings;

        private CancellationTokenSource? _cts;
        private Stopwatch _speedWatch;

        public DownloadDialog(DownloadContext context, Settings settings)
        {
            InitializeComponent();
            this.StartPosition = FormStartPosition.CenterScreen;
            this.TopMost = true;

            _context = context;
            _settings = settings;
            _sortedUrls = new List<string>(_context.Urls);


            this.Text = $"⚡️LiteMonitor - {_context.Title}";
            lblVersion.Text = _context.VersionLabel;


            rtbChangelog.Text = _context.Description;
            rtbChangelog.SelectAll();
            rtbChangelog.SelectionIndent = 6;
            rtbChangelog.SelectionRightIndent = 5;
            rtbChangelog.DeselectAll();
            rtbChangelog.SelectionStart = 0;

            rtbChangelog.DetectUrls = true;
            rtbChangelog.LinkClicked += RtbChangelog_LinkClicked;

            rtbChangelog.ScrollBars = RichTextBoxScrollBars.Vertical;


            btnUpdate.Text = "Установить";

            label1.Text = _context.Title;
            btnCancel.Text = "Отмена";
            lblStatus.Text = "Готово";


            this.ActiveControl = btnUpdate;


            if (_context.Urls.Length > 1) Task.Run(TestMirrors);
        }

        private void RtbChangelog_LinkClicked(object? sender, LinkClickedEventArgs e)
        {
            try
            {

                Process.Start(new ProcessStartInfo
                {
                    FileName = e.LinkText,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                string title = "Ошибка";
                string msg = $"Не удалось открыть ссылку: {e.LinkText}\nОшибка: {ex.Message}";

                MessageBox.Show(msg, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {

            if (_cts != null)
            {
                _cts.Cancel();
            }
            else
            {
                this.Close();
            }
        }


        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_cts != null && e.CloseReason == CloseReason.UserClosing)
            {
                string msg = "Идёт загрузка файла. Вы уверены, что хотите отменить?";
                string title = "Подтверждение";

                if (MessageBox.Show(msg, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
                {
                    e.Cancel = true;
                    return;
                }
                _cts.Cancel();
            }
            base.OnFormClosing(e);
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
                        return response.IsSuccessStatusCode ? (url, sw.ElapsedMilliseconds) : (url, long.MaxValue);
                    }
                    catch
                    {
                        return (url, long.MaxValue);
                    }
                });

                var results = await Task.WhenAll(tasks);

                var sorted = results
                    .Where(x => x.Item2 != long.MaxValue)
                    .OrderBy(x => x.Item2)
                    .Select(x => x.url)
                    .ToList();

                if (sorted.Count > 0)
                {
                    lock (_sortedUrls)
                    {
                        _sortedUrls.Clear();
                        _sortedUrls.AddRange(sorted);
                        foreach (var url in _context.Urls)
                        {
                            if (!_sortedUrls.Contains(url)) _sortedUrls.Add(url);
                        }
                    }
                    Debug.WriteLine($"[DownloadDialog] Зеркала отсортированы: {string.Join(", ", _sortedUrls)}");
                }
            }
            catch { }
        }

        private async void btnUpdate_Click(object sender, EventArgs e)
        {
            btnUpdate.Enabled = false;
            btnCancel.Enabled = true;

            _cts = new CancellationTokenSource();
            _speedWatch = Stopwatch.StartNew();


            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = 0;

            bool downloadSuccess = false;
            Exception? lastError = null;


            List<string> downloadList;
            lock (_sortedUrls)
            {
                downloadList = new List<string>(_sortedUrls);
            }

            try
            {

                foreach (var url in downloadList)
                {
                    if (_cts.IsCancellationRequested) break;

                    try
                    {
                        lblStatus.Text = $"Подключение к серверу загрузки...";


                        var handler = new SocketsHttpHandler();

                        using var http = new HttpClient(handler)
                        {
                            Timeout = TimeSpan.FromMinutes(10)
                        };
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("LiteMonitor/1.0");


                        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, _cts.Token);

                        if (!resp.IsSuccessStatusCode)
                        {
                            throw new HttpRequestException($"Ошибка HTTP: {resp.StatusCode}");
                        }

                        long totalBytes = resp.Content.Headers.ContentLength ?? -1;


                        using (var fs = new FileStream(_context.SavePath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        using (var stream = await resp.Content.ReadAsStreamAsync(_cts.Token))
                        {
                            byte[] buffer = new byte[81920];
                            long totalRead = 0;
                            int bytesRead;

                            long lastSpeedCheckBytes = 0;
                            long lastSpeedCheckTime = 0;

                            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, _cts.Token)) > 0)
                            {
                                await fs.WriteAsync(buffer, 0, bytesRead, _cts.Token);
                                totalRead += bytesRead;


                                if (totalBytes > 0)
                                {
                                    int progressPct = (int)((double)totalRead / totalBytes * 100);
                                    if (progress.Value != progressPct) progress.Value = progressPct;
                                }
                                else
                                {
                                    if (progress.Style != ProgressBarStyle.Marquee)
                                        progress.Style = ProgressBarStyle.Marquee;
                                }


                                long now = _speedWatch.ElapsedMilliseconds;
                                if (now - lastSpeedCheckTime > 200)
                                {
                                    double speed = (totalRead - lastSpeedCheckBytes) / 1024.0 / 1024.0 / ((now - lastSpeedCheckTime) / 1000.0);
                                    string speedStr = speed.ToString("F1");
                                    string downloadedStr = (totalRead / 1024.0 / 1024.0).ToString("F1");
                                    string totalStr = totalBytes > 0 ? (totalBytes / 1024.0 / 1024.0).ToString("F1") : "??";

                                    lblStatus.Text = $"{downloadedStr}MB / {totalStr}MB  -  {speedStr} MB/s";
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
                        lblStatus.Text = "Переключение зеркала...";
                        continue;
                    }
                }

                if (!downloadSuccess)
                {
                     throw lastError ?? new Exception("Не удалось загрузить файл ни с одного зеркала.");
                }


                // ★★★ Fix: Explicitly clear CTS so OnFormClosing doesn't prompt user ★★★
                var ctsToDispose = _cts;
                _cts = null;
                ctsToDispose?.Dispose();

                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (OperationCanceledException)
            {

                CleanupPartialFile();
                lblStatus.Text = "Загрузка отменена";
                btnUpdate.Enabled = true;
                btnUpdate.Text = "Установить";
                btnCancel.Enabled = true;
                btnCancel.Text = "Закрыть";
                progress.Value = 0;
                progress.Style = ProgressBarStyle.Blocks;
            }
            catch (Exception ex)
            {
                CleanupPartialFile();
                string errTitle = "Ошибка";
                string errMsg = $"Ошибка загрузки:\n{ex.Message}";

                MessageBox.Show(errMsg, errTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);


                btnUpdate.Enabled = true;
                btnUpdate.Text = "Повторить";
                btnCancel.Enabled = true;
                btnCancel.Text = "Закрыть"; // при ошибке также показываем "Закрыть"
                progress.Value = 0;
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
            }
        }

        private void CleanupPartialFile()
        {
            try
            {
                if (File.Exists(_context.SavePath))
                    File.Delete(_context.SavePath);
            }
            catch {  }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterTitles();
        }

        private void CenterTitles()
        {

            if (label1 != null)
            {

                label1.Left = (this.ClientSize.Width - label1.Width) / 2;
            }

            if (lblVersion != null)
            {
                lblVersion.Left = (this.ClientSize.Width - lblVersion.Width) / 2;
            }
        }
    }
}
