using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LiteMonitor.src.UI.Wpf.Services;
using TextBox = System.Windows.Controls.TextBox;
using Button = System.Windows.Controls.Button;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using HAlign = System.Windows.HorizontalAlignment;
using VAlign = System.Windows.VerticalAlignment;

namespace LiteMonitor.src.UI.Wpf.Views
{
    public sealed class InputDialogWindow : Window
    {
        private readonly TextBox _tb;
        private bool _accepted;

        public InputDialogWindow(string title, string defaultText)
        {
            Title = title;
            Width = 420;
            Height = 170;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 12;

            var root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _tb = new TextBox { Text = defaultText, VerticalAlignment = VAlign.Top, Padding = new Thickness(4) };
            root.Children.Add(_tb);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HAlign.Right };
            var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "×", Width = 80, IsCancel = true };
            ok.Click += (_, __) => { _accepted = true; Close(); };
            cancel.Click += (_, __) => Close();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 1);
            root.Children.Add(buttons);
            Content = root;
            Loaded += (_, __) => { _tb.Focus(); _tb.SelectAll(); };
        }

        public static string? Show(string title, string defaultText)
        {
            var dlg = new InputDialogWindow(title, defaultText);
            dlg.ShowDialog();
            return dlg._accepted ? dlg._tb.Text : null;
        }
    }

    public sealed class ColorEditorDialog : Window
    {
        private readonly TextBox _hex;
        private readonly Border _swatch;
        private string? _result;

        public ColorEditorDialog(string initialHex)
        {
            Title = "LiteMonitor";
            Width = 360;
            Height = 200;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 12;

            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _swatch = new Border { Height = 54, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 12), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
            root.Children.Add(_swatch);
            _hex = new TextBox { Text = initialHex, Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 12) };
            Grid.SetRow(_hex, 1);
            root.Children.Add(_hex);
            _hex.TextChanged += (_, __) => UpdateSwatch();
            UpdateSwatch();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HAlign.Right, VerticalAlignment = VAlign.Bottom };
            var ok = new Button { Content = "OK", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "×", Width = 80, IsCancel = true };
            ok.Click += (_, __) => { _result = _hex.Text.Trim(); Close(); };
            cancel.Click += (_, __) => Close();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);
            Content = root;
        }

        private void UpdateSwatch()
        {
            try
            {
                var c = ThemeWpf.FromHex(_hex.Text.Trim());
                _swatch.Background = new SolidColorBrush(c);
            }
            catch
            {
                _swatch.Background = Brushes.Transparent;
            }
        }

        public static string? Edit(string initialHex)
        {
            var dlg = new ColorEditorDialog(initialHex);
            dlg.ShowDialog();
            return dlg._result;
        }
    }
}
