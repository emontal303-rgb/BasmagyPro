using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Desktop.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;

    private int _totalEmployees;
    public int TotalEmployees
    {
        get => _totalEmployees;
        private set => SetProperty(ref _totalEmployees, value);
    }

    private int _totalPunches;
    public int TotalPunches
    {
        get => _totalPunches;
        private set => SetProperty(ref _totalPunches, value);
    }

    private int _pulledDaysCount;
    public int PulledDaysCount
    {
        get => _pulledDaysCount;
        private set => SetProperty(ref _pulledDaysCount, value);
    }

    private string _pulledFromText = "لا توجد بيانات مسحوبة";
    public string PulledFromText
    {
        get => _pulledFromText;
        private set => SetProperty(ref _pulledFromText, value);
    }

    private string _pulledToText = string.Empty;
    public string PulledToText
    {
        get => _pulledToText;
        private set => SetProperty(ref _pulledToText, value);
    }

    private int _currentBatchEmployeesCount;
    public int CurrentBatchEmployeesCount
    {
        get => _currentBatchEmployeesCount;
        private set => SetProperty(ref _currentBatchEmployeesCount, value);
    }

    private int _currentBatchPunchesCount;
    public int CurrentBatchPunchesCount
    {
        get => _currentBatchPunchesCount;
        private set => SetProperty(ref _currentBatchPunchesCount, value);
    }

    private int _currentBatchDaysCount;
    public int CurrentBatchDaysCount
    {
        get => _currentBatchDaysCount;
        private set => SetProperty(ref _currentBatchDaysCount, value);
    }

    private string _currentBatchRangeText = "لا يوجد ملف مسحوب معروض";
    public string CurrentBatchRangeText
    {
        get => _currentBatchRangeText;
        private set => SetProperty(ref _currentBatchRangeText, value);
    }

    public ObservableCollection<DailyAttendance> CurrentBatchAttendance { get; } = new();
    public ICollectionView GroupedBatchAttendance { get; }

    private DailyAttendance? _selectedAttendance;
    public DailyAttendance? SelectedAttendance
    {
        get => _selectedAttendance;
        set => SetProperty(ref _selectedAttendance, value);
    }

    private string _batchSummaryText = "اضغط على \"سحب الملف من الفلاشة\" لعرض أسماء الموظفين ومواعيد الحضور والانصراف.";
    public string BatchSummaryText
    {
        get => _batchSummaryText;
        set => SetProperty(ref _batchSummaryText, value);
    }

    private bool _isUsbReady;
    public bool IsUsbReady
    {
        get => _isUsbReady;
        set => SetProperty(ref _isUsbReady, value);
    }

    public ICommand ImportUsbCommand { get; }
    public ICommand AutoImportUsbCommand { get; }
    public ICommand ClearDashboardCommand { get; }
    public ICommand ConfigureSelectedEmployeeCommand { get; }
    public ICommand GoToEmployeesCommand { get; }
    public ICommand GoToAttendanceCommand { get; }

    public event Action? BatchUpdated;

    public DashboardViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        ICommand importUsbCommand,
        ICommand autoImportUsbCommand,
        ICommand goToEmployeesCommand,
        ICommand goToAttendanceCommand,
        Action<int> openEmployeeSettings)
    {
        _dbFactory = dbFactory;
        ImportUsbCommand = importUsbCommand;
        AutoImportUsbCommand = autoImportUsbCommand;
        GoToEmployeesCommand = goToEmployeesCommand;
        GoToAttendanceCommand = goToAttendanceCommand;
        GroupedBatchAttendance = CollectionViewSource.GetDefaultView(CurrentBatchAttendance);
        GroupedBatchAttendance.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DailyAttendance.WorkDate)));
        ClearDashboardCommand = new RelayCommand(_ => ConfirmAndClearView(), _ => CurrentBatchAttendance.Count > 0);
        ConfigureSelectedEmployeeCommand = new RelayCommand(
            _ =>
            {
                if (SelectedAttendance != null)
                    openEmployeeSettings(SelectedAttendance.EmployeeId);
            },
            _ => SelectedAttendance != null);

        RefreshCounts();
    }

    public void RefreshCounts()
    {
        using var db = _dbFactory.CreateDbContext();
        TotalEmployees = db.Employees.AsNoTracking().Count(e => e.IsActive);
        TotalPunches = db.RawPunchLogs.AsNoTracking().Count();

        var distinctDates = db.DailyAttendances
            .AsNoTracking()
            .Select(a => a.WorkDate)
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (distinctDates.Count == 0 && TotalPunches > 0)
        {
            distinctDates = db.RawPunchLogs
                .AsNoTracking()
                .Select(p => DateOnly.FromDateTime(p.Timestamp))
                .Distinct()
                .OrderBy(d => d)
                .ToList();
        }

        PulledDaysCount = distinctDates.Count;
        if (distinctDates.Count > 0)
        {
            var minD = distinctDates[0];
            var maxD = distinctDates[^1];
            PulledFromText = $"من: {minD:yyyy-MM-dd} ({GetArabicDay(minD.DayOfWeek)})";
            PulledToText = $"إلى: {maxD:yyyy-MM-dd} ({GetArabicDay(maxD.DayOfWeek)})";
        }
        else
        {
            PulledFromText = "لا توجد بيانات مسحوبة";
            PulledToText = string.Empty;
        }
    }

    private static string GetArabicDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Saturday => "السبت",
        DayOfWeek.Sunday => "الأحد",
        DayOfWeek.Monday => "الاثنين",
        DayOfWeek.Tuesday => "الثلاثاء",
        DayOfWeek.Wednesday => "الأربعاء",
        DayOfWeek.Thursday => "الخميس",
        DayOfWeek.Friday => "الجمعة",
        _ => ""
    };

    public void ShowBatchAttendance(DateOnly fromDate, DateOnly toDate, IEnumerable<int> deviceUserIds)
    {
        var idSet = deviceUserIds.ToHashSet();
        CurrentBatchAttendance.Clear();

        List<DailyAttendance> rows;
        using (var db = _dbFactory.CreateDbContext())
        {
            rows = db.DailyAttendances
                .Include(a => a.Employee)
                .AsNoTracking()
                .Where(a => a.WorkDate >= fromDate && a.WorkDate <= toDate && a.Employee != null && idSet.Contains(a.Employee.DeviceUserId))
                .OrderBy(a => a.WorkDate)
                .ThenBy(a => a.Employee!.DeviceUserId)
                .ToList();
        }

        foreach (var r in rows)
            CurrentBatchAttendance.Add(r);

        GroupedBatchAttendance.Refresh();
        BatchSummaryText = $"عرض نتائج الملف المسحوب ({fromDate:yyyy-MM-dd} إلى {toDate:yyyy-MM-dd}) — {rows.Count} سجل";
        UpdateCurrentBatchStats();
        RefreshCounts();
        BatchUpdated?.Invoke();
    }

    private void UpdateCurrentBatchStats()
    {
        if (CurrentBatchAttendance.Count == 0)
        {
            CurrentBatchEmployeesCount = 0;
            CurrentBatchPunchesCount = 0;
            CurrentBatchDaysCount = 0;
            CurrentBatchRangeText = "لا يوجد سحب معروض";
            return;
        }

        CurrentBatchEmployeesCount = CurrentBatchAttendance.Select(a => a.EmployeeId).Distinct().Count();
        CurrentBatchPunchesCount = CurrentBatchAttendance.Sum(a => a.TotalPunchesCount);
        var dates = CurrentBatchAttendance.Select(a => a.WorkDate).Distinct().OrderBy(d => d).ToList();
        CurrentBatchDaysCount = dates.Count;
        if (dates.Count > 0)
        {
            var d1 = dates[0];
            var d2 = dates[^1];
            CurrentBatchRangeText = $"{d1:MM-dd} ({GetArabicDay(d1.DayOfWeek)}) ← {d2:MM-dd} ({GetArabicDay(d2.DayOfWeek)})";
        }
    }

    public void ConfirmAndClearView()
    {
        if (CurrentBatchAttendance.Count == 0) return;
        if (!AppDialog.Confirm("هل أنت متأكد من تفريغ جدول لوحة التحكم؟\nستبقى جميع السجلات محفوظة في قاعدة البيانات ولن يتم حذفها.", "تأكيد تفريغ لوحة التحكم"))
            return;
        ClearView();
    }

    public void ClearView()
    {
        CurrentBatchAttendance.Clear();
        SelectedAttendance = null;
        BatchSummaryText = "تم تفريغ لوحة التحكم. السجلات محفوظة في قاعدة البيانات ويمكنك سحب ملف جديد.";
        UpdateCurrentBatchStats();
        RefreshCounts();
    }
}
