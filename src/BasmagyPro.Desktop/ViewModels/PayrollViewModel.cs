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
    public ICommand PrintPayrollCommand { get; }
    public ICommand ShowEmployeeDetailsCommand { get; }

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
        PrintPayrollCommand = new RelayCommand(_ => PrintPayroll(), _ => PayrollRows.Count > 0);
        ShowEmployeeDetailsCommand = new RelayCommand(p => { if (p is PayrollSummaryDto row) ShowEmployeeDetails(row); });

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

    private void ShowEmployeeDetails(PayrollSummaryDto row)
    {
        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";

        var emp = db.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .FirstOrDefault(e => e.Id == row.EmployeeId);

        string shiftSummary = emp?.Shift != null
            ? $"الوردية: {emp.Shift.Name} ({emp.Shift.StartTime:HH\\:mm} - {emp.Shift.EndTime:HH\\:mm})"
            : "الوردية: غير محددة";

        var attendanceRecords = db.DailyAttendances
            .AsNoTracking()
            .Where(a => a.EmployeeId == row.EmployeeId && a.WorkDate >= from && a.WorkDate <= to)
            .OrderBy(a => a.WorkDate)
            .ToList();

        var adjustments = db.SalaryAdjustments
            .AsNoTracking()
            .Where(a => a.EmployeeId == row.EmployeeId && a.Date >= from && a.Date <= to)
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
            PeriodTitle,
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

    private void PrintPayroll()
    {
        if (PayrollRows.Count == 0) return;

        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        var companyName = settings?.CompanyName ?? "شركتي";

        var doc = BuildPayrollPrintDocument(companyName);
        doc.PageWidth = dlg.PrintableAreaWidth;
        doc.PageHeight = dlg.PrintableAreaHeight;
        doc.ColumnWidth = dlg.PrintableAreaWidth;
        doc.PagePadding = new Thickness(26);

        dlg.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"كشف الرواتب - {PeriodTitle}");
        _setStatus($"تم إرسال كشف الرواتب ({PayrollRows.Count} موظف) للطباعة.");
    }

    private FlowDocument BuildPayrollPrintDocument(string companyName)
    {
        var navyBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1B365D"));
        var darkBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"));
        var borderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"));
        var lightBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0"));
        var altBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));

        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Cairo, Segoe UI, Tahoma"),
            FontSize = 9.5
        };

        var headerPara = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 10),
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1.5),
            Padding = new Thickness(0, 0, 0, 6)
        };
        headerPara.Inlines.Add(new Run(companyName + "\n") { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = navyBrush });
        headerPara.Inlines.Add(new Run($"كشف الرواتب الإجمالي — {PeriodTitle}  (من {FromDate:yyyy-MM-dd} إلى {ToDate:yyyy-MM-dd})") { FontSize = 11, Foreground = darkBrush });
        doc.Blocks.Add(headerPara);

        var table = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(0.6) };
        double[] widths = { 34, 106, 62, 58, 34, 34, 38, 52, 52, 50, 50, 56, 64 };
        foreach (var w in widths)
            table.Columns.Add(new TableColumn { Width = new GridLength(w) });

        var headRg = new TableRowGroup();
        var headRow = new TableRow { Background = navyBrush };
        foreach (var h in new[] { "الكود", "الاسم", "القسم", "الأساسي", "حضور", "غياب", "إجازات", "الإضافي", "المكافآت", "السلف", "جزاءات", "الخصومات", "الصافي" })
        {
            headRow.Cells.Add(new TableCell(new Paragraph(new Run(h)) { Margin = new Thickness(3, 5, 3, 5), FontWeight = FontWeights.Bold, Foreground = Brushes.White }));
        }
        headRg.Rows.Add(headRow);
        table.RowGroups.Add(headRg);

        var bodyRg = new TableRowGroup();
        int idx = 0;
        foreach (var r in PayrollRows)
        {
            var tr = new TableRow { Background = (idx++ % 2 == 1) ? altBg : Brushes.White };
            string[] cells =
            {
                r.DeviceUserId.ToString(),
                r.ArabicName,
                r.Department,
                $"{r.BaseSalary:N2}",
                r.PresentDays.ToString(),
                r.AbsentDays.ToString(),
                r.LeaveDays.ToString(),
                $"{r.OvertimeAmount:N2}",
                $"{r.BonusAmount:N2}",
                $"{r.AdvancesAmount:N2}",
                $"{r.PenaltiesAmount:N2}",
                $"{r.TotalDeductions:N2}",
                $"{r.NetSalary:N2}"
            };
            for (int c = 0; c < cells.Length; c++)
            {
                var p = new Paragraph(new Run(cells[c]))
                {
                    Margin = new Thickness(3, 4, 3, 4),
                    FontWeight = (c == cells.Length - 1) ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = darkBrush
                };
                tr.Cells.Add(new TableCell(p) { BorderBrush = lightBorder, BorderThickness = new Thickness(0, 0, 0, 0.5) });
            }
            bodyRg.Rows.Add(tr);
        }

        // صف الإجمالي
        var totalRow = new TableRow { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF")) };
        string[] totals =
        {
            "",
            $"الإجمالي ({PayrollRows.Count})",
            "",
            $"{PayrollRows.Sum(x => x.BaseSalary):N2}",
            "",
            "",
            "",
            $"{TotalOvertime:N2}",
            $"{PayrollRows.Sum(x => x.BonusAmount):N2}",
            $"{PayrollRows.Sum(x => x.AdvancesAmount):N2}",
            $"{PayrollRows.Sum(x => x.PenaltiesAmount):N2}",
            $"{TotalDeductions:N2}",
            $"{TotalNetPayroll:N2}"
        };
        foreach (var val in totals)
        {
            totalRow.Cells.Add(new TableCell(new Paragraph(new Run(val)) { Margin = new Thickness(3, 5, 3, 5), FontWeight = FontWeights.Bold, Foreground = navyBrush })
            {
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0.5)
            });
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
