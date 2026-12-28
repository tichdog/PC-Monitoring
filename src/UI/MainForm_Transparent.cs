using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.UI;
using LiteMonitor.src.UI.Helpers;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiteMonitor
{
    public class MainForm : Form
    {
        private readonly Settings _cfg = Settings.Load();
        private UIController? _ui;


        private readonly MainFormWinHelper _winHelper;
        private readonly MainFormBizHelper _bizHelper;
        private readonly int _wmTaskbarCreated;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private CancellationTokenSource _displayChangeCts;

        private Point _dragOffset;
        private bool _uiDragging = false;
        private bool _resizingWidth = false;
        private int _resizeStartScreenX = 0;
        private int _resizeStartWidth = 0;

        private int ResizeEdge => Math.Max(6, (int)(8 * DeviceDpi / 96f));
        private bool IsOnResizeEdge(Point p) => p.X >= ClientSize.Width - ResizeEdge;


        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                cp.ExStyle &= ~0x00040000; // WS_EX_APPWINDOW
                if (_cfg != null && _cfg.TopMost)
                {
                    cp.ExStyle |= 0x00000008;
                }


                if (_cfg != null && _cfg.ClickThrough)
                {
                    cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT
                    cp.ExStyle |= 0x80000;
                }

                return cp;
            }
        }


        public void SetClickThrough(bool enable) => _winHelper.SetClickThrough(enable);
        public void InitAutoHideTimer() => _bizHelper.StartTimer();
        public void StopAutoHideTimer() => _bizHelper.StopTimer();
        public void HideTrayIcon() => _bizHelper.SetTrayVisible(false);
        public void ShowTrayIcon() => _bizHelper.SetTrayVisible(true);
        public void RebuildMenus() => _bizHelper.RebuildMenus();
        public void ShowNotification(string title, string text, ToolTipIcon icon) => _bizHelper.ShowNotification(title, text, icon);


        public void ToggleLayoutMode() => _bizHelper.ToggleLayoutMode();
        public void EnsureVisibleAndSavePos() => _bizHelper.SavePos();
        public void ApplyRoundedCorners() => _winHelper.ApplyRoundedCorners();
        public void RefreshTopMost(bool forceReinsert = false) => _winHelper.RefreshTopMost(_cfg.TopMost, forceReinsert);


        public void OpenTaskManager() => _bizHelper.OpenTaskManager();
        public void OpenSettings() => _bizHelper.OpenSettings();
        public void OpenTrafficHistory() => _bizHelper.OpenTrafficHistory();
        public void CleanMemory() => _bizHelper.CleanMemory();


        private TaskbarForm? _taskbar;

        public void ToggleTaskbar(bool show)
        {
            if (show)
            {
                if (_taskbar != null && !_taskbar.IsDisposed)
                {
                    if (_taskbar.TargetDevice != _cfg.TaskbarMonitorDevice)
                    {
                        _taskbar.Close();
                        _taskbar.Dispose();
                        _taskbar = null;
                    }
                }

                if (_taskbar == null || _taskbar.IsDisposed)
                {
                    if (_ui != null)
                    {
                        _taskbar = new TaskbarForm(_cfg, _ui, this);
                        _taskbar.Show();
                    }
                }
                else
                {
                    if (!_taskbar.Visible)
                    {
                        _taskbar.Show();
                        _taskbar.ReloadLayout();
                    }
                }
            }
            else
            {
                if (_taskbar != null)
                {
                    _taskbar.Close();
                    _taskbar.Dispose();
                    _taskbar = null;
                }
            }
        }


        public MainForm()
        {

            if (string.IsNullOrEmpty(_cfg.Language))
            {
                string sysLang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLower();
                string langPath = Path.Combine(AppContext.BaseDirectory, "resources/lang", $"{sysLang}.json");
                _cfg.Language = File.Exists(langPath) ? sysLang : "ru";
            }
            else
            {
                string configuredLangPath = Path.Combine(AppContext.BaseDirectory, "resources/lang", $"{_cfg.Language}.json");
                if (!File.Exists(configuredLangPath)) _cfg.Language = "ru";
            }
            LanguageManager.Load(_cfg.Language);
            _cfg.SyncToLanguage();



            UIUtils.ScaleFactor = this.DeviceDpi / 96f;

            TrafficLogger.Load();
            HardwareHistoryLogger.Load();
            src.Plugins.PluginManager.Instance.LoadPlugins(Path.Combine(AppContext.BaseDirectory, "resources", "plugins"));
            src.Plugins.PluginManager.Instance.Start();
            _ui = new UIController(_cfg, this);
            new src.WebServer.LiteWebServer(_cfg);


            BackColor = ThemeManager.ParseColor(ThemeManager.Current.Color.Background);


            _winHelper = new MainFormWinHelper(this);


            _wmTaskbarCreated = MainFormWinHelper.RegisterTaskbarCreatedMessage();




            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _winHelper.InitializeStyle(_cfg.TopMost, _cfg.ClickThrough);



            this.Opacity = 0;

            _bizHelper = new MainFormBizHelper(this, _cfg, _ui, _winHelper);
            _bizHelper.Initialize();




            _winHelper.StartFadeIn(_cfg.Opacity);


            BindEvents();
        }

        private void BindEvents()
        {

            MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (IsOnResizeEdge(e.Location))
                    {
                        _resizingWidth = true;
                        _resizeStartScreenX = Cursor.Position.X;
                        _resizeStartWidth = Width;
                        _ui?.SetDragging(true);
                        _uiDragging = true;
                        _bizHelper.IsDragging = true;
                        Capture = true;
                        return;
                    }
                    _ui?.SetDragging(true);
                    _uiDragging = true;
                    _bizHelper.IsDragging = true;
                    _dragOffset = e.Location;
                }
            };
            MouseMove += (_, e) =>
            {
                if (_resizingWidth && e.Button == MouseButtons.Left)
                {
                    int delta = Cursor.Position.X - _resizeStartScreenX;
                    int newWidth = Math.Max(80, _resizeStartWidth + delta);
                    var area = Screen.FromControl(this).WorkingArea;
                    newWidth = Math.Min(newWidth, area.Width);
                    _ui?.SetUserWidth(newWidth);
                    return;
                }

                if (e.Button == MouseButtons.Left)
                {
                    if (Math.Abs(e.X - _dragOffset.X) + Math.Abs(e.Y - _dragOffset.Y) < 1) return;
                    Location = new Point(Left + e.X - _dragOffset.X, Top + e.Y - _dragOffset.Y);
                }
                else if (!_uiDragging)
                {
                    Cursor = IsOnResizeEdge(e.Location) ? Cursors.SizeWE : Cursors.Default;
                }
            };
            MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
            {
                if (_resizingWidth)
                {
                    _resizingWidth = false;
                    Capture = false;
                    Cursor = Cursors.Default;
                    _ui?.SetDragging(false);
                    _uiDragging = false;
                    _bizHelper.IsDragging = false;
                    _cfg.Save();
                    _bizHelper.ClampToScreen();
                    _bizHelper.SavePos();
                    return;
                }
                _ui?.SetDragging(false);
                _uiDragging = false;
                _bizHelper.IsDragging = false;
                _bizHelper.ClampToScreen();
                _bizHelper.SavePos();
            }
            else if (e.Button == MouseButtons.Right)
            {
                _bizHelper.ShowMainMenu(Cursor.Position, _ui?.HitTest(e.Location));
            }
        };
            MouseLeave += (_, __) => { if (!_uiDragging && !_resizingWidth) Cursor = Cursors.Default; };


            this.DoubleClick += (_, __) => _bizHelper.HandleDoubleClick();

            // DPI / Resize
            this.Resize += (_, __) => _winHelper.ApplyRoundedCorners();
            this.VisibleChanged += (_, __) => { if (Visible) _winHelper.RefreshTopMost(_cfg.TopMost, forceReinsert: true); };
            this.HandleCreated += (_, __) => _winHelper.RefreshTopMost(_cfg.TopMost, forceReinsert: true);
        }

        public void ShowMainWindow()
        {
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.Activate();
            _cfg.HideMainForm = false;
            _cfg.Save();

            _bizHelper.ForceShow();
            _winHelper.RefreshTopMost(_cfg.TopMost, forceReinsert: true);
            _bizHelper.RebuildMenus();
        }

        public void HideMainWindow()
        {
            this.Hide();
            _cfg.HideMainForm = true;
            _cfg.Save();
            _bizHelper.RebuildMenus();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == _wmTaskbarCreated && _wmTaskbarCreated != 0)
            {


                if (_cfg.ShowTaskbar)
                {

                    this.BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            await Task.Delay(3000);
                            ToggleTaskbar(false);
                            ToggleTaskbar(true);
                        }
                        catch { }
                    }));
                }
            }

            if (m.Msg == WM_DISPLAYCHANGE)
            {


                _displayChangeCts?.Cancel();
                _displayChangeCts = new System.Threading.CancellationTokenSource();
                var token = _displayChangeCts.Token;

                Task.Delay(500, token).ContinueWith(t =>
                {
                    if (!t.IsCanceled)
                    {
                        this.BeginInvoke(new Action(() => _bizHelper?.RestorePos()));
                    }
                });
            }

            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            _ui?.Render(e.Graphics);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            _ui?.ApplyTheme(_cfg.Skin);
            _winHelper.ApplyRoundedCorners();
            this.Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);


            if (_cfg.HideMainForm) this.Hide();

            this.Update();


            _bizHelper.RestorePos();


            if (_cfg.HorizontalMode && _ui != null)
            {
                this.Size = new Size(this.Width, this.Height);
            }


            _winHelper.ApplyRoundedCorners();
            _bizHelper.KeepVisible(3.0);

            if (_cfg.ShowTaskbar) ToggleTaskbar(true);


            if (_cfg.WebServerEnabled)
            {
                if (src.WebServer.LiteWebServer.Instance?.Start(out string err) == false)
                {
                     ShowNotification("Ошибка веб-сервера",
                         ("Не удалось запустить веб-сервер: ") + err,
                         ToolTipIcon.Error);
                }
            }

            if (_bizHelper != null)
            {
                 _ = _bizHelper.RunStartupChecksAsync();
            }

            if (_cfg.TopMost)
            {
                this.BeginInvoke(new Action(async () =>
                {
                    await Task.Delay(3000);
                    _winHelper.RefreshTopMost(true, forceReinsert: true);
                }));
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _cfg.Save();
            TrafficLogger.Save();
            HardwareHistoryLogger.Save();
            src.WebServer.LiteWebServer.Instance?.Stop();

            base.OnFormClosed(e);

            _ui?.Dispose();
            _bizHelper.Dispose();
        }
    }
}
