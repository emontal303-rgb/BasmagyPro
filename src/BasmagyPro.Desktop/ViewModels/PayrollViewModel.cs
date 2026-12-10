using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BasmagyPro.Application.DTOs;
using BasmagyPro.Application.Services;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.Views;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Export;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace BasmagyPro.Desktop.ViewModels;

public class PayrollPeriodOption
{
    public string Label { get; set; } = string.Empty;
    public SalaryPeriod? Period { get; set; }
}

public class PayrollArchiveBatchDisplay
{
    public PayrollArchiveBatch Batch { get; init; } = null!;
    public int Id => Batch.Id;
    public string PeriodTitle => Batch.PeriodTitle;
    public string DateRangeLabel => $"{Batch.FromDate:yyyy-MM-dd} ← {Batch.ToDate:yyyy-MM-dd}";
    public string CycleLabel => Batch.SalaryPeriodFilter switch
    {
        SalaryPeriod.Weekly => "أسبوعي",
        SalaryPeriod.Monthly => "شهري",
        _ => "جميع الموظفين"
    };
    public DateTime ClosedAt => Batch.ClosedAt;
    public string ClosedBy => Batch.ClosedBy;
    public int EmployeesCount => Batch.EmployeesCount;
    public decimal TotalNetPayroll => Batch.TotalNetPayroll;
    public decimal TotalDeductions => Batch.TotalDeductions;
    public decimal TotalOvertime => Batch.TotalOvertime;
}

public class PayrollViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly PayrollEngine _payrollEngine;
    private readonly ExcelReportService _excelService;
    private readonly PdfReportService _pdfService;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly Action<DateTime, DateTime>? _calculateAttendanceForRange;
    private readonly Action? _onPayrollDisbursed;

    public ObservableCollection<PayrollSummaryDto> PayrollRows { get; } = new();
    public ObservableCollection<PayrollArchiveBatchDisplay> ArchiveBatches { get; } = new();
    public ObservableCollection<PayrollSummaryDto> ArchiveRows { get; } = new();

    public List<PayrollPeriodOption> PeriodOptions { get; } = new()
    {
        new PayrollPeriodOption { Label = "جميع الموظفين", Period = null },
        new PayrollPeriodOption { Label = "شهري فقط", Period = SalaryPeriod.Monthly },
        new PayrollPeriodOption { Label = "أسبوعي فقط", Period = SalaryPeriod.Weekly }
    };

    private PayrollPeriodOption _selectedPeriodOption;
    public PayrollPeriodOption SelectedPeriodOption
    {
        get => _selectedPeriodOption;
        set
        {
            if (SetProperty(ref _selectedPeriodOption, value) && value != null)
            {
                if (value.Period == SalaryPeriod.Weekly)
                {
                    var (from, to) = GetDefaultWorkWeek();
                    FromDate = from;
                    ToDate = to;
                    PeriodTitle = $"أسبوع {from:MM-dd} إلى {to:MM-dd}";
                }
                else if (value.Period == SalaryPeriod.Monthly)
                {
                    var (from, to) = DateRangeHelper.GetCurrentMonth();
                    FromDate = from;
                    ToDate = to;
                    PeriodTitle = from.ToString("yyyy-MM");
                }
            }
        }
    }

    private PayrollSummaryDto? _selectedPayrollRow;
    public PayrollSummaryDto? SelectedPayrollRow
    {
        get => _selectedPayrollRow;
        set => SetProperty(ref _selectedPayrollRow, value);
    }

    private int _selectedTabIndex;
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, value);
    }

    private string _archivedExclusionMessage = string.Empty;
    public string ArchivedExclusionMessage
    {
        get => _archivedExclusionMessage;
        set
        {
            if (SetProperty(ref _archivedExclusionMessage, value))
                OnPropertyChanged(nameof(HasArchivedExclusions));
        }
    }

    public bool HasArchivedExclusions => !string.IsNullOrEmpty(ArchivedExclusionMessage);

    private string _thursdayReminderMessage = string.Empty;
    public string ThursdayReminderMessage
    {
        get => _thursdayReminderMessage;
        set
        {
            if (SetProperty(ref _thursdayReminderMessage, value))
                OnPropertyChanged(nameof(HasThursdayReminder));
        }
    }

    public bool HasThursdayReminder => !string.IsNullOrEmpty(ThursdayReminderMessage);

    private PayrollArchiveBatchDisplay? _selectedArchiveBatch;
    public PayrollArchiveBatchDisplay? SelectedArchiveBatch
    {
        get => _selectedArchiveBatch;
        set
        {
            if (SetProperty(ref _selectedArchiveBatch, value))
            {
                LoadArchiveBatchItems();
                OnPropertyChanged(nameof(SelectedArchiveSummaryText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string SelectedArchiveSummaryText => SelectedArchiveBatch == null
        ? "اختر فترة من القائمة لعرض كشف الرواتب المصروف"
        : $"{SelectedArchiveBatch.PeriodTitle}  ({SelectedArchiveBatch.DateRangeLabel}) — {SelectedArchiveBatch.EmployeesCount} موظف — الصافي: {SelectedArchiveBatch.TotalNetPayroll:N0}";

    private DateTime _fromDate = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public DateTime FromDate { get => _fromDate; set => SetProperty(ref _fromDate, value); }

    private DateTime _toDate = DateTime.Today;
    public DateTime ToDate { get => _toDate; set => SetProperty(ref _toDate, value); }

    private string _periodTitle = DateTime.Today.ToString("yyyy-MM");
    public string PeriodTitle { get => _periodTitle; set => SetProperty(ref _periodTitle, value); }

    private decimal _totalNetPayroll;
    public decimal TotalNetPayroll { get => _totalNetPayroll; set => SetProperty(ref _totalNetPayroll, value); }

    private decimal _totalDeductions;
    public decimal TotalDeductions { get => _totalDeductions; set => SetProperty(ref _totalDeductions, value); }

    private decimal _totalOvertime;
    public decimal TotalOvertime { get => _totalOvertime; set => SetProperty(ref _totalOvertime, value); }

    public bool IsAdmin => _auth.IsAdmin;

    public ICommand CalculatePayrollCommand { get; }
    public ICommand ThisWeekCommand { get; }
    public ICommand ThisMonthCommand { get; }
    public ICommand ExportExcelCommand { get; }
    public ICommand ExportPdfCommand { get; }
    public ICommand ExportPayslipPdfCommand { get; }
    public ICommand PrintPayrollCommand { get; }
    public ICommand PrintAllDetailsCommand { get; }
    public ICommand ShowEmployeeDetailsCommand { get; }
    public ICommand CloseAndDisbursePayrollCommand { get; }
    public ICommand PrintArchiveBatchCommand { get; }
    public ICommand PrintArchiveAllDetailsCommand { get; }
    public ICommand DeleteArchiveBatchCommand { get; }
    public ICommand ExportArchivePdfCommand { get; }
    public ICommand GoToArchiveTabCommand { get; }
    public ICommand ExportArchiveExcelCommand { get; }
    public ICommand ShowArchiveEmployeeDetailsCommand { get; }

    public PayrollViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        PayrollEngine payrollEngine,
        ExcelReportService excelService,
        PdfReportService pdfService,
        AuthService auth,
        Action<string> setStatus,
        Action<DateTime, DateTime>? calculateAttendanceForRange = null,
        Action? onPayrollDisbursed = null)
    {
        _dbFactory = dbFactory;
        _payrollEngine = payrollEngine;
        _excelService = excelService;
        _pdfService = pdfService;
        _auth = auth;
        _setStatus = setStatus;
        _calculateAttendanceForRange = calculateAttendanceForRange;
        _onPayrollDisbursed = onPayrollDisbursed;

        _selectedPeriodOption = PeriodOptions[0];
        _auth.AuthStateChanged += OnAuthStateChanged;

        CalculatePayrollCommand = new RelayCommand(_ => CalculatePayroll());
        ThisWeekCommand = new RelayCommand(_ => ApplyWeekFilter());
        ThisMonthCommand = new RelayCommand(_ => ApplyMonthFilter());
        ExportExcelCommand = new RelayCommand(_ => ExportExcel(), _ => PayrollRows.Count > 0);
        ExportPdfCommand = new RelayCommand(_ => ExportPdf(), _ => PayrollRows.Count > 0);
        ExportPayslipPdfCommand = new RelayCommand(_ => ExportPayslipPdf(), _ => SelectedPayrollRow != null);
        PrintPayrollCommand = new RelayCommand(_ => PrintPayroll(), _ => PayrollRows.Count > 0);
        PrintAllDetailsCommand = new RelayCommand(_ => PrintAllDetails(), _ => PayrollRows.Count > 0);
        ShowEmployeeDetailsCommand = new RelayCommand(p => { if (p is PayrollSummaryDto row) ShowEmployeeDetails(row); });
        CloseAndDisbursePayrollCommand = new RelayCommand(_ => CloseAndDisbursePayroll(), _ => PayrollRows.Count > 0);
        PrintArchiveBatchCommand = new RelayCommand(_ => PrintArchiveBatch(), _ => SelectedArchiveBatch != null && ArchiveRows.Count > 0);
        PrintArchiveAllDetailsCommand = new RelayCommand(_ => PrintArchiveAllDetails(), _ => SelectedArchiveBatch != null && ArchiveRows.Count > 0);
        DeleteArchiveBatchCommand = new RelayCommand(p => DeleteArchiveBatch(p as PayrollArchiveBatchDisplay ?? SelectedArchiveBatch), p => (p as PayrollArchiveBatchDisplay ?? SelectedArchiveBatch) != null);
        ExportArchivePdfCommand = new RelayCommand(_ => ExportArchivePdf(), _ => SelectedArchiveBatch != null && ArchiveRows.Count > 0);
        GoToArchiveTabCommand = new RelayCommand(_ => SelectedTabIndex = 1);
        ExportArchiveExcelCommand = new RelayCommand(_ => ExportArchiveExcel(), _ => SelectedArchiveBatch != null && ArchiveRows.Count > 0);
        ShowArchiveEmployeeDetailsCommand = new RelayCommand(p => { if (p is PayrollSummaryDto row && SelectedArchiveBatch != null) ShowEmployeeDetailsForRange(row, SelectedArchiveBatch.Batch.FromDate, SelectedArchiveBatch.Batch.ToDate, SelectedArchiveBatch.PeriodTitle); });

        LoadData();
    }

    private void OnAuthStateChanged() => OnPropertyChanged(nameof(IsAdmin));

    public void Dispose()
    {
        _auth.AuthStateChanged -= OnAuthStateChanged;
    }

    private (DateTime From, DateTime To) GetDefaultWorkWeek()
    {
        using var db = _dbFactory.CreateDbContext();
        var offDay = db.Shifts.AsNoTracking().Any()
            ? db.Shifts.AsNoTracking().Select(s => s.WeeklyOffDay).First()
            : DayOfWeek.Friday;
        return DateRangeHelper.GetCurrentWorkWeek(null, offDay);
    }

    public void LoadData()
    {
        LoadArchiveBatches();
        RefreshThursdayReminder();
    }

    public void RefreshThursdayReminder()
    {
        if (DateTime.Today.DayOfWeek != DayOfWeek.Thursday)
        {
            ThursdayReminderMessage = string.Empty;
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        var (shouldRemind, pendingCount, weekFrom, weekTo) = CheckPendingWeeklyPayroll(db);
        ThursdayReminderMessage = shouldRemind
            ? $"تذكير يوم الخميس: توجد رواتب أسبوعية مستحقة لعدد ({pendingCount}) موظف عن الفترة ({weekFrom:yyyy-MM-dd} إلى {weekTo:yyyy-MM-dd}) لم تُصرف وتُغلق بعد."
            : string.Empty;
    }

    public static (bool ShouldRemind, int PendingCount, DateOnly WeekFrom, DateOnly WeekTo) CheckPendingWeeklyPayroll(BasmagyDbContext db)
    {
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        if (settings != null && !settings.EnableWeeklyPayrollReminder)
            return (false, 0, default, default);

        var offDay = db.Shifts.AsNoTracking().Any()
            ? db.Shifts.AsNoTracking().Select(s => s.WeeklyOffDay).First()
            : DayOfWeek.Friday;

        var (weekFromDt, weekToDt) = DateRangeHelper.GetCurrentWorkWeek(null, offDay);
        var weekFrom = DateOnly.FromDateTime(weekFromDt);
        var weekTo = DateOnly.FromDateTime(weekToDt);

        var weeklyEmpIds = db.Employees
            .AsNoTracking()
            .Where(e => e.IsActive && e.PayrollPolicy != null && e.PayrollPolicy.SalaryPeriod == SalaryPeriod.Weekly)
            .Select(e => e.Id)
            .ToList();

        if (weeklyEmpIds.Count == 0)
            return (false, 0, weekFrom, weekTo);

        var archivedEmpIds = db.PayrollArchiveBatches
            .AsNoTracking()
            .Where(b => b.FromDate <= weekTo && b.ToDate >= weekFrom)
            .SelectMany(b => b.Items.Select(i => i.EmployeeId))
            .Distinct()
            .ToHashSet();

        int pendingCount = weeklyEmpIds.Count(id => !archivedEmpIds.Contains(id));
        return (pendingCount > 0, pendingCount, weekFrom, weekTo);
    }

    public void RefreshIfLoaded()
    {
        if (PayrollRows.Count > 0 && _auth.IsAdmin)
            CalculatePayroll(silent: true);
    }

    public void ClearView()
    {
        PayrollRows.Clear();
        SelectedPayrollRow = null;
        TotalNetPayroll = 0m;
        TotalDeductions = 0m;
        TotalOvertime = 0m;
        ArchiveBatches.Clear();
        ArchiveRows.Clear();
        SelectedArchiveBatch = null;
    }

    private void ApplyWeekFilter()
    {
        var (from, to) = GetDefaultWorkWeek();
        FromDate = from;
        ToDate = to;
        PeriodTitle = $"أسبوع {from:MM-dd} إلى {to:MM-dd}";
        if (_auth.IsAdmin)
            CalculatePayroll();
    }

    private void ApplyMonthFilter()
    {
        var (from, to) = DateRangeHelper.GetCurrentMonth();
        FromDate = from;
        ToDate = to;
        PeriodTitle = from.ToString("yyyy-MM");
        if (_auth.IsAdmin)
            CalculatePayroll();
    }

    private void CalculatePayroll(bool silent = false)
    {
        if (!_auth.IsAdmin)
        {
            if (!silent)
                AppDialog.ShowWarning("حساب الرواتب متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        if (to < from)
        {
            if (!silent)
                AppDialog.ShowWarning("تاريخ النهاية يجب أن يكون أكبر من أو يساوي تاريخ البداية.");
            return;
        }

        int rangeDays = (to.DayNumber - from.DayNumber) + 1;
        int archivedExcludedCount = 0;

        List<Employee> employees;
        List<DailyAttendance> attendances;
        List<SalaryAdjustment> adjustments;
        List<LeaveRecord> leaves;

        using (var db = _dbFactory.CreateDbContext())
        {
            var empQuery = db.Employees
                .Include(e => e.Shift)
                .Include(e => e.PayrollPolicy)
                .AsNoTracking()
                .Where(e => e.IsActive);

            if (SelectedPeriodOption.Period.HasValue)
                empQuery = empQuery.Where(e => e.PayrollPolicy != null && e.PayrollPolicy.SalaryPeriod == SelectedPeriodOption.Period.Value);

            var allMatchingEmployees = empQuery.OrderBy(e => e.DeviceUserId).ToList();

            // استبعاد الموظفين الذين تم صرف رواتبهم وإغلاق فترتهم وأرشفتها في نفس النطاق أو بنطاق متداخل
            var archivedEmpIds = db.PayrollArchiveBatches
                .AsNoTracking()
                .Where(b => b.FromDate <= to && b.ToDate >= from)
                .SelectMany(b => b.Items.Select(i => i.EmployeeId))
                .Distinct()
                .ToHashSet();

            archivedExcludedCount = allMatchingEmployees.Count(e => archivedEmpIds.Contains(e.Id));
            employees = allMatchingEmployees.Where(e => !archivedEmpIds.Contains(e.Id)).ToList();

            var empIds = employees.Select(e => e.Id).ToHashSet();
            attendances = empIds.Count > 0
                ? db.DailyAttendances
                    .AsNoTracking()
                    .Where(a => a.WorkDate >= from && a.WorkDate <= to && empIds.Contains(a.EmployeeId))
                    .ToList()
                : new List<DailyAttendance>();

            // التحقق مما إذا كان هناك موظفون لم يُحسب حضورهم لهذه الفترة
            if (employees.Count > 0)
            {
                var coveredEmpIds = attendances.Select(a => a.EmployeeId).ToHashSet();
                int missingAttCount = employees.Count(e => !coveredEmpIds.Contains(e.Id));
                if (!silent && missingAttCount > 0 && _calculateAttendanceForRange != null)
                {
                    if (AppDialog.Confirm(
                        $"لا توجد سجلات حضور محسوبة لعدد ({missingAttCount}) موظف خلال الفترة ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}).\n\nهل تريد حساب الحضور تلقائياً أولاً لضمان دقة خصومات الغياب والتأخير؟",
                        "تنبيه قبل حساب الرواتب"))
                    {
                        _calculateAttendanceForRange(FromDate, ToDate);
                        attendances = db.DailyAttendances
                            .AsNoTracking()
                            .Where(a => a.WorkDate >= from && a.WorkDate <= to && empIds.Contains(a.EmployeeId))
                            .ToList();
                    }
                }
            }

            adjustments = empIds.Count > 0
                ? db.SalaryAdjustments
                    .AsNoTracking()
                    .Where(a => a.Type == AdjustmentType.Advance
                        ? (!a.IsSettled && a.PaidAmount < a.Amount && a.Date <= to)
                        : (a.Date >= from && a.Date <= to))
                    .ToList()
                : new List<SalaryAdjustment>();

            leaves = empIds.Count > 0
                ? db.LeaveRecords
                    .AsNoTracking()
                    .Where(l => l.Date >= from && l.Date <= to)
                    .ToList()
                : new List<LeaveRecord>();
        }

        ArchivedExclusionMessage = archivedExcludedCount > 0
            ? $"تم استبعاد ({archivedExcludedCount}) موظف لأن رواتبهم لهذه الفترة مصروفة ومؤرشفة مسبقاً — يمكنك مراجعتها أو طباعتها من تبويب أرشيف الرواتب."
            : string.Empty;

        // تنبيه إذا كان هناك عدم تطابق واضح بين طول الفترة المحددة وفترة راتب بعض الموظفين (ثابت مع خصومات)
        bool hasMonthlyInShortRange = rangeDays <= 10 && employees.Any(e =>
            e.PayrollPolicy is { SalaryPeriod: SalaryPeriod.Monthly, CalculationMethod: SalaryCalculationMethod.FixedWithDeductions });
        if (!silent && hasMonthlyInShortRange)
        {
            AppDialog.ShowWarning(
                $"تنبيه: الفترة المحددة ({rangeDays} أيام) قصيرة وتحتوي على موظفين بنظام راتب شهري ثابت.\nيفضل اختيار فلتر \"أسبوعي فقط\" عند حساب الأسبوع، أو اختيار نطاق الشهر الكامل للموظفين الشهريين.",
                "تنبيه تطابق الفترة");
        }

        PayrollRows.Clear();
        foreach (var emp in employees)
        {
            if (emp.Shift == null || emp.PayrollPolicy == null) continue;
            var empRecords = attendances.Where(a => a.EmployeeId == emp.Id);
            var empAdj = adjustments.Where(a => a.EmployeeId == emp.Id);
            var empLeaves = leaves.Where(l => l.EmployeeId == emp.Id);
            var summary = _payrollEngine.CalculatePayroll(emp, emp.Shift, emp.PayrollPolicy, empRecords, empAdj, empLeaves);
            PayrollRows.Add(summary);
        }

        TotalNetPayroll = PayrollRows.Sum(r => r.NetSalary);
        TotalDeductions = PayrollRows.Sum(r => r.TotalDeductions);
        TotalOvertime = PayrollRows.Sum(r => r.OvertimeAmount);
        CommandManager.InvalidateRequerySuggested();

        if (PayrollRows.Count == 0 && archivedExcludedCount > 0)
            _setStatus($"الفترة ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}) مصروفة ومؤرشفة مسبقاً لعدد ({archivedExcludedCount}) موظف.");
        else
            _setStatus($"تم حساب كشف الرواتب لعدد {PayrollRows.Count} موظف — الصافي الإجمالي: {TotalNetPayroll:N0}");
    }

    private void ExportExcel()
    {
        var dlg = new SaveFileDialog
        {
            Title = "تصدير كشف الرواتب إلى Excel",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Payroll_{DateTime.Now:yyyyMMdd_HHmm}.xlsx",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        _excelService.ExportPayrollToExcel(PayrollRows, dlg.FileName, PeriodTitle);
        _setStatus($"تم تصدير ملف Excel بنجاح: {dlg.FileName}");
        OpenFileShell(dlg.FileName);
    }

    private void ExportPdf()
    {
        var dlg = new SaveFileDialog
        {
            Title = "تصدير كشف الرواتب إلى PDF",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Payroll_{DateTime.Now:yyyyMMdd_HHmm}.pdf",
            Filter = "PDF Document (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() != true) return;

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        _pdfService.ExportPayrollToPdf(PayrollRows, dlg.FileName, companyName, PeriodTitle, settings?.LogoPath);
        _setStatus($"تم تصدير ملف PDF بنجاح: {dlg.FileName}");
        OpenFileShell(dlg.FileName);
    }

    private void ExportPayslipPdf()
    {
        if (SelectedPayrollRow == null) return;
        var dlg = new SaveFileDialog
        {
            Title = $"تصدير قسيمة راتب: {SelectedPayrollRow.ArabicName}",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Payslip_{SelectedPayrollRow.DeviceUserId}_{DateTime.Now:yyyyMMdd}.pdf",
            Filter = "PDF Document (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() != true) return;

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        _pdfService.ExportPayslipToPdf(SelectedPayrollRow, dlg.FileName, companyName, PeriodTitle, settings?.LogoPath);
        _setStatus($"تم تصدير قسيمة راتب {SelectedPayrollRow.ArabicName} بنجاح.");
        OpenFileShell(dlg.FileName);
    }

    private void ShowEmployeeDetails(PayrollSummaryDto row)
    {
        ShowEmployeeDetailsForRange(
            row,
            DateOnly.FromDateTime(FromDate),
            DateOnly.FromDateTime(ToDate),
            PeriodTitle);
    }

    private void ShowEmployeeDetailsForRange(PayrollSummaryDto row, DateOnly from, DateOnly to, string periodTitle)
    {
        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";

        var emp = db.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .FirstOrDefault(e => e.Id == row.EmployeeId);

        string shiftSummary = emp?.Shift != null
            ? $"الوردية: {emp.Shift.Name} ({emp.Shift.StartTime:hh\\:mm} - {emp.Shift.EndTime:hh\\:mm})"
            : "الوردية: غير محددة";

        var attendanceRecords = db.DailyAttendances
            .AsNoTracking()
            .Where(a => a.EmployeeId == row.EmployeeId && a.WorkDate >= from && a.WorkDate <= to)
            .OrderBy(a => a.WorkDate)
            .ToList();

        var adjustments = db.SalaryAdjustments
            .AsNoTracking()
            .Where(a => a.EmployeeId == row.EmployeeId &&
                (a.Type == AdjustmentType.Advance
                    ? a.Date <= to && (!a.IsSettled || a.PaidAmount > 0m)
                    : (a.Date >= from && a.Date <= to)))
            .OrderBy(a => a.Date)
            .ToList();

        var leaves = db.LeaveRecords
            .AsNoTracking()
            .Where(l => l.EmployeeId == row.EmployeeId && l.Date >= from && l.Date <= to)
            .OrderBy(l => l.Date)
            .ToList();

        var dialog = new EmployeePayrollDetailsDialog(
            row,
            from,
            to,
            periodTitle,
            companyName,
            settings?.LogoPath,
            shiftSummary,
            attendanceRecords,
            adjustments,
            leaves)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        dialog.ShowDialog();
    }

    private void CloseAndDisbursePayroll()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("صرف الرواتب وإغلاق الفترة متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (PayrollRows.Count == 0)
        {
            AppDialog.ShowWarning("يرجى حساب الرواتب أولاً قبل الصرف والإغلاق.");
            return;
        }

        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        if (to < from)
        {
            AppDialog.ShowWarning("تاريخ النهاية يجب أن يكون أكبر من أو يساوي تاريخ البداية.");
            return;
        }

        var empIds = PayrollRows.Select(r => r.EmployeeId).ToHashSet();

        using (var checkDb = _dbFactory.CreateDbContext())
        {
            var overlap = checkDb.PayrollArchiveBatches
                .AsNoTracking()
                .Include(b => b.Items)
                .Where(b => b.FromDate <= to && b.ToDate >= from)
                .ToList()
                .FirstOrDefault(b => b.Items.Any(i => empIds.Contains(i.EmployeeId)));

            if (overlap != null)
            {
                AppDialog.ShowWarning(
                    $"توجد فترة مصروفة ومغلقة بالفعل متداخلة مع هذه التواريخ لنفس الموظفين:\n" +
                    $"«{overlap.PeriodTitle}» ({overlap.FromDate:yyyy-MM-dd} إلى {overlap.ToDate:yyyy-MM-dd}).\n\n" +
                    "لا يمكن تكرار صرف نفس الفترة لمنع الازدواجية في الصرف وخصم السُلف.",
                    "فترة مغلقة مسبقاً");
                return;
            }
        }

        string title = string.IsNullOrWhiteSpace(PeriodTitle) ? $"{from:yyyy-MM-dd} - {to:yyyy-MM-dd}" : PeriodTitle.Trim();
        if (!AppDialog.Confirm(
            $"هل تريد تأكيد صرف الرواتب وإغلاق الفترة؟\n\n" +
            $"• الفترة: {title} ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd})\n" +
            $"• عدد الموظفين: {PayrollRows.Count}\n" +
            $"• إجمالي صافي الرواتب: {TotalNetPayroll:N0}\n\n" +
            $"سيتم ترحيل الكشف إلى الأرشيف وتنزيل أقساط السُلف المستحقة من أرصدة الموظفين.",
            "تأكيد صرف الرواتب وإغلاق الفترة"))
        {
            return;
        }

        int settledLoansCount = 0;
        using (var db = _dbFactory.CreateDbContext())
        using (var tx = db.Database.BeginTransaction())
        {
            var batch = new PayrollArchiveBatch
            {
                PeriodTitle = title,
                FromDate = from,
                ToDate = to,
                SalaryPeriodFilter = SelectedPeriodOption?.Period,
                ClosedAt = DateTime.Now,
                ClosedBy = _auth.CurrentUsername,
                EmployeesCount = PayrollRows.Count,
                TotalNetPayroll = TotalNetPayroll,
                TotalDeductions = TotalDeductions,
                TotalOvertime = TotalOvertime
            };

            foreach (var r in PayrollRows)
            {
                batch.Items.Add(new PayrollArchiveItem
                {
                    EmployeeId = r.EmployeeId,
                    DeviceUserId = r.DeviceUserId,
                    ArabicName = r.ArabicName,
                    Department = r.Department,
                    BaseSalary = r.BaseSalary,
                    PresentDays = r.PresentDays,
                    AbsentDays = r.AbsentDays,
                    LeaveDays = r.LeaveDays,
                    MissingPunchDays = r.MissingPunchDays,
                    TotalWorkedMinutes = r.TotalWorkedMinutes,
                    TotalLateMinutes = r.TotalLateMinutes,
                    TotalEarlyLeaveMinutes = r.TotalEarlyLeaveMinutes,
                    TotalOvertimeMinutes = r.TotalOvertimeMinutes,
                    OvertimeAmount = r.OvertimeAmount,
                    BonusAmount = r.BonusAmount,
                    AdvancesAmount = r.AdvancesAmount,
                    PenaltiesAmount = r.PenaltiesAmount,
                    AdjustmentsDeduction = r.AdjustmentsDeduction,
                    TotalDeductions = r.TotalDeductions,
                    NetSalary = r.NetSalary
                });
            }

            db.PayrollArchiveBatches.Add(batch);

            // تنزيل أقساط السُلف النشطة للموظفين المصروف لهم الراتب
            var activeAdvances = db.SalaryAdjustments
                .Where(a => a.Type == AdjustmentType.Advance &&
                            !a.IsSettled &&
                            a.Date <= to &&
                            empIds.Contains(a.EmployeeId))
                .ToList();

            foreach (var adv in activeAdvances)
            {
                decimal due = adv.GetScheduledAdvanceDeduction();
                if (due <= 0m) continue;
                adv.PaidAmount = Math.Min(adv.Amount, Math.Round(adv.PaidAmount + due, 2));
                if (adv.PaidAmount >= adv.Amount - 0.01m)
                {
                    adv.PaidAmount = adv.Amount;
                    adv.IsSettled = true;
                    settledLoansCount++;
                }
            }

            db.AuditLogs.Add(new AuditLog
            {
                Username = _auth.CurrentUsername,
                Action = "صرف الرواتب وإغلاق الفترة",
                Details = $"{title} ({from:yyyy-MM-dd} - {to:yyyy-MM-dd}) — {PayrollRows.Count} موظف — صافي {TotalNetPayroll:N0}"
            });

            db.SaveChanges();
            tx.Commit();
        }

        LoadArchiveBatches();
        _onPayrollDisbursed?.Invoke();
        CalculatePayroll(silent: true);
        RefreshThursdayReminder();
        _setStatus($"تم صرف وإغلاق فترة «{title}» وترحيلها للأرشيف وتحديث السُلف ({settledLoansCount} سلفة مكتملة السداد).");
        AppDialog.ShowSuccess($"تم صرف الرواتب وإغلاق الفترة «{title}» بنجاح وترحيلها إلى تبويب الأرشيف.");
    }

    private void LoadArchiveBatches()
    {
        int? prevId = SelectedArchiveBatch?.Id;
        ArchiveBatches.Clear();
        using var db = _dbFactory.CreateDbContext();
        var batches = db.PayrollArchiveBatches
            .AsNoTracking()
            .OrderByDescending(b => b.ClosedAt)
            .ThenByDescending(b => b.Id)
            .ToList();

        foreach (var b in batches)
            ArchiveBatches.Add(new PayrollArchiveBatchDisplay { Batch = b });

        SelectedArchiveBatch = prevId.HasValue
            ? ArchiveBatches.FirstOrDefault(x => x.Id == prevId.Value) ?? ArchiveBatches.FirstOrDefault()
            : ArchiveBatches.FirstOrDefault();
    }

    private void LoadArchiveBatchItems()
    {
        ArchiveRows.Clear();
        if (SelectedArchiveBatch == null) return;

        using var db = _dbFactory.CreateDbContext();
        var items = db.PayrollArchiveItems
            .AsNoTracking()
            .Where(i => i.BatchId == SelectedArchiveBatch.Id)
            .OrderBy(i => i.DeviceUserId)
            .ToList();

        foreach (var i in items)
        {
            ArchiveRows.Add(new PayrollSummaryDto
            {
                EmployeeId = i.EmployeeId,
                DeviceUserId = i.DeviceUserId,
                ArabicName = i.ArabicName,
                Department = i.Department,
                BaseSalary = i.BaseSalary,
                PresentDays = i.PresentDays,
                AbsentDays = i.AbsentDays,
                LeaveDays = i.LeaveDays,
                MissingPunchDays = i.MissingPunchDays,
                TotalWorkedMinutes = i.TotalWorkedMinutes,
                TotalLateMinutes = i.TotalLateMinutes,
                TotalEarlyLeaveMinutes = i.TotalEarlyLeaveMinutes,
                TotalOvertimeMinutes = i.TotalOvertimeMinutes,
                OvertimeAmount = i.OvertimeAmount,
                BonusAmount = i.BonusAmount,
                AdvancesAmount = i.AdvancesAmount,
                PenaltiesAmount = i.PenaltiesAmount,
                AdjustmentsDeduction = i.AdjustmentsDeduction,
                TotalDeductions = i.TotalDeductions,
                NetSalary = i.NetSalary
            });
        }
    }

    private void PrintArchiveBatch()
    {
        if (SelectedArchiveBatch == null || ArchiveRows.Count == 0) return;
        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        var logoPath = settings?.LogoPath;
        var b = SelectedArchiveBatch.Batch;

        PrintPreviewDialog.ShowPreview(
            contentWidth => BuildPayrollPrintDocument(companyName, logoPath, contentWidth, ArchiveRows, b.PeriodTitle, b.FromDate, b.ToDate, b.TotalOvertime, b.TotalDeductions, b.TotalNetPayroll),
            $"أرشيف الرواتب - {b.PeriodTitle}",
            defaultLandscape: true);
    }

    private void PrintArchiveAllDetails()
    {
        if (SelectedArchiveBatch == null || ArchiveRows.Count == 0) return;
        var b = SelectedArchiveBatch.Batch;
        PrintAllDetailsForRows(
            ArchiveRows.ToList(),
            b.FromDate,
            b.ToDate,
            b.PeriodTitle,
            $"أرشيف تفاصيل رواتب وحضور الكل - {b.PeriodTitle}");
    }

    private void DeleteArchiveBatch(PayrollArchiveBatchDisplay? target)
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف فترات الأرشيف متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (target == null) return;

        var b = target.Batch;
        if (!AppDialog.Confirm(
            $"هل تريد حذف الفترة المؤرشفة التالية نهائياً؟\n\n" +
            $"• الفترة: {b.PeriodTitle}\n" +
            $"• النطاق الزمني: {b.FromDate:yyyy-MM-dd} إلى {b.ToDate:yyyy-MM-dd}\n" +
            $"• عدد الموظفين: {b.EmployeesCount}\n" +
            $"• إجمالي الصافي: {b.TotalNetPayroll:N0}\n\n" +
            "ملاحظة: حذف الفترة يزيل سجلها من الأرشيف (دون تغيير السُلف التي تم تنزيلها مسبقاً) ويتيح إعادة حساب وصرف هذه الفترة من جديد.",
            "تأكيد حذف فترة من الأرشيف"))
        {
            return;
        }

        using (var db = _dbFactory.CreateDbContext())
        {
            var entity = db.PayrollArchiveBatches
                .Include(x => x.Items)
                .FirstOrDefault(x => x.Id == b.Id);
            if (entity != null)
            {
                db.PayrollArchiveItems.RemoveRange(entity.Items);
                db.PayrollArchiveBatches.Remove(entity);
                db.AuditLogs.Add(new AuditLog
                {
                    Username = _auth.CurrentUsername,
                    Action = "حذف فترة من أرشيف الرواتب",
                    Details = $"{b.PeriodTitle} ({b.FromDate:yyyy-MM-dd} - {b.ToDate:yyyy-MM-dd}) — {b.EmployeesCount} موظف — صافي {b.TotalNetPayroll:N0}"
                });
                db.SaveChanges();
            }
        }

        LoadArchiveBatches();
        CalculatePayroll(silent: true);
        RefreshThursdayReminder();
        _setStatus($"تم حذف الفترة المؤرشفة «{b.PeriodTitle}» من الأرشيف.");
    }

    private void ExportArchivePdf()
    {
        if (SelectedArchiveBatch == null || ArchiveRows.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Title = "تصدير أرشيف الرواتب إلى PDF",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"PayrollArchive_{SelectedArchiveBatch.Batch.FromDate:yyyyMMdd}_{SelectedArchiveBatch.Batch.ToDate:yyyyMMdd}.pdf",
            Filter = "PDF Document (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() != true) return;

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        _pdfService.ExportPayrollToPdf(ArchiveRows, dlg.FileName, companyName, SelectedArchiveBatch.PeriodTitle, settings?.LogoPath);
        _setStatus($"تم تصدير أرشيف الرواتب PDF: {dlg.FileName}");
        OpenFileShell(dlg.FileName);
    }

    private void ExportArchiveExcel()
    {
        if (SelectedArchiveBatch == null || ArchiveRows.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Title = "تصدير أرشيف الرواتب إلى Excel",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"PayrollArchive_{SelectedArchiveBatch.Batch.FromDate:yyyyMMdd}_{SelectedArchiveBatch.Batch.ToDate:yyyyMMdd}.xlsx",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        _excelService.ExportPayrollToExcel(ArchiveRows, dlg.FileName, SelectedArchiveBatch.PeriodTitle);
        _setStatus($"تم تصدير أرشيف الرواتب Excel: {dlg.FileName}");
        OpenFileShell(dlg.FileName);
    }

    private void PrintPayroll()
    {
        if (PayrollRows.Count == 0) return;

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        var logoPath = settings?.LogoPath;

        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        PrintPreviewDialog.ShowPreview(
            contentWidth => BuildPayrollPrintDocument(companyName, logoPath, contentWidth, PayrollRows, PeriodTitle, from, to, TotalOvertime, TotalDeductions, TotalNetPayroll),
            $"كشف الرواتب - {PeriodTitle}",
            defaultLandscape: true);
        _setStatus($"تم فتح معاينة طباعة كشف الرواتب ({PayrollRows.Count} موظف).");
    }

    private void PrintAllDetails()
    {
        if (PayrollRows.Count == 0) return;

        PrintAllDetailsForRows(
            PayrollRows.ToList(),
            DateOnly.FromDateTime(FromDate),
            DateOnly.FromDateTime(ToDate),
            PeriodTitle,
            $"تفاصيل رواتب وحضور الكل - {PeriodTitle}");
    }

    private void PrintAllDetailsForRows(
        IReadOnlyList<PayrollSummaryDto> rowsSnapshot,
        DateOnly from,
        DateOnly to,
        string periodTitle,
        string jobTitle)
    {
        if (rowsSnapshot.Count == 0) return;

        var empIds = rowsSnapshot.Select(r => r.EmployeeId).Distinct().ToList();

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";
        var logoPath = settings?.LogoPath;

        var shiftsByEmpId = db.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .Where(e => empIds.Contains(e.Id))
            .ToDictionary(
                e => e.Id,
                e => e.Shift != null
                    ? $"الوردية: {e.Shift.Name} ({e.Shift.StartTime:hh\\:mm} - {e.Shift.EndTime:hh\\:mm})"
                    : "الوردية: غير محددة");

        var attByEmpId = db.DailyAttendances
            .AsNoTracking()
            .Where(a => empIds.Contains(a.EmployeeId) && a.WorkDate >= from && a.WorkDate <= to)
            .OrderBy(a => a.WorkDate)
            .ToList()
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var adjByEmpId = db.SalaryAdjustments
            .AsNoTracking()
            .Where(a => empIds.Contains(a.EmployeeId) &&
                (a.Type == AdjustmentType.Advance
                    ? a.Date <= to && (!a.IsSettled || a.PaidAmount > 0m)
                    : (a.Date >= from && a.Date <= to)))
            .OrderBy(a => a.Date)
            .ToList()
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var leavesByEmpId = db.LeaveRecords
            .AsNoTracking()
            .Where(l => empIds.Contains(l.EmployeeId) && l.Date >= from && l.Date <= to)
            .OrderBy(l => l.Date)
            .ToList()
            .GroupBy(l => l.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        PrintPreviewDialog.ShowPreview(contentWidth =>
        {
            var doc = PrintDocumentHelper.CreateBaseDocument(13.5);
            for (int i = 0; i < rowsSnapshot.Count; i++)
            {
                var row = rowsSnapshot[i];
                var section = new Section { BreakPageBefore = i > 0 };
                var shiftSummary = shiftsByEmpId.GetValueOrDefault(row.EmployeeId, "الوردية: غير محددة");
                var att = attByEmpId.GetValueOrDefault(row.EmployeeId) ?? new List<DailyAttendance>();
                var adj = adjByEmpId.GetValueOrDefault(row.EmployeeId) ?? new List<SalaryAdjustment>();
                var lvs = leavesByEmpId.GetValueOrDefault(row.EmployeeId) ?? new List<LeaveRecord>();

                EmployeePayrollDetailsDialog.AppendEmployeeDetailsBlocks(
                    section.Blocks,
                    contentWidth,
                    row,
                    from,
                    to,
                    companyName,
                    logoPath,
                    shiftSummary,
                    att,
                    adj,
                    lvs);

                doc.Blocks.Add(section);
            }
            return doc;
        }, jobTitle, defaultLandscape: false);

        _setStatus($"تم فتح معاينة طباعة تفاصيل جميع الموظفين ({rowsSnapshot.Count} موظف) — {periodTitle}.");
    }

    private static FlowDocument BuildPayrollPrintDocument(
        string companyName,
        string? logoPath,
        double contentWidth,
        IReadOnlyCollection<PayrollSummaryDto> rows,
        string periodTitle,
        DateOnly from,
        DateOnly to,
        decimal totalOvertime,
        decimal totalDeductions,
        decimal totalNetPayroll)
    {
        var blackBrush = PrintDocumentHelper.BlackBrush;
        var whiteBrush = PrintDocumentHelper.WhiteBrush;
        var altBg = PrintDocumentHelper.AltRowBrush;
        var totalBg = PrintDocumentHelper.SummaryBgBrush;

        var doc = PrintDocumentHelper.CreateBaseDocument(13.5);

        // ترويسة مركزية مختصرة باسم الشركة وفترة الكشف مع أسماء الأيام والشعار على الجانب الأيمن
        var subtitle = $"كشف الرواتب عن الفترة:   {PrintDocumentHelper.FormatArabicPeriodRange(from, to)}";
        doc.Blocks.Add(PrintDocumentHelper.CreateCenteredReportHeader(companyName, subtitle, logoPath, contentWidth));

        // إخفاء الأعمدة الثانوية الصفرية بالكامل تلقائياً لإعطاء مساحة أكبر وخط أوضح للأعمدة الفعّالة
        bool hasAbsent = rows.Any(r => r.AbsentDays > 0);
        bool hasLeaves = rows.Any(r => r.LeaveDays > 0);
        bool hasBonus = rows.Any(r => r.BonusAmount > 0);
        bool hasAdvances = rows.Any(r => r.AdvancesAmount > 0);
        bool hasPenalties = rows.Any(r => r.PenaltiesAmount > 0);

        var cols = new List<(string Header, double Weight, TextAlignment Align, Func<PayrollSummaryDto, (string Text, bool Bold)> Selector, string TotalText)>
        {
            ("الكود", 0.55, PrintDocumentHelper.CenterAlign, r => (r.DeviceUserId.ToString(), false), ""),
            ("الاسم", 1.85, PrintDocumentHelper.RtlRightAlign, r => (r.ArabicName, true), $"الإجمالي ({rows.Count})"),
            ("القسم", 0.85, PrintDocumentHelper.CenterAlign, r => (r.Department, false), ""),
            ("الأساسي", 1.00, PrintDocumentHelper.CenterAlign, r => ($"{r.BaseSalary:N0}", false), $"{rows.Sum(x => x.BaseSalary):N0}"),
            ("حضور", 0.62, PrintDocumentHelper.CenterAlign, r => (r.PresentDays.ToString(), false), "")
        };

        if (hasAbsent)
            cols.Add(("غياب", 0.62, PrintDocumentHelper.CenterAlign, r => (r.AbsentDays.ToString(), r.AbsentDays > 0), ""));
        if (hasLeaves)
            cols.Add(("إجازات", 0.68, PrintDocumentHelper.CenterAlign, r => (r.LeaveDays.ToString(), false), ""));

        cols.Add(("الإضافي", 0.90, PrintDocumentHelper.CenterAlign, r => ($"{r.OvertimeAmount:N0}", r.OvertimeAmount > 0), $"{totalOvertime:N0}"));

        if (hasBonus)
            cols.Add(("المكافآت", 0.90, PrintDocumentHelper.CenterAlign, r => ($"{r.BonusAmount:N0}", r.BonusAmount > 0), $"{rows.Sum(x => x.BonusAmount):N0}"));
        if (hasAdvances)
            cols.Add(("السلف", 0.88, PrintDocumentHelper.CenterAlign, r => ($"{r.AdvancesAmount:N0}", r.AdvancesAmount > 0), $"{rows.Sum(x => x.AdvancesAmount):N0}"));
        if (hasPenalties)
            cols.Add(("جزاءات", 0.88, PrintDocumentHelper.CenterAlign, r => ($"{r.PenaltiesAmount:N0}", r.PenaltiesAmount > 0), $"{rows.Sum(x => x.PenaltiesAmount):N0}"));

        cols.Add(("الخصومات", 1.02, PrintDocumentHelper.CenterAlign, r => ($"{r.TotalDeductions:N0}", r.TotalDeductions > 0), $"{totalDeductions:N0}"));
        cols.Add(("الصافي", 1.12, PrintDocumentHelper.CenterAlign, r => ($"{r.NetSalary:N0}", true), $"{totalNetPayroll:N0}"));

        var table = new Table { CellSpacing = 0, BorderBrush = blackBrush, BorderThickness = new Thickness(1.2), FontSize = 13.5 };
        PrintDocumentHelper.AddProportionalColumns(table, contentWidth, cols.Select(c => c.Weight).ToList());

        var headRg = new TableRowGroup();
        var headRow = new TableRow { Background = blackBrush };
        foreach (var col in cols)
            headRow.Cells.Add(PrintDocumentHelper.CreateHeaderCell(col.Header, col.Align, 13.5));
        headRg.Rows.Add(headRow);
        table.RowGroups.Add(headRg);

        var bodyRg = new TableRowGroup();
        int idx = 0;
        foreach (var r in rows)
        {
            var tr = new TableRow { Background = (idx++ % 2 == 1) ? altBg : whiteBrush };
            for (int c = 0; c < cols.Count; c++)
            {
                var (text, bold) = cols[c].Selector(r);
                double? cellSize = (c == cols.Count - 1) ? 14.0 : null;
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(text, bold, cols[c].Align, cellSize));
            }
            bodyRg.Rows.Add(tr);
        }

        // صف الإجمالي بمحاذاة مطابقة تماماً لأعمدة الجدول
        var totalRow = new TableRow { Background = totalBg };
        for (int c = 0; c < cols.Count; c++)
        {
            double cellSize = (c == cols.Count - 1) ? 14.5 : 13.5;
            totalRow.Cells.Add(PrintDocumentHelper.CreateBodyCell(
                cols[c].TotalText,
                bold: true,
                alignment: cols[c].Align,
                fontSize: cellSize,
                padding: new Thickness(6, 7, 6, 7),
                borderThickness: new Thickness(0.5, 1.5, 0.5, 0.8),
                borderBrush: blackBrush));
        }
        bodyRg.Rows.Add(totalRow);

        table.RowGroups.Add(bodyRg);
        doc.Blocks.Add(table);
        return doc;
    }

    private static void OpenFileShell(string path)
    {
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
