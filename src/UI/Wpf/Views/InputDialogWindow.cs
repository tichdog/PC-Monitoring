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
            Width = 440;
            Height = 200;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = Application.Current?.TryFindResource("AppFontFamily") as FontFamily
                         ?? new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            FontSize = 13;
            ApplyThemeSurface();

            var root = new Grid { Margin = new Thickness(24, 22, 24, 22) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _tb = new TextBox
            {
                Text = defaultText,
                VerticalAlignment = VAlign.Center,
                Height = 36
            };
            root.Children.Add(_tb);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HAlign.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new Button { Content = "OK", MinWidth = 88, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "×", MinWidth = 88, IsCancel = true };
            ApplyButtonStyle(ok, "PrimaryButton");
            ApplyButtonStyle(cancel, "ModernButton");
            ok.Click += (_, __) => { _accepted = true; Close(); };
            cancel.Click += (_, __) => Close();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 1);
            root.Children.Add(buttons);
            Content = root;
            Loaded += (_, __) => { _tb.Focus(); _tb.SelectAll(); };
        }

        private void ApplyThemeSurface()
        {
            var bg = Application.Current?.TryFindResource("AppBackgroundBrush") as Brush
                     ?? new SolidColorBrush(Color.FromRgb(11, 15, 20));
            var fg = Application.Current?.TryFindResource("TextMainBrush") as Brush
                     ?? new SolidColorBrush(Color.FromRgb(230, 237, 247));
            Background = bg;
            Foreground = fg;
            UseLayoutRounding = true;
            WindowThemeHelper.ApplyDarkTitleBar(this);
        }

        private static void ApplyButtonStyle(Button button, string styleKey)
        {
            if (Application.Current?.TryFindResource(styleKey) is Style style)
                button.Style = style;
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
            Width = 380;
            Height = 240;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = Application.Current?.TryFindResource("AppFontFamily") as FontFamily
                         ?? new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            FontSize = 13;

            var bg = Application.Current?.TryFindResource("AppBackgroundBrush") as Brush
                     ?? new SolidColorBrush(Color.FromRgb(11, 15, 20));
            var fg = Application.Current?.TryFindResource("TextMainBrush") as Brush
                     ?? new SolidColorBrush(Color.FromRgb(230, 237, 247));
            var borderBrush = Application.Current?.TryFindResource("BorderBrushLight") as Brush
                              ?? new SolidColorBrush(Color.FromRgb(37, 49, 66));
            Background = bg;
            Foreground = fg;
            UseLayoutRounding = true;
            WindowThemeHelper.ApplyDarkTitleBar(this);

            var root = new Grid { Margin = new Thickness(22, 20, 22, 20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _swatch = new Border
            {
                Height = 64,
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 0, 14),
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1)
            };
            root.Children.Add(_swatch);
            _hex = new TextBox { Text = initialHex, Height = 36, Margin = new Thickness(0, 0, 0, 4) };
            Grid.SetRow(_hex, 1);
            root.Children.Add(_hex);
            _hex.TextChanged += (_, __) => UpdateSwatch();
            UpdateSwatch();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HAlign.Right, VerticalAlignment = VAlign.Bottom };
            var ok = new Button { Content = "OK", MinWidth = 88, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "×", MinWidth = 88, IsCancel = true };
            if (Application.Current?.TryFindResource("PrimaryButton") is Style okStyle) ok.Style = okStyle;
            if (Application.Current?.TryFindResource("ModernButton") is Style cancelStyle) cancel.Style = cancelStyle;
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
