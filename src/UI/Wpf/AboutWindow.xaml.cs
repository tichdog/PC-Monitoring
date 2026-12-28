using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using MediaColor = System.Windows.Media.Color;

namespace LiteMonitor
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            var theme = ThemeManager.Current;
            var bg = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.Background));
            var text = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.TextPrimary));
            var title = ThemeWpf.ToMedia(ThemeManager.ParseColor(theme.Color.TextTitle));
            Background = ThemeWpf.GetBrush(bg);
            RootGrid.Background = ThemeWpf.GetBrush(bg);
            DescText.Foreground = ThemeWpf.GetBrush(text);
            VersionText.Foreground = ThemeWpf.GetBrush(text);
            TitleText.Foreground = ThemeWpf.GetBrush(title);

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

        private void Website_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/tichdog/LiteMonitorRu");
        private void Issues_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/tichdog/LiteMonitorRu/issues");
        private void Ok_Click(object sender, RoutedEventArgs e) { DialogResult = true; Close(); }
    }
}
