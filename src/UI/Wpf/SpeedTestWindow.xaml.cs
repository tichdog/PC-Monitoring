using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.ViewModels;

namespace LiteMonitor
{
    public partial class SpeedTestWindow : Window
    {
        private readonly SpeedTestViewModel _vm;

        public SpeedTestWindow()
        {
            InitializeComponent();
            var cfg = Settings.Load();
            _vm = new SpeedTestViewModel(cfg);
            DataContext = _vm;

            var theme = ThemeManager.Current;
            RootBorder.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.Background));
            TitleText.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.TextTitle));
            LocalSpeedText.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.ValueSafe));
            SpeedLineText.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.TextGroup));
            Bar.Background = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarBackground));
            Bar.Foreground = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarLow));
            Bar.BorderBrush = ThemeWpf.GetBrush(ThemeManager.ParseColor(theme.Color.BarLow));
            RootBorder.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(40, 128, 128, 128));
            RootBorder.BorderThickness = new Thickness(1);
            Opacity = Math.Clamp(cfg.Opacity, 0.1, 1.0);

            Loaded += (_, __) => _vm.Start();
            Closed += (_, __) => _vm.Dispose();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is System.Windows.Controls.Button) return;
            try { DragMove(); } catch { }
        }

        private void Retry_Click(object sender, RoutedEventArgs e) => _vm.Start();
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
