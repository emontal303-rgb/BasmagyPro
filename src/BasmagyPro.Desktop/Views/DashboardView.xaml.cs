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
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Unsubscribe();
        if (IsLoaded)
            Subscribe();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => Subscribe();

    private void OnUnloaded(object sender, RoutedEventArgs e) => Unsubscribe();

    private void Subscribe()
    {
        Unsubscribe();
        _subscribedVm = DataContext as DashboardViewModel;
        if (_subscribedVm != null)
            _subscribedVm.BatchUpdated += OnBatchUpdated;
    }

    private void Unsubscribe()
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.BatchUpdated -= OnBatchUpdated;
            _subscribedVm = null;
        }
    }

    private void OnBatchUpdated() => DataGridHelper.ForceRefreshLayout(AttendanceGrid);
}
