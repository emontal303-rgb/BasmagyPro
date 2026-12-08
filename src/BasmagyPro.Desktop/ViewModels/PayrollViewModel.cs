using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using BasmagyPro.Application.DTOs;
using BasmagyPro.Application.Services;
using BasmagyPro.Desktop.Services;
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

public class PayrollViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly PayrollEngine _payrollEngine;
    private readonly ExcelReportService _excelService;
    private readonly PdfReportService _pdfService;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly Action<DateTime, DateTime>? _calculateAttendanceForRange;

    public ObservableCollection<PayrollSummaryDto> PayrollRows { get; } = new();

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

    public PayrollViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        PayrollEngine payrollEngine,
        ExcelReportService excelService,
        PdfReportService pdfService,
        AuthService auth,
        Action<string> setStatus,
        Action<DateTime, DateTime>? calculateAttendanceForRange = null)
    {
        _dbFactory = dbFactory;
        _payrollEngine = payrollEngine;
        _excelService = excelService;
        _pdfService = pdfService;
        _auth = auth;
        _setStatus = setStatus;
        _calculateAttendanceForRange = calculateAttendanceForRange;

        _selectedPeriodOption = PeriodOptions[0];
        _auth.AuthStateChanged += OnAuthStateChanged;

        CalculatePayrollCommand = new RelayCommand(_ => CalculatePayroll());
        ThisWeekCommand = new RelayCommand(_ => ApplyWeekFilter());
        ThisMonthCommand = new RelayCommand(_ => ApplyMonthFilter());
        ExportExcelCommand = new RelayCommand(_ => ExportExcel(), _ => PayrollRows.Count > 0);
        ExportPdfCommand = new RelayCommand(_ => ExportPdf(), _ => PayrollRows.Count > 0);
        ExportPayslipPdfCommand = new RelayCommand(_ => ExportPayslipPdf(), _ => SelectedPayrollRow != null);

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
        // يتم تحديث الرواتب عند الضغط على حساب الرواتب أو الفلاتر السريعة
    }

    public void ClearView()
    {
        PayrollRows.Clear();
        SelectedPayrollRow = null;
        TotalNetPayroll = 0m;
        TotalDeductions = 0m;
        TotalOvertime = 0m;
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

    private void CalculatePayroll()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حساب الرواتب متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        if (to < from)
        {
            AppDialog.ShowWarning("تاريخ النهاية يجب أن يكون أكبر من أو يساوي تاريخ البداية.");
            return;
        }

        int rangeDays = (to.DayNumber - from.DayNumber) + 1;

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

            employees = empQuery.OrderBy(e => e.DeviceUserId).ToList();

            var empIds = employees.Select(e => e.Id).ToHashSet();
            attendances = db.DailyAttendances
                .AsNoTracking()
                .Where(a => a.WorkDate >= from && a.WorkDate <= to && empIds.Contains(a.EmployeeId))
                .ToList();

            // التحقق مما إذا كان هناك موظفون لم يُحسب حضورهم لهذه الفترة
            if (employees.Count > 0)
            {
                var coveredEmpIds = attendances.Select(a => a.EmployeeId).ToHashSet();
                int missingAttCount = employees.Count(e => !coveredEmpIds.Contains(e.Id));
                if (missingAttCount > 0 && _calculateAttendanceForRange != null)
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

            adjustments = db.SalaryAdjustments
                .AsNoTracking()
                .Where(a => a.Date >= from && a.Date <= to)
                .ToList();

            leaves = db.LeaveRecords
                .AsNoTracking()
                .Where(l => l.Date >= from && l.Date <= to)
                .ToList();
        }

        // تنبيه إذا كان هناك عدم تطابق واضح بين طول الفترة المحددة وفترة راتب بعض الموظفين (ثابت مع خصومات)
        bool hasMonthlyInShortRange = rangeDays <= 10 && employees.Any(e =>
            e.PayrollPolicy is { SalaryPeriod: SalaryPeriod.Monthly, CalculationMethod: SalaryCalculationMethod.FixedWithDeductions });
        if (hasMonthlyInShortRange)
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

        _setStatus($"تم حساب كشف الرواتب لعدد {PayrollRows.Count} موظف — الصافي الإجمالي: {TotalNetPayroll:N2}");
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

    private static void OpenFileShell(string path)
    {
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
