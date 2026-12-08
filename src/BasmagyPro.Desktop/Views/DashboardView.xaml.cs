using System.Windows;
using System.Windows.Controls;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.ViewModels;

namespace BasmagyPro.Desktop.Views;

public partial class DashboardView : UserControl
{
    private DashboardViewModel? _subscribedVm;

    public DashboardView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_subscribedVm != null)
            _subscribedVm.BatchUpdated -= OnBatchUpdated;

        _subscribedVm = DataContext as DashboardViewModel;
        if (_subscribedVm != null)
            _subscribedVm.BatchUpdated += OnBatchUpdated;
    }

    private void OnBatchUpdated() => DataGridHelper.ForceRefreshLayout(AttendanceGrid);
}
