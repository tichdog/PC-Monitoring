using System;
using System.IO;
using System.Text;
using System.Windows;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.ViewModels;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace LiteMonitor
{
    public partial class HardwareTrendWindow : Window
    {
        private readonly HardwareTrendViewModel _vm;

        public HardwareTrendWindow(Settings cfg)
        {
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);
            _vm = new HardwareTrendViewModel(cfg);
            DataContext = _vm;
            Closed += (_, __) => _vm.Dispose();
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = LanguageManager.T("Trend.ExportTitle"),
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"HardwareTrend_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            File.WriteAllText(dialog.FileName, _vm.BuildCsv(), new UTF8Encoding(true));
        }
    }
}
