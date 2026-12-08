using System.Windows;
using BasmagyPro.Desktop.ViewModels;

namespace BasmagyPro.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closed += (_, _) => (DataContext as IDisposable)?.Dispose();
    }
}
