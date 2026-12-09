using System.ComponentModel;
using System.Windows;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.ViewModels;

namespace BasmagyPro.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closing += OnMainWindowClosing;
        Closed += (_, _) => (DataContext as IDisposable)?.Dispose();
    }

    private void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!AppDialog.Confirm("هل أنت متأكد من إغلاق برنامج Basmagy Pro؟", "تأكيد إغلاق البرنامج"))
            e.Cancel = true;
    }
}
