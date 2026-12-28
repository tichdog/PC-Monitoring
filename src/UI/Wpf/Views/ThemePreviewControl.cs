using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LiteMonitor.src.Core;
using LiteMonitor.src.UI.Wpf.Services;
using LiteMonitor.src.UI.Wpf.ViewModels;
using MediaColor = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using AppSettings = LiteMonitor.Settings;

namespace LiteMonitor.src.UI.Wpf.Views
{
    public sealed class ThemePreviewControl : Border
    {
        private readonly PanelSurface _surface = new();
        private readonly Border _panelBorder = new();
        private int _version;

        public ThemePreviewControl()
        {
            SetResourceReference(BackgroundProperty, "SidebarBrush");
            SetResourceReference(BorderBrushProperty, "BorderBrushLight");
            SetResourceReference(BorderThicknessProperty, "SkinCardBorderThickness");
            SetResourceReference(CornerRadiusProperty, "SkinWindowCornerRadius");
            Padding = new Thickness(10);
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            VerticalAlignment = System.Windows.VerticalAlignment.Top;
            _panelBorder.Child = _surface;
            _panelBorder.ClipToBounds = true;
            Child = _panelBorder;
        }

        public void SetTheme(Theme? theme)
        {
            if (theme == null)
            {
                _surface.SetSnapshot(null);
                return;
            }
            try
            {
                var style = PanelStyle.FromTheme(theme, 1.0);
                var groups = BuildMockData();
                bool showTitle = AppSettings.Load().ShowMainTitle;
                string title = LanguageManager.T("Title");
                double width = 240;
                var layout = PanelLayoutEngine.BuildVertical(groups, style, width, showTitle, title);
                _surface.Width = layout.Width;
                _surface.Height = layout.Height;
                _panelBorder.Width = layout.Width;
                _panelBorder.Height = layout.Height;
                _panelBorder.CornerRadius = new CornerRadius(Math.Min(style.CornerRadius, 20));
                _panelBorder.Background = SkinManager.CreatePanelBackgroundBrush(style.Background);
                _panelBorder.Clip = new RectangleGeometry(new Rect(0, 0, layout.Width, layout.Height), Math.Min(style.CornerRadius, 20), Math.Min(style.CornerRadius, 20));
                Width = layout.Width + Padding.Left + Padding.Right;
                Height = layout.Height + Padding.Top + Padding.Bottom;
                _surface.SetSnapshot(new PanelSnapshot
                {
                    IsHorizontal = false,
                    Style = style,
                    Width = layout.Width,
                    Height = layout.Height,
                    Vertical = layout,
                    ShowMainTitle = layout.ShowMainTitle,
                    MainTitle = title,
                    Version = ++_version
                });
            }
            catch
            {
                _surface.SetSnapshot(null);
            }
        }

        private static List<GroupLayoutInfo> BuildMockData()
        {
            MetricItem Item(string key, float value, string labelKey)
            {
                return new MetricItem
                {
                    Key = key,
                    Value = value,
                    DisplayValue = value,
                    Label = LanguageManager.T(labelKey)
                };
            }

            GroupLayoutInfo Group(string key, string labelKey, params MetricItem[] items)
            {
                return new GroupLayoutInfo(key, new List<MetricItem>(items)) { Label = LanguageManager.T(labelKey) };
            }

            return new List<GroupLayoutInfo>
            {
                Group("CPU", "Groups.CPU", Item("CPU.Load", 23, "Items.CPU.Load"), Item("CPU.Temp", 65, "Items.CPU.Temp")),
                Group("GPU", "Groups.GPU", Item("GPU.Load", 90, "Items.GPU.Load"), Item("GPU.Temp", 65, "Items.GPU.Temp"), Item("GPU.VRAM", 41, "Items.GPU.VRAM")),
                Group("MEM", "Groups.HOST", Item("MEM.Load", 68, "Items.MEM.Load")),
                Group("DISK", "Groups.DISK", Item("DISK.Read", 1024 * 500, "Items.DISK.Read"), Item("DISK.Write", 1024 * 3320, "Items.DISK.Write")),
                Group("NET", "Groups.NET", Item("NET.Up", 1024 * 80, "Items.NET.Up"), Item("NET.Down", 1024 * 38000, "Items.NET.Down"))
            };
        }
    }
}
