using System.Windows;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;

namespace PCMonitoring
{
    public partial class SettingsWindow : Window
    {
        private readonly SettingsViewModel _vm;

        public SettingsWindow(SettingsViewModel vm)
        {
            _vm = vm;
            DataContext = vm;
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);
            vm.RequestClose += OnRequestClose;
        }

        public void SelectPage(string key) => _vm.SelectPage(key);

        private void OnRequestClose(bool ok)
        {
            try
            {
                DialogResult = ok;
            }
            catch
            {
                Close();
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => _vm.ApplyAndClose();
        private void Cancel_Click(object sender, RoutedEventArgs e) => _vm.CancelAndClose();
        private void Apply_Click(object sender, RoutedEventArgs e) => _vm.ApplySettings();
        private void Reset_Click(object sender, RoutedEventArgs e) => _vm.ResetAll();
    }
}
