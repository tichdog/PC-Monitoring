using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.Core;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace LiteMonitor
{

    public class CustomProgressBar : ProgressBar
    {
        public CustomProgressBar()
        {
            this.SetStyle(ControlStyles.UserPaint, true);
            this.SetStyle(ControlStyles.AllPaintingInWmPaint, true);
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle rect = this.ClientRectangle;
            Graphics g = e.Graphics;


            using (SolidBrush backgroundBrush = new SolidBrush(this.BackColor))
            {
                g.FillRectangle(backgroundBrush, rect);
            }


            if (this.Value > 0)
            {
                Rectangle progressRect = new Rectangle(
                    rect.X, rect.Y,
                    (int)(rect.Width * ((double)this.Value / this.Maximum)),
                    rect.Height
                );

                using (SolidBrush progressBrush = new SolidBrush(this.ForeColor))
                {
                    g.FillRectangle(progressBrush, progressRect);
                }


                using (Pen borderPen = new Pen(Color.FromArgb(100, this.ForeColor), 1))
                {
                    g.DrawRectangle(borderPen, progressRect);
                }
            }


            using (Pen borderPen = new Pen(Color.FromArgb(80, this.ForeColor), 1))
            {
                g.DrawRectangle(borderPen, rect);
            }
        }
    }

    public class SpeedTestForm : Form
    {

        private Label lblStatus;
        private Label lblSpeed;
        private Label lblLocalSpeed;
        private ProgressBar bar;
        private Button btnClose;
        private Button btnRetry;


        private enum SpeedTestPhase { Idle, Download, Upload, Complete }
        private SpeedTestPhase _currentPhase = SpeedTestPhase.Idle;


        private readonly int _downloadSeconds = 15;
        private readonly int _uploadSeconds = 7;


        private double lastDownload = 0;
        private double lastUpload = 0;


        private double maxLocalDownload = 0;
        private double maxLocalUpload = 0;


        private Point _dragOffset;


        private System.Windows.Forms.Timer _localDataTimer;


        private const int DownloadStartProgress = 0;
        private const int DownloadEndProgress = 70;
        private const int UploadEndProgress = 95;
        private const int FinalProgress = 100;


        private const int ButtonWidth = 80;
        private const int ButtonHeight = 30;
        private const int ButtonSpacing = 10;


        private Theme _currentTheme;
        private readonly Settings _cfg;


        private int ScaleDPI(int value)
        {
            using (Graphics g = this.CreateGraphics())
            {
                float dpiScale = g.DpiX / 96f;
                return (int)(value * dpiScale);
            }
        }

        public SpeedTestForm()
        {

            _currentTheme = ThemeManager.Current;
            _cfg = Settings.Load();

            FormBorderStyle = FormBorderStyle.None;
            Width = ScaleDPI(400);
            Height = ScaleDPI(280);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ThemeManager.ParseColor(_currentTheme.Color.Background);
            ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextPrimary);
            TopMost = true;


            ShowInTaskbar = false;


            this.Opacity = _cfg.Opacity;
            this.SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.DoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

            int currentTop = ScaleDPI(25);


            lblStatus = new Label
            {
                Text = "🌐 Тест скорости сети",
                AutoSize = false,
                Width = Width,
                Height = ScaleDPI(30),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(_currentTheme.Font.Family, 13, FontStyle.Bold),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextTitle),
                Top = currentTop
            };
            currentTop += lblStatus.Height + ScaleDPI(12);


            lblLocalSpeed = new Label
            {
                Text = "Ожидание...",
                AutoSize = false,
                Width = Width,
                Height = ScaleDPI(70),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(_currentTheme.Font.Family, 20, FontStyle.Bold),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.ValueSafe),
                Top = currentTop
            };
            currentTop += lblLocalSpeed.Height + ScaleDPI(15);


            lblSpeed = new Label
            {
                Text = "Интернет: ↓ 0.0 Мбит/с ↑ 0.0 Мбит/с",
                AutoSize = false,
                Width = Width,
                Height = ScaleDPI(22),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(_currentTheme.Font.Family, 10, FontStyle.Bold),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextGroup),
                Top = currentTop
            };
            currentTop += lblSpeed.Height + ScaleDPI(18);


        bar = new CustomProgressBar
        {
            Width = Width - ScaleDPI(80),
            Height = ScaleDPI(16),
            Left = ScaleDPI(40),
            Top = currentTop,
            Maximum = 100,
            BackColor = ThemeManager.ParseColor(_currentTheme.Color.BarBackground),
            ForeColor = ThemeManager.ParseColor(_currentTheme.Color.BarLow)
        };
            currentTop += bar.Height + ScaleDPI(30);


            int totalButtonWidth = (ScaleDPI(ButtonWidth) * 2) + ScaleDPI(ButtonSpacing);
            int startX = (Width - totalButtonWidth) / 2;
            int buttonY = Height - ScaleDPI(ButtonHeight) - ScaleDPI(30);


            btnClose = new Button
            {
                Text = "Выход",
                Width = ScaleDPI(ButtonWidth),
                Height = ScaleDPI(ButtonHeight),
                Top = buttonY,
                Left = (Width - ScaleDPI(ButtonWidth)) / 2,
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeManager.ParseColor(_currentTheme.Color.GroupBackground),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextPrimary),
                Visible = true
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (_, __) => this.Close();


            btnRetry = new Button
            {
                Text = "Повторить",
                Width = ScaleDPI(ButtonWidth),
                Height = ScaleDPI(ButtonHeight),
                Top = buttonY,
                Left = startX,
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeManager.ParseColor(_currentTheme.Color.GroupBackground),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextPrimary),
                Visible = false
            };
            btnRetry.FlatAppearance.BorderSize = 0;
            btnRetry.Click += BtnRetry_Click;


            _localDataTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _localDataTimer.Tick += UpdateLocalNetworkData;


            Controls.Add(lblStatus);
            Controls.Add(lblLocalSpeed);
            Controls.Add(lblSpeed);
            Controls.Add(bar);
            Controls.Add(btnClose);
            Controls.Add(btnRetry);


            MakeMovable(this);
            foreach (Control control in Controls)
            {
                MakeMovable(control);
            }

            ApplyRounded();
        }


        private void MakeMovable(Control control)
        {
            control.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) _dragOffset = e.Location;
            };
            control.MouseMove += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (Math.Abs(e.X - _dragOffset.X) + Math.Abs(e.Y - _dragOffset.Y) < 1) return;
                    Location = new Point(Left + e.X - _dragOffset.X, Top + e.Y - _dragOffset.Y);
                }
            };
        }


        private void BtnRetry_Click(object sender, EventArgs e)
        {

            Invoke(new Action(() =>
            {
                lblStatus.Text = "🚀 Тест скорости запущен...";
                lblSpeed.Text = "Интернет: ↓ 0.0 Мбит/с ↑ 0.0 Мбит/с";
                lblLocalSpeed.Text = "Измерение сетевого трафика...";
                lblLocalSpeed.ForeColor = ThemeManager.ParseColor(_currentTheme.Color.ValueSafe);
                bar.Value = 0;
                btnClose.Visible = true;
                btnClose.Left = (Width - ScaleDPI(ButtonWidth)) / 2;
                btnRetry.Visible = false;
            }));


            maxLocalDownload = 0;
            maxLocalUpload = 0;
            _currentPhase = SpeedTestPhase.Idle;


            Task.Run(RunTest);
        }


        private void UpdateLocalNetworkData(object sender, EventArgs e)
        {
            try
            {
                var hardwareMonitor = HardwareMonitor.Instance;
                if (hardwareMonitor != null)
                {
                    float? uploadBps = hardwareMonitor.Get("NET.Up");
                    float? downloadBps = hardwareMonitor.Get("NET.Down");


                    double currentLocalDownload = downloadBps.HasValue ? downloadBps.Value / 1024f / 1024f : 0f;
                    double currentLocalUpload = uploadBps.HasValue ? uploadBps.Value / 1024f / 1024f : 0f;

                    if (_currentPhase == SpeedTestPhase.Download)
                    {
                        if (currentLocalDownload > maxLocalDownload) maxLocalDownload = currentLocalDownload;
                    }

                    if (_currentPhase == SpeedTestPhase.Upload)
                    {
                        if (currentLocalUpload > maxLocalUpload) maxLocalUpload = currentLocalUpload;
                    }


                    Invoke(new Action(() =>
                    {
                        if (_currentPhase == SpeedTestPhase.Download)
                        {
                            lblLocalSpeed.Text = $" ↓ {currentLocalDownload:F1}MB/s   ↑ 0.0MB/s";
                        }
                        else if (_currentPhase == SpeedTestPhase.Upload)
                        {
                            lblLocalSpeed.Text = $" ↓ {maxLocalDownload:F1}MB/s   ↑ {currentLocalUpload:F1}MB/s";
                        }
                    }));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SpeedTestForm] Local network data update failed: {ex.Message}");
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (Owner != null)
                CenterToParent();
            else
            {
                Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(
                    screen.Left + (screen.Width - Width) / 2,
                    screen.Top + (screen.Height - Height) / 2
                );
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _localDataTimer.Start();
            Task.Run(RunTest);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            _localDataTimer?.Stop();
            _localDataTimer?.Dispose();

            _isDisposed = true;
        }


        private bool _isDisposed = false;


        private void ApplyRounded()
        {
            try
            {
                var gp = new System.Drawing.Drawing2D.GraphicsPath();
                int cornerRadius = Math.Max(ScaleDPI(4), _currentTheme.Layout.CornerRadius);
                int diameter = cornerRadius * 2;
                gp.AddArc(0, 0, diameter, diameter, 180, 90);
                gp.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
                gp.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
                gp.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
                gp.CloseFigure();
                Region = new Region(gp);
            }
            catch
            {

                var gp = new System.Drawing.Drawing2D.GraphicsPath();
                gp.AddArc(0, 0, ScaleDPI(20), ScaleDPI(20), 180, 90);
                gp.AddArc(Width - ScaleDPI(20), 0, ScaleDPI(20), ScaleDPI(20), 270, 90);
                gp.AddArc(Width - ScaleDPI(20), Height - ScaleDPI(20), ScaleDPI(20), ScaleDPI(20), 0, 90);
                gp.AddArc(0, Height - ScaleDPI(20), ScaleDPI(20), ScaleDPI(20), 90, 90);
                gp.CloseFigure();
                Region = new Region(gp);
            }
        }

        private async Task RunTest()
        {

            Invoke(new Action(() =>
            {

                btnRetry.Visible = false;
                lblStatus.Text = "🚀 Тест скорости запущен...";
                lblSpeed.Text = "Интернет: ↓ 0.0 Мбит/с ↑ 0.0 Мбит/с";
                bar.Value = DownloadStartProgress;
                lblLocalSpeed.Text = "Подключение к серверу...";
                lblLocalSpeed.ForeColor = ThemeManager.ParseColor(_currentTheme.Color.ValueSafe);
            }));

            // ----------------------------------------------------

            // ----------------------------------------------------
            _currentPhase = SpeedTestPhase.Download;
            Invoke(new Action(() =>
            {
                lblStatus.Text = "▶ Запуск теста загрузки...";
                lblSpeed.Text = "Подключение к серверу...";
            }));

            lastDownload = await RunDownloadPhase(DownloadStartProgress, DownloadEndProgress);

            // ----------------------------------------------------

            // ----------------------------------------------------
            Invoke(new Action(() =>
            {
                lblStatus.Text = "✅ Тест загрузки завершён";
                lblSpeed.Text = $"Интернет: ↓ {lastDownload:F1} Мбит/с   ↑ 0.0 Мбит/с";
                lblLocalSpeed.Text = $" ↓ {maxLocalDownload:F1}MB/s   ↑ 0.0MB/s";
                lblLocalSpeed.ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextPrimary);
            }));

            // ----------------------------------------------------

            // ----------------------------------------------------
            _currentPhase = SpeedTestPhase.Upload;
            Invoke(new Action(() =>
            {
                lblStatus.Text = "▶ Запуск теста отдачи...";
                lblSpeed.Text = $"Интернет: ↓ {lastDownload:F1} Мбит/с   ↑ Подключение...";
                lblLocalSpeed.ForeColor = ThemeManager.ParseColor(_currentTheme.Color.ValueSafe);
            }));

            lastUpload = await RunUploadPhase(DownloadEndProgress, UploadEndProgress);

            // ----------------------------------------------------

            // ----------------------------------------------------
            Invoke(new Action(() =>
            {
                lblStatus.Text = "✅ Тест отдачи завершён";
                lblSpeed.Text = $"Интернет: ↓ {lastDownload:F1} Мбит/с   ↑ {lastUpload:F1} Мбит/с";
            }));

            // ----------------------------------------------------

            // ----------------------------------------------------
            _currentPhase = SpeedTestPhase.Complete;
            Invoke(new Action(() =>
            {
                lblStatus.Text = "🎯 Тест скорости завершён";


                lblLocalSpeed.Text = $" ↓ {maxLocalDownload:F1}MB/s   ↑ {maxLocalUpload:F1}MB/s";
                lblLocalSpeed.ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextPrimary);


                lblSpeed.Text = $"Интернет: ↓ {lastDownload:F1} Мбит/с   ↑ {lastUpload:F1} Мбит/с";

                bar.Value = FinalProgress;


                btnClose.Text = "Выход";
                int totalButtonWidth = (ScaleDPI(ButtonWidth) * 2) + ScaleDPI(ButtonSpacing);
                int startX = (Width - totalButtonWidth) / 2;
                btnClose.Left = startX + ScaleDPI(ButtonWidth) + ScaleDPI(ButtonSpacing);
                btnClose.Visible = true;
                btnRetry.Visible = true;
            }));
        }

        // ===========================================

        // ===========================================
        private async Task<double> RunDownloadPhase(int startProgress, int endProgress)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            int totalDurationMs = _downloadSeconds * 1000;


            long lastUiTick = 0;
            int lastSeconds = -1;

            double result = await NetworkSpeedTester.TestDownloadAsync(
                durationSec: _downloadSeconds,
                threads: 8,
                progress: speed =>
                {



                    long now = stopwatch.ElapsedMilliseconds;
                    if (_isDisposed) return;
                    if (now - lastUiTick < 100 && now < totalDurationMs) return;
                    lastUiTick = now;

                    Invoke(new Action(() =>
                    {
                        if (_isDisposed || IsDisposed) return;

                        lblSpeed.Text = $"Интернет: ↓ {speed:F1} Мбит/с   ↑ 0.0 Мбит/с";


                        double timeRatio = (double)now / totalDurationMs;
                        int progressRange = endProgress - startProgress;
                        int progressValue = startProgress + (int)(timeRatio * progressRange);
                        bar.Value = Math.Min(progressValue, endProgress);


                        int remainingSeconds = (int)Math.Ceiling((totalDurationMs - now) / 1000.0);

                        if (remainingSeconds != lastSeconds)
                        {
                            lastSeconds = remainingSeconds;
                            lblStatus.Text = $"Загрузка... ({remainingSeconds} с)";
                        }
                    }));
                }
            );
            stopwatch.Stop();
            Invoke(new Action(() => bar.Value = endProgress));
            return result;
        }

        // ===========================================

        // ===========================================
        private async Task<double> RunUploadPhase(int startProgress, int endProgress)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            int totalDurationMs = _uploadSeconds * 1000;


            long lastUiTick = 0;
            int lastSeconds = -1;

            double result = await NetworkSpeedTester.TestUploadAsync(
                durationSec: _uploadSeconds,
                threads: 8,
                progress: speed =>
                {

                    long now = stopwatch.ElapsedMilliseconds;
                    if (_isDisposed) return;
                    if (now - lastUiTick < 100 && now < totalDurationMs) return;
                    lastUiTick = now;

                    Invoke(new Action(() =>
                    {
                        if (_isDisposed || IsDisposed) return;

                        lblSpeed.Text = $"Интернет: ↓ {lastDownload:F1} Мбит/с   ↑ {speed:F1} Мбит/с";


                        double timeRatio = (double)now / totalDurationMs;
                        int progressRange = endProgress - startProgress;
                        int progressValue = startProgress + (int)(timeRatio * progressRange);
                        bar.Value = Math.Min(progressValue, endProgress);


                        int remainingSeconds = (int)Math.Ceiling((totalDurationMs - now) / 1000.0);
                        if (remainingSeconds != lastSeconds)
                        {
                            lastSeconds = remainingSeconds;
                            lblStatus.Text = $"Отдача... ({remainingSeconds} с)";
                        }
                    }));
                }
            );
            stopwatch.Stop();
            Invoke(new Action(() => bar.Value = endProgress));
            return result;
        }
    }
}