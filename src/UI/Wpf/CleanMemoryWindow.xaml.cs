using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices;
using LiteMonitor.src.UI.Wpf.Services;

namespace LiteMonitor
{
    public partial class CleanMemoryWindow : Window
    {
        public CleanMemoryWindow()
        {
            InitializeComponent();
            var theme = ThemeManager.Current;
            RootBorder.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.Background));
            TitleText.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.TextGroup));
            PercentText.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.ValueSafe));
            Track.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarBackground));
            Fill.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarLow));
            TitleText.Text = LanguageManager.T("Menu.CleanMemory") + "...";
            Opacity = Math.Clamp(Settings.Load().Opacity, 0.1, 1.0);
            Track.SizeChanged += (_, __) => UpdateBar(_progress);
        }

        private int _progress;

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            try { DragMove(); } catch { }
        }

        private void UpdateProgress(int val)
        {
            _progress = Math.Clamp(val, 0, 100);
            PercentText.Text = _progress + "%";
            UpdateBar(_progress);
        }

        private void UpdateBar(int val)
        {
            double w = Track.ActualWidth > 0 ? Track.ActualWidth : 220;
            Fill.Width = Math.Max(0, w * val / 100.0);
        }

        public async Task RunAsync()
        {
            Show();
            try
            {
                await Task.Run(() =>
                {
                    HardwareMonitor.Instance?.CleanMemory(progress =>
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try { UpdateProgress(progress); } catch { }
                        }));
                    });
                });
                UpdateProgress(100);
                PercentText.Text = "OK";
                TitleText.Text = LanguageManager.T("Menu.CleanMemorySuccess");
                await Task.Delay(800);
            }
            finally
            {
                Close();
            }
        }
    }
}
