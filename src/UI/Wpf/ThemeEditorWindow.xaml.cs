using System.Windows;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;

namespace PCMonitoring
{
    public partial class ThemeEditorWindow : Window
    {
        private readonly ThemeEditorViewModel _vm;

        public ThemeEditorWindow()
        {
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);
            _vm = new ThemeEditorViewModel();
            DataContext = _vm;
            _vm.ThemeChanged += () => Preview.SetTheme(_vm.Current);
            Preview.SetTheme(_vm.Current);
            Closed += (_, __) =>
            {
                try { SkinManager.Apply(ThemeManager.Current); } catch { }
            };
        }

        private void New_Click(object sender, RoutedEventArgs e) => _vm.NewTheme();
        private void Rename_Click(object sender, RoutedEventArgs e) => _vm.RenameTheme();
        private void Copy_Click(object sender, RoutedEventArgs e) => _vm.CopyTheme();
        private void Delete_Click(object sender, RoutedEventArgs e) => _vm.DeleteTheme();
        private void Save_Click(object sender, RoutedEventArgs e) => _vm.SaveTheme();
    }
}
