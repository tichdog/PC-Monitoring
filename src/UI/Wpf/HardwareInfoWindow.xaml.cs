using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;
using Clipboard = System.Windows.Clipboard;

namespace PCMonitoring
{
    public partial class HardwareInfoWindow : Window
    {
        private readonly HardwareInfoViewModel _vm;

        public HardwareInfoWindow()
        {
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);
            _vm = new HardwareInfoViewModel();
            DataContext = _vm;
            SearchBox.TextChanged += (_, __) =>
            {
                SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            Closed += (_, __) => _vm.Dispose();
        }

        private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            _vm.SelectedNode = e.NewValue as HardwareInfoNode;
        }

        private void Tree_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
            if (item != null)
            {
                item.IsSelected = true;
            }
        }

        private void Tree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var node = _vm.SelectedNode;
            bool isSensor = node?.Tag is ISensor;
            if (Tree.ContextMenu is ContextMenu cm && cm.Items.Count > 2)
            {
                if (cm.Items[1] is MenuItem idItem) idItem.Visibility = isSensor ? Visibility.Visible : Visibility.Collapsed;
                if (cm.Items[2] is MenuItem valItem) valItem.Visibility = isSensor ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T t) return t;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void CopyName_Click(object sender, RoutedEventArgs e)
        {
            var node = _vm.SelectedNode;
            if (node == null) return;
            string text = node.Tag switch
            {
                IHardware hw => HardwareInfoNode.SanitizeHardwareName(hw.Name),
                ISensor s => s.Name ?? "",
                SensorType st => st.ToString(),
                _ => node.Text
            };
            try { Clipboard.SetText(text); } catch { }
        }

        private void CopyId_Click(object sender, RoutedEventArgs e)
        {
            if (_vm.SelectedNode?.Tag is ISensor s)
            {
                try { Clipboard.SetText(s.Identifier.ToString()); } catch { }
            }
        }

        private void CopyValue_Click(object sender, RoutedEventArgs e)
        {
            if (_vm.SelectedNode?.Tag is ISensor s)
            {
                try { Clipboard.SetText(s.Value?.ToString() ?? ""); } catch { }
            }
        }

        private void ExpandAll_Click(object sender, RoutedEventArgs e) => _vm.ExpandAll();
        private void CollapseAll_Click(object sender, RoutedEventArgs e) => _vm.CollapseAll();
    }
}
