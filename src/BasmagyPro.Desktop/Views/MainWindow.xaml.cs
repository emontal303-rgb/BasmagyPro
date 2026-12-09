using System.ComponentModel;
using System.Windows;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.ViewModels;

namespace BasmagyPro.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _startupReminderShown;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += OnMainWindowLoaded;
        Closing += OnMainWindowClosing;
        Closed += (_, _) => (DataContext as IDisposable)?.Dispose();
    }

    private void OnMainWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_startupReminderShown || DateTime.Today.DayOfWeek != DayOfWeek.Thursday)
            return;

        _startupReminderShown = true;
        var pending = _viewModel.CheckPendingWeeklyPayroll();
        if (pending.ShouldRemind)
        {
            AppDialog.ShowWarning(
                $"اليوم هو الخميس — موعد صرف الرواتب الأسبوعية ({pending.WeekFrom:yyyy-MM-dd} إلى {pending.WeekTo:yyyy-MM-dd}).",
                "تذكير بصرف الرواتب",
                warningNote: "ملاحظة: توجد رواتب أسبوعية مستحقة لم يتم صرفها وإغلاقها بعد.");
        }
    }

    private void OnMainWindowClosing(object? sender, CancelEventArgs e)
    {
        string? warningNote = null;
        if (DateTime.Today.DayOfWeek == DayOfWeek.Thursday)
        {
            var pending = _viewModel.CheckPendingWeeklyPayroll();
            if (pending.ShouldRemind)
                warningNote = "ملاحظة: توجد رواتب أسبوعية مستحقة لم يتم صرفها وإغلاقها بعد.";
        }

        if (!AppDialog.Confirm("هل أنت متأكد من إغلاق برنامج Basmagy Pro؟", "تأكيد إغلاق البرنامج", warningNote: warningNote))
            e.Cancel = true;
    }
}
