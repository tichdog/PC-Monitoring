using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);

            string version = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "1.0.0";
            int plus = version.IndexOf('+');
            if (plus > 0) version = version[..plus];
            VersionText.Text = "Version " + version;
            DescText.Text = LanguageManager.T("About.Description");
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void Website_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/tichdog/PC-Monitoring");
        private void Issues_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/tichdog/PC-Monitoring/issues");
        private void Ok_Click(object sender, RoutedEventArgs e) { DialogResult = true; Close(); }
    }
}
