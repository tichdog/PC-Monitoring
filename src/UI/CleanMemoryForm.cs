using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;

namespace LiteMonitor.src.UI
{
    public class CleanMemoryForm : Form
    {
        private Label _lblTitle;
        private Label _lblPercent;
        private CustomProgressBar _bar; // Reusing CustomProgressBar from SpeedTestForm
        private Theme _currentTheme;
        private Point _dragOffset;

        // GDI+ Resources to dispose
        private Font _fontTitle;
        private Font _fontPercent;

        public CleanMemoryForm()
        {
            _currentTheme = ThemeManager.Current;


            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;


            this.Size = new Size(ScaleDPI(260), ScaleDPI(160));
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;


            this.BackColor = ThemeManager.ParseColor(_currentTheme.Color.Background);


            this.Opacity = Settings.Load().Opacity;


            InitializeUI();


            ApplyRounded();


            MakeMovable(this);
            foreach (Control c in Controls) MakeMovable(c);
        }


        private int ScaleDPI(int value)
        {
            using (Graphics g = this.CreateGraphics())
            {
                float dpiScale = g.DpiX / 96f;
                return (int)(value * dpiScale);
            }
        }


        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fontTitle?.Dispose();
                _fontPercent?.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeUI()
        {
            int padding = ScaleDPI(20);
            int currentY = padding;


            _fontTitle = new Font(_currentTheme.Font.Family, 11f, FontStyle.Bold);
            _fontPercent = new Font(_currentTheme.Font.Family, 28f, FontStyle.Bold);


            _lblTitle = new Label
            {
                Text = LanguageManager.T("Menu.CleanMemory") + "...",
                AutoSize = false,
                Width = this.Width,
                Height = ScaleDPI(24),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = _fontTitle,
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.TextGroup),
                Top = currentY,
                Left = 0
            };
            this.Controls.Add(_lblTitle);
            currentY += _lblTitle.Height + ScaleDPI(10);


            _lblPercent = new Label
            {
                Text = "0%",
                AutoSize = false,
                Width = this.Width,
                Height = ScaleDPI(50),
                TextAlign = ContentAlignment.MiddleCenter,

                Font = _fontPercent,
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.ValueSafe),
                Top = currentY,
                Left = 0
            };
            this.Controls.Add(_lblPercent);
            currentY += _lblPercent.Height + ScaleDPI(15);


            _bar = new CustomProgressBar
            {
                Width = this.Width - (padding * 3),
                Height = ScaleDPI(6),
                Left = (padding * 3) / 2,
                Top = currentY,
                Maximum = 100,
                Value = 0,
                BackColor = ThemeManager.ParseColor(_currentTheme.Color.BarBackground),
                ForeColor = ThemeManager.ParseColor(_currentTheme.Color.BarLow)
            };
            this.Controls.Add(_bar);
        }

        public async Task StartCleaningAsync()
        {
            try
            {
                this.Show();
                this.Refresh();


                await Task.Run(() =>
                {

                    long lastTick = 0;

                    HardwareMonitor.Instance?.CleanMemory(progress =>
                    {
                        long now = DateTime.Now.Ticks;

                        if (progress < 100 && now - lastTick < 150000) return;

                        lastTick = now;


                        try
                        {
                            this.Invoke(new Action(() => UpdateProgress(progress)));
                        }
                        catch { }
                    });
                });


                UpdateProgress(100);


                _lblPercent.Text = "OK";
                _lblTitle.Text = LanguageManager.T("Menu.CleanMemorySuccess");
                await Task.Delay(800);
            }
            finally
            {
                this.Close();
            }
        }

        private void UpdateProgress(int val)
        {
            if (val > 100) val = 100;
            _bar.Value = val;
            _lblPercent.Text = $"{val}%";
        }


        private void ApplyRounded()
        {
            try
            {
                using (var gp = new GraphicsPath())
                {
                    int r = Math.Max(ScaleDPI(8), _currentTheme.Layout.CornerRadius);
                    int d = r * 2;
                    gp.AddArc(0, 0, d, d, 180, 90);
                    gp.AddArc(Width - d, 0, d, d, 270, 90);
                    gp.AddArc(Width - d, Height - d, d, d, 0, 90);
                    gp.AddArc(0, Height - d, d, d, 90, 90);
                    gp.CloseFigure();
                    Region = new Region(gp);
                }
            }
            catch { }
        }

        private void MakeMovable(Control control)
        {
            control.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) _dragOffset = e.Location; };
            control.MouseMove += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (Math.Abs(e.X - _dragOffset.X) + Math.Abs(e.Y - _dragOffset.Y) < 1) return;
                    Location = new Point(Left + e.X - _dragOffset.X, Top + e.Y - _dragOffset.Y);
                }
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            using (var p = new Pen(Color.FromArgb(40, 128, 128, 128), 1))
            {
                e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
