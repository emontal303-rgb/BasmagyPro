using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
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

public class LeaveDisplayItem
{
    public int Id { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public LeaveType Type { get; set; }
    public int PermissionMinutes { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public class AdjustmentDisplayItem
{
    public int Id { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public AdjustmentType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public string RepaymentSummary { get; set; } = "—";
    public string StatusText { get; set; } = "—";
    public string Notes { get; set; } = string.Empty;
}

public class AttendanceViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly AttendanceEngine _engine;
    private readonly ExcelReportService _excelService;
    private readonly PdfReportService _pdfService;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly List<DailyAttendance> _selectedRecords = new();
    private bool _isDirty = true;

    public ObservableCollection<DailyAttendance> Records { get; } = new();
    public ICollectionView GroupedRecords { get; }
    public ObservableCollection<Employee> Employees { get; } = new();
    public ObservableCollection<LeaveDisplayItem> Leaves { get; } = new();
    public ObservableCollection<AdjustmentDisplayItem> Adjustments { get; } = new();
    public ObservableCollection<OfficialHoliday> Holidays { get; } = new();

    public Array LeaveTypes => Enum.GetValues(typeof(LeaveType));
    public Array AdjustmentTypes => Enum.GetValues(typeof(AdjustmentType));
    public Array RepaymentModes => Enum.GetValues(typeof(AdvanceRepaymentMode));
    public Array InstallmentPeriods => Enum.GetValues(typeof(SalaryPeriod));
    public bool IsAdmin => _auth.IsAdmin;

    private DateTime _fromDate = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public DateTime FromDate { get => _fromDate; set => SetProperty(ref _fromDate, value); }

    private DateTime _toDate = DateTime.Today;
    public DateTime ToDate { get => _toDate; set => SetProperty(ref _toDate, value); }

    private Employee? _filterEmployee;
    public Employee? FilterEmployee
    {
        get => _filterEmployee;
        set
        {
            if (SetProperty(ref _filterEmployee, value))
                LoadRecords();
        }
    }

    private DailyAttendance? _selectedRecord;
    public DailyAttendance? SelectedRecord
    {
        get => _selectedRecord;
        set => SetProperty(ref _selectedRecord, value);
    }

    // --- Leave Form ---
    private Employee? _leaveEmployee;
    public Employee? LeaveEmployee { get => _leaveEmployee; set => SetProperty(ref _leaveEmployee, value); }

    private DateTime _leaveDate = DateTime.Today;
    public DateTime LeaveDate { get => _leaveDate; set => SetProperty(ref _leaveDate, value); }

    private LeaveType _selectedLeaveType = LeaveType.Annual;
    public LeaveType SelectedLeaveType { get => _selectedLeaveType; set => SetProperty(ref _selectedLeaveType, value); }

    private int _permissionMinutes;
    public int PermissionMinutes { get => _permissionMinutes; set => SetProperty(ref _permissionMinutes, value); }

    private string _leaveNotes = string.Empty;
    public string LeaveNotes { get => _leaveNotes; set => SetProperty(ref _leaveNotes, value); }

    // --- Holiday Form ---
    private DateTime _holidayDate = DateTime.Today;
    public DateTime HolidayDate { get => _holidayDate; set => SetProperty(ref _holidayDate, value); }

    private string _holidayName = string.Empty;
    public string HolidayName { get => _holidayName; set => SetProperty(ref _holidayName, value); }

    // --- Adjustment Form (السلف والمكافآت والجزاءات) ---
    private Employee? _adjustmentEmployee;
    public Employee? AdjustmentEmployee { get => _adjustmentEmployee; set => SetProperty(ref _adjustmentEmployee, value); }

    private DateTime _adjustmentDate = DateTime.Today;
    public DateTime AdjustmentDate { get => _adjustmentDate; set => SetProperty(ref _adjustmentDate, value); }

    private AdjustmentType _selectedAdjustmentType = AdjustmentType.Bonus;
    public AdjustmentType SelectedAdjustmentType
    {
        get => _selectedAdjustmentType;
        set
        {
            if (SetProperty(ref _selectedAdjustmentType, value))
            {
                OnPropertyChanged(nameof(IsAdvanceSelected));
                OnPropertyChanged(nameof(IsInstallmentsSelected));
                OnPropertyChanged(nameof(InstallmentPreviewText));
            }
        }
    }

    private AdvanceRepaymentMode _selectedRepaymentMode = AdvanceRepaymentMode.FullNextPayroll;
    public AdvanceRepaymentMode SelectedRepaymentMode
    {
        get => _selectedRepaymentMode;
        set
        {
            if (SetProperty(ref _selectedRepaymentMode, value))
            {
                OnPropertyChanged(nameof(IsInstallmentsSelected));
                OnPropertyChanged(nameof(InstallmentPreviewText));
            }
        }
    }

    private SalaryPeriod _selectedInstallmentPeriod = SalaryPeriod.Monthly;
    public SalaryPeriod SelectedInstallmentPeriod
    {
        get => _selectedInstallmentPeriod;
        set
        {
            if (SetProperty(ref _selectedInstallmentPeriod, value))
                OnPropertyChanged(nameof(InstallmentPreviewText));
        }
    }

    private int _installmentsCount = 2;
    public int InstallmentsCount
    {
        get => _installmentsCount;
        set
        {
            if (SetProperty(ref _installmentsCount, value))
                OnPropertyChanged(nameof(InstallmentPreviewText));
        }
    }

    private decimal _adjustmentAmount;
    public decimal AdjustmentAmount
    {
        get => _adjustmentAmount;
        set
        {
            if (SetProperty(ref _adjustmentAmount, value))
                OnPropertyChanged(nameof(InstallmentPreviewText));
        }
    }

    public bool IsAdvanceSelected => SelectedAdjustmentType == AdjustmentType.Advance;
    public bool IsInstallmentsSelected => IsAdvanceSelected && SelectedRepaymentMode == AdvanceRepaymentMode.Installments;

    public string InstallmentPreviewText
    {
        get
        {
            if (!IsInstallmentsSelected || AdjustmentAmount <= 0 || InstallmentsCount <= 0)
                return string.Empty;
            decimal perInstallment = Math.Round(AdjustmentAmount / InstallmentsCount, 2, MidpointRounding.AwayFromZero);
            string periodLabel = SelectedInstallmentPeriod == SalaryPeriod.Weekly ? "أسبوعياً" : "شهرياً";
            return $"قيمة القسط: {perInstallment:N2} ({periodLabel} × {InstallmentsCount})";
        }
    }

    private string _adjustmentNotes = string.Empty;
    public string AdjustmentNotes { get => _adjustmentNotes; set => SetProperty(ref _adjustmentNotes, value); }

    public ICommand CalculateAttendanceCommand { get; }
    public ICommand FilterCommand { get; }
    public ICommand ThisWeekCommand { get; }
    public ICommand ThisMonthCommand { get; }
    public ICommand ClearEmployeeFilterCommand { get; }
    public ICommand EditSelectedCommand { get; }
    public ICommand DeleteRecordsInRangeCommand { get; }
    public ICommand ExportAttendanceExcelCommand { get; }
    public ICommand ExportAttendancePdfCommand { get; }
    public ICommand PrintAttendanceCommand { get; }
    public ICommand AddLeaveCommand { get; }
    public ICommand DeleteLeaveCommand { get; }
    public ICommand AddHolidayCommand { get; }
    public ICommand DeleteHolidayCommand { get; }
    public ICommand AddAdjustmentCommand { get; }
    public ICommand DeleteAdjustmentCommand { get; }

    public event Action? RecordsUpdated;

    public AttendanceViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        AttendanceEngine engine,
        ExcelReportService excelService,
        PdfReportService pdfService,
        AuthService auth,
        Action<string> setStatus)
    {
        _dbFactory = dbFactory;
        _engine = engine;
        _excelService = excelService;
        _pdfService = pdfService;
        _auth = auth;
        _setStatus = setStatus;

        _auth.AuthStateChanged += OnAuthStateChanged;

        GroupedRecords = CollectionViewSource.GetDefaultView(Records);
        GroupedRecords.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DailyAttendance.WorkDate)));

        CalculateAttendanceCommand = new RelayCommand(_ => CalculateAttendance());
        FilterCommand = new RelayCommand(_ => { LoadRecords(); LoadLeaves(); LoadAdjustments(); });
        ThisWeekCommand = new RelayCommand(_ => ApplyDateRange(GetDefaultWorkWeek()));
        ThisMonthCommand = new RelayCommand(_ => ApplyDateRange(DateRangeHelper.GetCurrentMonth()));
        ClearEmployeeFilterCommand = new RelayCommand(_ => { FilterEmployee = null; LoadRecords(); });
        EditSelectedCommand = new RelayCommand(_ => EditSelected(), _ => SelectedRecord != null);
        DeleteRecordsInRangeCommand = new RelayCommand(_ => DeleteRecordsInRange());
        ExportAttendanceExcelCommand = new RelayCommand(_ => ExportAttendanceExcel(), _ => Records.Count > 0);
        ExportAttendancePdfCommand = new RelayCommand(_ => ExportAttendancePdf(), _ => Records.Count > 0);
        PrintAttendanceCommand = new RelayCommand(_ => PrintAttendance(), _ => Records.Count > 0);
        AddLeaveCommand = new RelayCommand(_ => AddLeave());
        DeleteLeaveCommand = new RelayCommand(p => { if (p is LeaveDisplayItem item) DeleteLeave(item); });
        AddHolidayCommand = new RelayCommand(_ => AddHoliday());
        DeleteHolidayCommand = new RelayCommand(p => { if (p is OfficialHoliday h) DeleteHoliday(h); });
        AddAdjustmentCommand = new RelayCommand(_ => AddAdjustment());
        DeleteAdjustmentCommand = new RelayCommand(p => { if (p is AdjustmentDisplayItem item) DeleteAdjustment(item); });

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
        var offDay = db.Shifts.AsNoTracking().Select(s => s.WeeklyOffDay).FirstOrDefault();
        if (!db.Shifts.AsNoTracking().Any())
            offDay = DayOfWeek.Friday;
        return DateRangeHelper.GetCurrentWorkWeek(null, offDay);
    }

    public void MarkDirty() => _isDirty = true;

    public void EnsureLoaded()
    {
        if (_isDirty)
            LoadData();
        else
            RefreshEmployeesList();
    }

    private void RefreshEmployeesList()
    {
        int? prevFilterId = FilterEmployee?.Id;
        int? prevLeaveId = LeaveEmployee?.Id;
        int? prevAdjId = AdjustmentEmployee?.Id;

        using (var db = _dbFactory.CreateDbContext())
        {
            var empList = db.Employees.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.DeviceUserId).ToList();
            Employees.Clear();
            foreach (var emp in empList)
                Employees.Add(emp);
        }

        FilterEmployee = prevFilterId.HasValue ? Employees.FirstOrDefault(e => e.Id == prevFilterId.Value) : null;
        LeaveEmployee = (prevLeaveId.HasValue ? Employees.FirstOrDefault(e => e.Id == prevLeaveId.Value) : null)
            ?? Employees.FirstOrDefault();
        AdjustmentEmployee = (prevAdjId.HasValue ? Employees.FirstOrDefault(e => e.Id == prevAdjId.Value) : null)
            ?? Employees.FirstOrDefault();
    }

    public void LoadData()
    {
        _isDirty = false;
        RefreshEmployeesList();

        LoadRecords();
        LoadLeaves();
        LoadAdjustments();
        LoadHolidays();
    }

    private void LoadAdjustments()
    {
        Adjustments.Clear();
        using var db = _dbFactory.CreateDbContext();
        var empMap = db.Employees.AsNoTracking().ToDictionary(e => e.Id, e => e.ArabicName);

        foreach (var a in db.SalaryAdjustments
            .AsNoTracking()
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.Id)
            .ToList())
        {
            string repaymentSummary = "—";
            string statusText = "—";
            if (a.Type == AdjustmentType.Advance)
            {
                repaymentSummary = a.RepaymentMode == AdvanceRepaymentMode.Installments && a.InstallmentsCount > 1
                    ? $"قسط {Math.Round(a.Amount / a.InstallmentsCount, 2):N2} × {a.InstallmentsCount} ({(a.InstallmentPeriod == SalaryPeriod.Weekly ? "أسبوعي" : "شهري")})"
                    : "خصم كامل";
                statusText = a.IsSettled || a.RemainingAmount <= 0m ? "مكتملة" : "نشطة";
            }

            Adjustments.Add(new AdjustmentDisplayItem
            {
                Id = a.Id,
                EmployeeName = empMap.GetValueOrDefault(a.EmployeeId, $"#{a.EmployeeId}"),
                Date = a.Date,
                Type = a.Type,
                Amount = a.Amount,
                PaidAmount = a.PaidAmount,
                RemainingAmount = a.Type == AdjustmentType.Advance ? a.RemainingAmount : 0m,
                RepaymentSummary = repaymentSummary,
                StatusText = statusText,
                Notes = a.Notes
            });
        }
    }

    private void AddAdjustment()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("إضافة السلف والمكافآت متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (AdjustmentEmployee == null)
        {
            AppDialog.ShowWarning("يرجى اختيار الموظف.");
            return;
        }
        if (AdjustmentAmount <= 0)
        {
            AppDialog.ShowWarning("يرجى إدخال مبلغ صحيح أكبر من الصفر.");
            return;
        }

        bool isAdvance = SelectedAdjustmentType == AdjustmentType.Advance;
        bool isInstallments = isAdvance && SelectedRepaymentMode == AdvanceRepaymentMode.Installments;
        int installments = isInstallments ? Math.Max(2, InstallmentsCount) : 1;

        using var db = _dbFactory.CreateDbContext();
        db.SalaryAdjustments.Add(new SalaryAdjustment
        {
            EmployeeId = AdjustmentEmployee.Id,
            Date = DateOnly.FromDateTime(AdjustmentDate),
            Type = SelectedAdjustmentType,
            Amount = AdjustmentAmount,
            RepaymentMode = isAdvance ? SelectedRepaymentMode : AdvanceRepaymentMode.FullNextPayroll,
            InstallmentPeriod = SelectedInstallmentPeriod,
            InstallmentsCount = installments,
            PaidAmount = 0m,
            IsSettled = false,
            Notes = AdjustmentNotes.Trim()
        });
        db.SaveChanges();

        AdjustmentAmount = 0;
        AdjustmentNotes = string.Empty;
        SelectedRepaymentMode = AdvanceRepaymentMode.FullNextPayroll;
        InstallmentsCount = 2;
        LoadAdjustments();
        _setStatus($"تم تسجيل بند مالي للموظف {AdjustmentEmployee.ArabicName}.");
    }

    private void DeleteAdjustment(AdjustmentDisplayItem item)
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف السلف والمكافآت متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        using var db = _dbFactory.CreateDbContext();
        var entity = db.SalaryAdjustments.FirstOrDefault(a => a.Id == item.Id);
        if (entity == null) return;
        db.SalaryAdjustments.Remove(entity);
        db.SaveChanges();
        LoadAdjustments();
        _setStatus("تم حذف البند المالي بنجاح.");
    }

    private void LoadHolidays()
    {
        Holidays.Clear();
        using var db = _dbFactory.CreateDbContext();
        foreach (var h in db.OfficialHolidays.AsNoTracking().OrderByDescending(x => x.Date).ToList())
            Holidays.Add(h);
    }

    private void ApplyDateRange((DateTime From, DateTime To) range)
    {
        FromDate = range.From;
        ToDate = range.To;
        LoadRecords();
        LoadLeaves();
        LoadAdjustments();
    }

    private void LoadRecords()
    {
        Records.Clear();
        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);

        using var db = _dbFactory.CreateDbContext();
        var query = db.DailyAttendances
            .Include(a => a.Employee)
            .AsNoTracking()
            .Where(a => a.WorkDate >= from && a.WorkDate <= to);

        if (FilterEmployee != null)
            query = query.Where(a => a.EmployeeId == FilterEmployee.Id);

        var rows = query.OrderBy(a => a.WorkDate).ThenBy(a => a.Employee!.DeviceUserId).ToList();
        foreach (var r in rows)
            Records.Add(r);

        GroupedRecords.Refresh();
        RecordsUpdated?.Invoke();
    }

    private void LoadLeaves()
    {
        Leaves.Clear();
        using var db = _dbFactory.CreateDbContext();
        var empMap = db.Employees.AsNoTracking().ToDictionary(e => e.Id, e => e.ArabicName);

        var list = db.LeaveRecords
            .AsNoTracking()
            .OrderByDescending(l => l.Date)
            .ThenByDescending(l => l.Id)
            .ToList();

        foreach (var l in list)
        {
            Leaves.Add(new LeaveDisplayItem
            {
                Id = l.Id,
                EmployeeName = empMap.GetValueOrDefault(l.EmployeeId, $"#{l.EmployeeId}"),
                Date = l.Date,
                Type = l.Type,
                PermissionMinutes = l.PermissionMinutes,
                Notes = l.Notes
            });
        }
    }

    public void CalculateAttendance()
    {
        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        if (to < from)
        {
            AppDialog.ShowWarning("تاريخ النهاية يجب أن يكون أكبر من أو يساوي تاريخ البداية.");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        var employees = db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
            .AsNoTracking()
            .Where(e => e.IsActive)
            .ToList();

        if (employees.Count == 0)
        {
            AppDialog.ShowInfo("لا يوجد موظفون نشطون لحساب الحضور.");
            return;
        }

        // جلب البصمات الخام مع هامش يوم قبل وبعد لدعم الورديات الليلية
        var minTs = FromDate.Date.AddDays(-1);
        var maxTs = ToDate.Date.AddDays(2);
        var rawPunches = db.RawPunchLogs
            .AsNoTracking()
            .Where(p => p.Timestamp >= minTs && p.Timestamp <= maxTs)
            .ToList();

        var leaves = db.LeaveRecords
            .AsNoTracking()
            .Where(l => l.Date >= from && l.Date <= to)
            .ToList();

        var holidays = db.OfficialHolidays
            .AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .ToList();

        // تحديد الأيام التي تحتوي فعلياً على بصمات مسحوبة ضمن الفترة حتى لا يتم توليد سجلات "غياب" وهمية لأيام لم يُسحب لها ملف بصمة أو تم حذفها
        var empCutoffMap = employees.ToDictionary(
            e => e.DeviceUserId,
            e => e.Shift?.DayCutoffTime ?? new TimeSpan(6, 0, 0));
        var defaultCutoff = new TimeSpan(6, 0, 0);

        var punchDatesInRange = rawPunches
            .Select(p => _engine.GetSmartWorkDate(
                p.Timestamp,
                empCutoffMap.TryGetValue(p.DeviceUserId, out var c) ? c : defaultCutoff))
            .Where(d => d >= from && d <= to)
            .ToList();

        if (punchDatesInRange.Count == 0)
        {
            AppDialog.ShowInfo(
                $"لا توجد بصمات مسحوبة خلال الفترة من {from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}.\nيرجى سحب ملف البصمة أولاً قبل حساب الحضور.",
                "لا توجد بيانات بصمة");
            LoadRecords();
            return;
        }

        var effectiveFrom = punchDatesInRange.Min();
        var effectiveTo = punchDatesInRange.Max();

        int updatedCount = 0;
        foreach (var emp in employees)
        {
            if (emp.Shift == null || emp.PayrollPolicy == null) continue;
            var calculated = _engine.CalculateRange(emp, emp.Shift, emp.PayrollPolicy, rawPunches, leaves, effectiveFrom, effectiveTo, holidays);

            var existingMap = db.DailyAttendances
                .Where(a => a.EmployeeId == emp.Id && a.WorkDate >= effectiveFrom && a.WorkDate <= effectiveTo)
                .ToDictionary(a => a.WorkDate);

            foreach (var item in calculated)
            {
                if (existingMap.TryGetValue(item.WorkDate, out var existing))
                {
                    if (existing.IsManuallyEdited)
                        continue; // الحفاظ على التعديلات اليدوية المسجلة

                    existing.CheckIn = item.CheckIn;
                    existing.CheckOut = item.CheckOut;
                    existing.TotalPunchesCount = item.TotalPunchesCount;
                    existing.WorkedMinutes = item.WorkedMinutes;
                    existing.LateMinutes = item.LateMinutes;
                    existing.EarlyLeaveMinutes = item.EarlyLeaveMinutes;
                    existing.OvertimeMinutes = item.OvertimeMinutes;
                    existing.Status = item.Status;
                }
                else
                {
                    db.DailyAttendances.Add(item);
                }
                updatedCount++;
            }
        }

        db.SaveChanges();
        LoadRecords();
        _setStatus($"تم حساب الحضور للفترة ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}) — {updatedCount} سجل.");
    }

    /// <summary>
    /// يعيد حساب جميع سجلات الحضور غير المعدّلة يدوياً فور تعديل الوردية أو السياسة أو بيانات موظف
    /// </summary>
    public int RecalculateExistingRecords(int? shiftId = null, int? policyId = null, int? employeeId = null)
    {
        using var db = _dbFactory.CreateDbContext();
        var empQuery = db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
            .AsNoTracking()
            .Where(e => e.IsActive);

        if (shiftId.HasValue)
            empQuery = empQuery.Where(e => e.ShiftId == shiftId.Value);
        if (policyId.HasValue)
            empQuery = empQuery.Where(e => e.PayrollPolicyId == policyId.Value);
        if (employeeId.HasValue)
            empQuery = empQuery.Where(e => e.Id == employeeId.Value);

        var employees = empQuery.ToList();
        if (employees.Count == 0)
            return 0;

        var empIds = employees.Select(e => e.Id).ToHashSet();
        var existingAttendances = db.DailyAttendances
            .Where(a => empIds.Contains(a.EmployeeId))
            .ToList();

        if (existingAttendances.Count == 0)
            return 0;

        var minDate = existingAttendances.Min(a => a.WorkDate);
        var maxDate = existingAttendances.Max(a => a.WorkDate);

        var minTs = minDate.ToDateTime(TimeOnly.MinValue).AddDays(-1);
        var maxTs = maxDate.ToDateTime(TimeOnly.MinValue).AddDays(2);
        var deviceIds = employees.Select(e => e.DeviceUserId).ToHashSet();

        var rawPunches = db.RawPunchLogs
            .AsNoTracking()
            .Where(p => deviceIds.Contains(p.DeviceUserId) && p.Timestamp >= minTs && p.Timestamp <= maxTs)
            .ToList();

        var leaves = db.LeaveRecords
            .AsNoTracking()
            .Where(l => empIds.Contains(l.EmployeeId) && l.Date >= minDate && l.Date <= maxDate)
            .ToList();

        var holidays = db.OfficialHolidays
            .AsNoTracking()
            .Where(h => h.Date >= minDate && h.Date <= maxDate)
            .ToList();

        var attByEmp = existingAttendances
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.WorkDate));

        int updatedCount = 0;
        foreach (var emp in employees)
        {
            if (emp.Shift == null || emp.PayrollPolicy == null) continue;
            if (!attByEmp.TryGetValue(emp.Id, out var empAttMap) || empAttMap.Count == 0) continue;

            var empMinDate = empAttMap.Keys.Min();
            var empMaxDate = empAttMap.Keys.Max();
            var calculated = _engine.CalculateRange(emp, emp.Shift, emp.PayrollPolicy, rawPunches, leaves, empMinDate, empMaxDate, holidays);

            foreach (var item in calculated)
            {
                if (!empAttMap.TryGetValue(item.WorkDate, out var existing))
                    continue;
                if (existing.IsManuallyEdited)
                    continue;

                existing.CheckIn = item.CheckIn;
                existing.CheckOut = item.CheckOut;
                existing.TotalPunchesCount = item.TotalPunchesCount;
                existing.WorkedMinutes = item.WorkedMinutes;
                existing.LateMinutes = item.LateMinutes;
                existing.EarlyLeaveMinutes = item.EarlyLeaveMinutes;
                existing.OvertimeMinutes = item.OvertimeMinutes;
                existing.Status = item.Status;
                updatedCount++;
            }
        }

        if (updatedCount > 0)
            db.SaveChanges();

        LoadRecords();
        return updatedCount;
    }

    private void EditSelected()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("التعديل اليدوي لسجلات الحضور متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (SelectedRecord == null) return;

        var dialog = new EditAttendanceDialog(SelectedRecord)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        if (dialog.ShowDialog() != true) return;

        using var db = _dbFactory.CreateDbContext();
        var entity = db.DailyAttendances
            .Include(a => a.Employee)
            .ThenInclude(e => e!.Shift)
            .Include(a => a.Employee)
            .ThenInclude(e => e!.PayrollPolicy)
            .FirstOrDefault(a => a.Id == SelectedRecord.Id);

        if (entity == null) return;

        DateTime? newIn = dialog.CheckInTime.HasValue
            ? entity.WorkDate.ToDateTime(TimeOnly.FromTimeSpan(dialog.CheckInTime.Value))
            : null;
        DateTime? newOut = dialog.CheckOutTime.HasValue
            ? entity.WorkDate.ToDateTime(TimeOnly.FromTimeSpan(dialog.CheckOutTime.Value))
            : null;

        if (entity.Employee?.Shift != null && newIn.HasValue && dialog.CheckInTime!.Value < entity.Employee.Shift.DayCutoffTime)
            newIn = newIn.Value.AddDays(1);

        if (newIn.HasValue && newOut.HasValue && newOut.Value < newIn.Value)
            newOut = newOut.Value.AddDays(1);

        entity.CheckIn = newIn;
        entity.CheckOut = newOut;
        entity.Status = dialog.SelectedStatus;
        entity.IsManuallyEdited = true;
        entity.EditReason = dialog.EditReason;

        if (newIn.HasValue && newOut.HasValue && entity.Employee?.Shift != null && entity.Employee.PayrollPolicy != null)
        {
            int permMins = db.LeaveRecords
                .AsNoTracking()
                .Where(l => l.EmployeeId == entity.EmployeeId && l.Date == entity.WorkDate && l.Type == LeaveType.Permission)
                .Sum(l => Math.Max(0, l.PermissionMinutes));

            AttendanceEngine.ApplyMetrics(entity, entity.WorkDate, entity.Employee.Shift, entity.Employee.PayrollPolicy, permMins);
        }
        else
        {
            entity.WorkedMinutes = 0;
            entity.LateMinutes = 0;
            entity.EarlyLeaveMinutes = 0;
            entity.OvertimeMinutes = 0;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "تعديل بصمة يدوي",
            Details = $"الموظف: {entity.Employee?.ArabicName} | التاريخ: {entity.WorkDate:yyyy-MM-dd} | السبب: {dialog.EditReason}"
        });

        db.SaveChanges();
        LoadRecords();
        _setStatus($"تم حفظ التعديل اليدوي لبصمة {entity.Employee?.ArabicName} وتسجيله في سجل المراجعة.");
    }

    private void AddLeave()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تسجيل الإجازات والأذونات متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (LeaveEmployee == null)
        {
            AppDialog.ShowWarning("يرجى اختيار الموظف.");
            return;
        }

        var date = DateOnly.FromDateTime(LeaveDate);
        using (var db = _dbFactory.CreateDbContext())
        {
            db.LeaveRecords.Add(new LeaveRecord
            {
                EmployeeId = LeaveEmployee.Id,
                Date = date,
                Type = SelectedLeaveType,
                PermissionMinutes = SelectedLeaveType == LeaveType.Permission ? Math.Max(0, PermissionMinutes) : 0,
                Notes = LeaveNotes.Trim()
            });
            db.SaveChanges();
        }

        LeaveNotes = string.Empty;
        PermissionMinutes = 0;
        RecalculateEmployeeDate(LeaveEmployee.Id, date);
        LoadLeaves();
        LoadRecords();
        _setStatus($"تم تسجيل إجازة/إذن للموظف {LeaveEmployee.ArabicName} بتاريخ {date:yyyy-MM-dd} وتحديث سجل الحضور.");
    }

    private void DeleteLeave(LeaveDisplayItem item)
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف الإجازات متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        int empId;
        DateOnly date;
        using (var db = _dbFactory.CreateDbContext())
        {
            var entity = db.LeaveRecords.FirstOrDefault(l => l.Id == item.Id);
            if (entity == null) return;
            empId = entity.EmployeeId;
            date = entity.Date;
            db.LeaveRecords.Remove(entity);
            db.SaveChanges();
        }

        RecalculateEmployeeDate(empId, date);
        LoadLeaves();
        LoadRecords();
        _setStatus("تم حذف سجل الإجازة وتحديث سجل الحضور.");
    }

    private void RecalculateEmployeeDate(int employeeId, DateOnly date)
    {
        using var db = _dbFactory.CreateDbContext();
        var emp = db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
            .AsNoTracking()
            .FirstOrDefault(e => e.Id == employeeId);
        if (emp?.Shift == null || emp.PayrollPolicy == null) return;

        var existing = db.DailyAttendances.FirstOrDefault(a => a.EmployeeId == employeeId && a.WorkDate == date);
        if (existing is { IsManuallyEdited: true }) return;

        var minTs = date.ToDateTime(TimeOnly.MinValue).AddDays(-1);
        var maxTs = date.ToDateTime(TimeOnly.MinValue).AddDays(2);
        var rawPunches = db.RawPunchLogs
            .AsNoTracking()
            .Where(p => p.DeviceUserId == emp.DeviceUserId && p.Timestamp >= minTs && p.Timestamp <= maxTs)
            .ToList();
        var leaves = db.LeaveRecords.AsNoTracking().Where(l => l.EmployeeId == employeeId && l.Date == date).ToList();
        var holidays = db.OfficialHolidays.AsNoTracking().Where(h => h.Date == date).ToList();

        var calculated = _engine.CalculateRange(emp, emp.Shift, emp.PayrollPolicy, rawPunches, leaves, date, date, holidays).FirstOrDefault();
        if (calculated == null) return;

        if (existing != null)
        {
            existing.CheckIn = calculated.CheckIn;
            existing.CheckOut = calculated.CheckOut;
            existing.TotalPunchesCount = calculated.TotalPunchesCount;
            existing.WorkedMinutes = calculated.WorkedMinutes;
            existing.LateMinutes = calculated.LateMinutes;
            existing.EarlyLeaveMinutes = calculated.EarlyLeaveMinutes;
            existing.OvertimeMinutes = calculated.OvertimeMinutes;
            existing.Status = calculated.Status;
        }
        else
        {
            db.DailyAttendances.Add(calculated);
        }
        db.SaveChanges();
    }

    private void DeleteRecordsInRange()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف سجلات الحضور متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        if (to < from)
        {
            AppDialog.ShowWarning("تاريخ النهاية يجب أن يكون أكبر من أو يساوي تاريخ البداية.");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        var query = db.DailyAttendances.Where(a => a.WorkDate >= from && a.WorkDate <= to);
        if (FilterEmployee != null)
            query = query.Where(a => a.EmployeeId == FilterEmployee.Id);

        var targets = query.ToList();

        // تحديد البصمات الخام المطابقة لنفس النطاق (والـموظف إن وُجد) حتى لا تعود السجلات عند إعادة الحساب أو يُمنع إعادة سحب الملف
        var cutoffMap = db.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .ToDictionary(e => e.DeviceUserId, e => e.Shift?.DayCutoffTime ?? new TimeSpan(6, 0, 0));
        var defaultCutoff = new TimeSpan(6, 0, 0);

        var minWindow = from.AddDays(-1).ToDateTime(TimeOnly.MinValue);
        var maxWindow = to.AddDays(2).ToDateTime(TimeOnly.MinValue);
        var rawQuery = db.RawPunchLogs.Where(p => p.Timestamp >= minWindow && p.Timestamp < maxWindow);
        if (FilterEmployee != null)
            rawQuery = rawQuery.Where(p => p.DeviceUserId == FilterEmployee.DeviceUserId);

        var punchesToDelete = rawQuery
            .AsEnumerable()
            .Where(p =>
            {
                var cutoff = cutoffMap.TryGetValue(p.DeviceUserId, out var c) ? c : defaultCutoff;
                var workDate = _engine.GetSmartWorkDate(p.Timestamp, cutoff);
                return workDate >= from && workDate <= to;
            })
            .ToList();

        if (targets.Count == 0 && punchesToDelete.Count == 0)
        {
            AppDialog.ShowInfo("لا توجد سجلات حضور أو بصمات في الفترة المحددة للحذف.");
            return;
        }

        string scope = FilterEmployee != null
            ? $"للموظف: {FilterEmployee.ArabicName}"
            : "لجميع الموظفين";

        if (!AppDialog.Confirm(
            $"هل أنت متأكد من حذف عدد ({targets.Count}) سجل حضور و({punchesToDelete.Count}) بصمة خام خلال الفترة من {from:yyyy-MM-dd} إلى {to:yyyy-MM-dd} ({scope})؟\n\nسيتم الحذف نهائياً بحيث لا تعود السجلات عند إعادة الحساب، ويمكنك إعادة سحب ملف البصمة لاحقاً (دون المساس بالنسخ الاحتياطية).",
            "تأكيد حذف سجلات الحضور",
            isDanger: true))
            return;

        if (targets.Count > 0)
            db.DailyAttendances.RemoveRange(targets);
        if (punchesToDelete.Count > 0)
            db.RawPunchLogs.RemoveRange(punchesToDelete);

        db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "حذف سجلات حضور وبصمات",
            Details = $"تم حذف {targets.Count} سجل حضور و{punchesToDelete.Count} بصمة ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}) - {scope}"
        });
        db.SaveChanges();

        LoadRecords();
        _setStatus($"تم حذف {targets.Count} سجل حضور و{punchesToDelete.Count} بصمة خام للفترة المحددة بنجاح.");
    }

    private void AddHoliday()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("إضافة العطلات الرسمية متاحة لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (string.IsNullOrWhiteSpace(HolidayName))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم العطلة الرسمية.");
            return;
        }
        var date = DateOnly.FromDateTime(HolidayDate);
        using (var db = _dbFactory.CreateDbContext())
        {
            if (db.OfficialHolidays.Any(h => h.Date == date))
            {
                AppDialog.ShowWarning($"التاريخ {date:yyyy-MM-dd} مسجل بالفعل كعطلة رسمية.");
                return;
            }

            db.OfficialHolidays.Add(new OfficialHoliday
            {
                Date = date,
                Name = HolidayName.Trim()
            });
            db.SaveChanges();
        }
        HolidayName = string.Empty;
        LoadHolidays();
        _setStatus($"تمت إضافة عطلة رسمية بتاريخ {date:yyyy-MM-dd}. أعد حساب الحضور لتطبيقها.");
    }

    private void DeleteHoliday(OfficialHoliday item)
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف العطلات الرسمية متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        using (var db = _dbFactory.CreateDbContext())
        {
            var entity = db.OfficialHolidays.FirstOrDefault(h => h.Id == item.Id);
            if (entity == null) return;
            db.OfficialHolidays.Remove(entity);
            db.SaveChanges();
        }
        LoadHolidays();
        _setStatus("تم حذف العطلة الرسمية.");
    }

    public void SetSelectedRecords(IEnumerable<DailyAttendance> selected)
    {
        _selectedRecords.Clear();
        _selectedRecords.AddRange(selected);
    }

    private List<DailyAttendance> GetTargetRecordsForExportOrPrint()
    {
        if (_selectedRecords.Count > 1)
        {
            return _selectedRecords
                .OrderBy(r => r.WorkDate)
                .ThenBy(r => r.Employee?.DeviceUserId ?? 0)
                .ToList();
        }
        return Records.ToList();
    }

    private string BuildReportScopeTitle(IReadOnlyCollection<DailyAttendance> target)
    {
        string dateRange = $"من {FromDate:yyyy-MM-dd} إلى {ToDate:yyyy-MM-dd}";
        if (_selectedRecords.Count > 1)
        {
            var empNames = target
                .Select(r => r.Employee?.ArabicName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct()
                .ToList();
            return empNames.Count == 1
                ? $"للموظف: {empNames[0]} ({dateRange})"
                : $"تحديد من القائمة ({empNames.Count} موظفين) — {dateRange}";
        }

        if (FilterEmployee != null)
            return $"للموظف: {FilterEmployee.ArabicName} ({dateRange})";

        return $"جميع الموظفين — {dateRange}";
    }

    private (string CompanyName, string? LogoPath) GetCompanyInfo()
    {
        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
        return (settings?.CompanyName ?? "شركتي", settings?.LogoPath);
    }

    private void ExportAttendanceExcel()
    {
        var target = GetTargetRecordsForExportOrPrint();
        if (target.Count == 0) return;

        var dlg = new SaveFileDialog
        {
            Title = "تصدير سجل الحضور والانصراف إلى Excel",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Attendance_{FromDate:yyyyMMdd}_{ToDate:yyyyMMdd}.xlsx",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        var title = BuildReportScopeTitle(target);
        _excelService.ExportAttendanceToExcel(target, dlg.FileName, title);
        _setStatus($"تم تصدير سجل الحضور إلى Excel بنجاح: {dlg.FileName}");
        if (File.Exists(dlg.FileName))
            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
    }

    private void ExportAttendancePdf()
    {
        var target = GetTargetRecordsForExportOrPrint();
        if (target.Count == 0) return;

        var dlg = new SaveFileDialog
        {
            Title = "تصدير سجل الحضور والانصراف إلى PDF",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Attendance_{FromDate:yyyyMMdd}_{ToDate:yyyyMMdd}.pdf",
            Filter = "PDF Document (*.pdf)|*.pdf"
        };
        if (dlg.ShowDialog() != true) return;

        var (companyName, logoPath) = GetCompanyInfo();
        var title = BuildReportScopeTitle(target);
        _pdfService.ExportAttendanceToPdf(target, dlg.FileName, companyName, title, logoPath);
        _setStatus($"تم تصدير سجل الحضور إلى PDF بنجاح: {dlg.FileName}");
        if (File.Exists(dlg.FileName))
            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
    }

    private void PrintAttendance()
    {
        var target = GetTargetRecordsForExportOrPrint();
        if (target.Count == 0) return;

        var (companyName, _) = GetCompanyInfo();
        var scopeTitle = BuildReportScopeTitle(target);
        PrintPreviewDialog.ShowPreview(
            contentWidth => BuildAttendancePrintDocument(target, companyName, scopeTitle, contentWidth),
            "سجل الحضور والانصراف",
            defaultLandscape: true);
        _setStatus($"تم فتح معاينة طباعة سجل الحضور ({target.Count} سجل).");
    }

    private static FlowDocument BuildAttendancePrintDocument(
        IReadOnlyCollection<DailyAttendance> rows,
        string companyName,
        string scopeTitle,
        double contentWidth)
    {
        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Cairo, Segoe UI, Tahoma"),
            FontSize = 11.5
        };

        var headerPara = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 10),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(0, 0, 0, 1.5),
            Padding = new Thickness(0, 0, 0, 6)
        };
        headerPara.Inlines.Add(new Run(companyName + "\n")
        {
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.Black
        });
        headerPara.Inlines.Add(new Run($"سجل الحضور والانصراف — {scopeTitle}")
        {
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.Black
        });
        doc.Blocks.Add(headerPara);

        var table = new Table { CellSpacing = 0, BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), FontSize = 11 };
        double[] colWeights = { 0.58, 1.85, 1.05, 0.68, 0.68, 0.74, 0.66, 0.66, 0.66, 1.20, 1.55 };
        double weightSum = colWeights.Sum();
        foreach (var w in colWeights)
            table.Columns.Add(new TableColumn { Width = new GridLength(contentWidth * (w / weightSum)) });

        var headerBrush = Brushes.Black;
        var borderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#666666"));
        var altRowBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F2F2F2"));

        var headerGroup = new TableRowGroup();
        var headerRow = new TableRow { Background = headerBrush };
        string[] headers = { "الكود", "اسم الموظف", "التاريخ", "الدخول", "الخروج", "العمل", "التأخير", "مبكر", "الإضافي", "الحالة", "ملاحظة" };
        for (int hi = 0; hi < headers.Length; hi++)
        {
            var align = (hi == 0 || (hi >= 2 && hi <= 8)) ? TextAlignment.Center : TextAlignment.Right;
            headerRow.Cells.Add(new TableCell(new Paragraph(new Run(headers[hi]))
            {
                Margin = new Thickness(3, 5, 3, 5),
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextAlignment = align
            }));
        }
        headerGroup.Rows.Add(headerRow);
        table.RowGroups.Add(headerGroup);

        var bodyGroup = new TableRowGroup();
        int idx = 0;
        foreach (var r in rows)
        {
            var tr = new TableRow { Background = (idx++ % 2 == 1) ? altRowBrush : Brushes.White };
            string[] cells =
            {
                (r.Employee?.DeviceUserId ?? 0).ToString(),
                r.Employee?.ArabicName ?? "",
                r.WorkDate.ToString("yyyy-MM-dd"),
                r.CheckIn?.ToString("HH:mm") ?? "-",
                r.CheckOut?.ToString("HH:mm") ?? "-",
                $"{r.WorkedMinutes / 60:D2}:{r.WorkedMinutes % 60:D2}",
                r.LateMinutes.ToString(),
                r.EarlyLeaveMinutes.ToString(),
                r.OvertimeMinutes.ToString(),
                StatusToArabic(r.Status),
                r.EditReason ?? ""
            };
            for (int ci = 0; ci < cells.Length; ci++)
            {
                var align = (ci == 0 || (ci >= 2 && ci <= 8)) ? TextAlignment.Center : TextAlignment.Right;
                tr.Cells.Add(new TableCell(new Paragraph(new Run(cells[ci]))
                {
                    Margin = new Thickness(3, 4.5, 3, 4.5),
                    Foreground = Brushes.Black,
                    TextAlignment = align
                })
                {
                    BorderBrush = borderBrush,
                    BorderThickness = new Thickness(0, 0, 0, 0.5)
                });
            }
            bodyGroup.Rows.Add(tr);
        }
        table.RowGroups.Add(bodyGroup);
        doc.Blocks.Add(table);

        return doc;
    }

    private static string StatusToArabic(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "حضور",
        AttendanceStatus.Absent => "غياب",
        AttendanceStatus.MissingPunch => "نقص بصمة",
        AttendanceStatus.WeeklyOff => "إجازة أسبوعية",
        AttendanceStatus.Leave => "إجازة",
        AttendanceStatus.Holiday => "عطلة رسمية",
        _ => status.ToString()
    };
}
