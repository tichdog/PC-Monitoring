using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;

namespace PCMonitoring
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
