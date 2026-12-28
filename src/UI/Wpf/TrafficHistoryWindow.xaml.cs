using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;
using PCMonitoring.src.UI.Wpf.ViewModels;

namespace PCMonitoring
{
    public partial class TrafficHistoryWindow : Window
    {
        private readonly TrafficHistoryViewModel _vm;
        private string _sortColumn = "";
        private bool _sortAscending = true;

        public TrafficHistoryWindow(Settings cfg)
        {
            InitializeComponent();
            WindowThemeHelper.ApplyDarkTitleBar(this);
            _vm = new TrafficHistoryViewModel(cfg);
            DataContext = _vm;
            Closed += (_, __) => _vm.Dispose();
        }

        private void Grid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            e.Handled = true;
            string col = e.Column.SortMemberPath ?? "";
            if (col == _sortColumn) _sortAscending = !_sortAscending;
            else { _sortColumn = col; _sortAscending = true; }

            IEnumerable<TrafficRow> query = _vm.Rows;
            query = col switch
            {
                "Upload" => _sortAscending ? query.OrderBy(r => r.Upload) : query.OrderByDescending(r => r.Upload),
                "Download" => _sortAscending ? query.OrderBy(r => r.Download) : query.OrderByDescending(r => r.Download),
                "Total" => _sortAscending ? query.OrderBy(r => r.Total) : query.OrderByDescending(r => r.Total),
                _ => _sortAscending ? query.OrderBy(r => r.DateText) : query.OrderByDescending(r => r.DateText)
            };

            var list = query.ToList();
            _vm.Rows.Clear();
            foreach (var r in list) _vm.Rows.Add(r);
            e.Column.SortDirection = _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending;
        }
    }
}
