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
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_subscribedVm != null)
            _subscribedVm.RecordsUpdated -= OnRecordsUpdated;

        _subscribedVm = DataContext as AttendanceViewModel;
        if (_subscribedVm != null)
            _subscribedVm.RecordsUpdated += OnRecordsUpdated;
    }

    private void OnRecordsUpdated() => DataGridHelper.ForceRefreshLayout(RecordsGrid);
}
