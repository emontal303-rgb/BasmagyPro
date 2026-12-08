using System.Windows;
using System.Windows.Controls;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.ViewModels;

namespace BasmagyPro.Desktop.Views;

public partial class AttendanceView : UserControl
{
    private AttendanceViewModel? _subscribedVm;

    public AttendanceView()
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
        _subscribedVm = DataContext as AttendanceViewModel;
        if (_subscribedVm != null)
            _subscribedVm.RecordsUpdated += OnRecordsUpdated;
    }

    private void Unsubscribe()
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.RecordsUpdated -= OnRecordsUpdated;
            _subscribedVm = null;
        }
    }

    private void OnRecordsUpdated() => DataGridHelper.ForceRefreshLayout(RecordsGrid);
}
