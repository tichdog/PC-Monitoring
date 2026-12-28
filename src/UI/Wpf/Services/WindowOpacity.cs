using System;
using System.Windows;
using PCMonitoring.src.UI.Wpf.Views;

namespace PCMonitoring.src.UI.Wpf.Services
{
    /// <summary>
    /// Applies the global opacity setting to all application windows except the Settings window
    /// and windows that manage their own transparency (main panel fade, taskbar host, color picker).
    /// </summary>
    public static class WindowOpacity
    {
        public static readonly double[] Presets = { 1.0, 0.95, 0.9, 0.85, 0.8, 0.75, 0.7, 0.6, 0.5, 0.4, 0.3 };

        private static bool _registered;

        public static double Normalize(double value) => Math.Clamp(value, 0.1, 1.0);

        public static bool ShouldApply(Window? window)
        {
            if (window == null) return false;
            // Settings stays readable/opaque. MainWindow handles its own fade/opacity in ApplyWindowState,
            // TaskbarWindow uses Win32 layered transparency, ScreenColorPickerWindow is an invisible overlay.
            if (window is SettingsWindow || window is MainWindow || window is TaskbarWindow || window is ScreenColorPickerWindow)
                return false;
            return true;
        }

        public static void Apply(Window? window, double opacity)
        {
            if (!ShouldApply(window)) return;
            window!.Opacity = Normalize(opacity);
        }

        public static void ApplyToOpenWindows(double opacity)
        {
            var app = Application.Current;
            if (app == null) return;
            var windows = app.Windows;
            if (windows == null) return;
            double value = Normalize(opacity);
            foreach (Window window in windows)
            {
                if (ShouldApply(window)) window.Opacity = value;
            }
        }

        /// <summary>Registers a class handler so every newly loaded window receives the opacity setting.</summary>
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        }

        private static void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is Window window && ShouldApply(window))
            {
                double opacity = 0.85;
                try { opacity = Settings.Load().Opacity; }
                catch { }
                window.Opacity = Normalize(opacity);
            }
        }
    }
}
