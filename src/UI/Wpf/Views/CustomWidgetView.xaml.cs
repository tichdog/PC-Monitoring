using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PCMonitoring.src.UI.Wpf.ViewModels;

namespace PCMonitoring.src.UI.Wpf.Views
{
    /// <summary>
    /// Visual for one custom monitor element. Handles select/drag/resize interactions in edit mode.
    /// </summary>
    public partial class CustomWidgetView : UserControl
    {
        private CustomWidgetViewModel? _vm;
        private bool _dragging;
        private Point _dragStart;
        private double _startX;
        private double _startY;
        private double _resizeStartWidth;
        private double _resizeStartHeight;
        private double _resizeDeltaX;
        private double _resizeDeltaY;

        public CustomWidgetView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            PreviewMouseLeftButtonDown += OnPreviewMouseDown;
            PreviewMouseMove += OnPreviewMouseMove;
            PreviewMouseLeftButtonUp += OnPreviewMouseUp;
            LostMouseCapture += OnLostMouseCapture;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_vm != null) _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm = DataContext as CustomWidgetViewModel;
            if (_vm != null) _vm.PropertyChanged += OnVmPropertyChanged;
            UpdateCursor();
        }

        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CustomWidgetViewModel.IsEditing))
                UpdateCursor();
        }

        private void UpdateCursor()
        {
            Cursor = _vm?.IsEditing == true ? Cursors.SizeAll : Cursors.Arrow;
        }

        private static Thumb? FindThumb(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is Thumb thumb) return thumb;
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return null;
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_vm == null || !_vm.IsEditing) return;
            if (FindThumb(e.OriginalSource as DependencyObject) != null) return;
            if (Window.GetWindow(this) is not CustomMonitorWindow window) return;

            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (shift)
            {
                window.ToggleWidgetSelectionFromView(_vm);
                e.Handled = true;
                return;
            }

            window.SelectWidgetFromView(_vm);
            window.BeginWidgetDragFromView(_vm);
            _dragging = true;
            _dragStart = e.GetPosition(window.WidgetCanvas);
            _startX = _vm.X;
            _startY = _vm.Y;
            CaptureMouse();
            e.Handled = true;
        }

        private void OnPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging || _vm == null) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishDrag();
                return;
            }
            if (Window.GetWindow(this) is not CustomMonitorWindow window) return;

            var pos = e.GetPosition(window.WidgetCanvas);
            _vm.MoveSelectionTo(_startX + (pos.X - _dragStart.X), _startY + (pos.Y - _dragStart.Y));
        }

        private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragging) FinishDrag();
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_dragging) FinishDrag(releaseCapture: false);
        }

        private void FinishDrag(bool releaseCapture = true)
        {
            if (!_dragging) return;
            _dragging = false;
            if (releaseCapture && IsMouseCaptured) ReleaseMouseCapture();
            _vm?.EndSelectionDrag();
            if (Window.GetWindow(this) is CustomMonitorWindow window) window.CommitWidgetEdit();
        }

        private void ResizeThumb_DragStarted(object sender, DragStartedEventArgs e)
        {
            if (_vm == null) return;
            _resizeStartWidth = _vm.Width;
            _resizeStartHeight = _vm.Height;
            _resizeDeltaX = 0;
            _resizeDeltaY = 0;
        }

        private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (_vm == null) return;
            _resizeDeltaX += e.HorizontalChange;
            _resizeDeltaY += e.VerticalChange;
            _vm.ResizeTo(_resizeStartWidth + _resizeDeltaX, _resizeStartHeight + _resizeDeltaY);
        }

        private void ResizeThumb_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            if (Window.GetWindow(this) is CustomMonitorWindow window) window.CommitWidgetEdit();
        }
    }
}
