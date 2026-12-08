using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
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
    public string Notes { get; set; } = string.Empty;
}

public class AttendanceViewModel : ViewModelBase
{
    private readonly BasmagyDbContext _db;
    private readonly AttendanceEngine _engine;
    private readonly ExcelReportService _excelService;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private bool _isDirty = true;

    public ObservableCollection<DailyAttendance> Records { get; } = new();
    public ICollectionView GroupedRecords { get; }
    public ObservableCollection<Employee> Employees { get; } = new();
    public ObservableCollection<LeaveDisplayItem> Leaves { get; } = new();
    public ObservableCollection<AdjustmentDisplayItem> Adjustments { get; } = new();
    public ObservableCollection<OfficialHoliday> Holidays { get; } = new();

    public Array LeaveTypes => Enum.GetValues(typeof(LeaveType));
    public Array AdjustmentTypes => Enum.GetValues(typeof(AdjustmentType));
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
    public AdjustmentType SelectedAdjustmentType { get => _selectedAdjustmentType; set => SetProperty(ref _selectedAdjustmentType, value); }

    private decimal _adjustmentAmount;
    public decimal AdjustmentAmount { get => _adjustmentAmount; set => SetProperty(ref _adjustmentAmount, value); }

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
    public ICommand AddLeaveCommand { get; }
    public ICommand DeleteLeaveCommand { get; }
    public ICommand AddHolidayCommand { get; }
    public ICommand DeleteHolidayCommand { get; }
    public ICommand AddAdjustmentCommand { get; }
    public ICommand DeleteAdjustmentCommand { get; }

    public event Action? RecordsUpdated;

    public AttendanceViewModel(
        BasmagyDbContext db,
        AttendanceEngine engine,
        ExcelReportService excelService,
        AuthService auth,
        Action<string> setStatus)
    {
        _db = db;
        _engine = engine;
        _excelService = excelService;
        _auth = auth;
        _setStatus = setStatus;

        _auth.AuthStateChanged += () => OnPropertyChanged(nameof(IsAdmin));

        GroupedRecords = CollectionViewSource.GetDefaultView(Records);
        GroupedRecords.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DailyAttendance.WorkDate)));

        CalculateAttendanceCommand = new RelayCommand(_ => CalculateAttendance());
        FilterCommand = new RelayCommand(_ => { LoadRecords(); LoadLeaves(); LoadAdjustments(); });
        ThisWeekCommand = new RelayCommand(_ => ApplyDateRange(DateRangeHelper.GetCurrentWorkWeek()));
        ThisMonthCommand = new RelayCommand(_ => ApplyDateRange(DateRangeHelper.GetCurrentMonth()));
        ClearEmployeeFilterCommand = new RelayCommand(_ => { FilterEmployee = null; LoadRecords(); });
        EditSelectedCommand = new RelayCommand(_ => EditSelected(), _ => SelectedRecord != null);
        DeleteRecordsInRangeCommand = new RelayCommand(_ => DeleteRecordsInRange());
        ExportAttendanceExcelCommand = new RelayCommand(_ => ExportAttendanceExcel(), _ => Records.Count > 0);
        AddLeaveCommand = new RelayCommand(_ => AddLeave());
        DeleteLeaveCommand = new RelayCommand(p => { if (p is LeaveDisplayItem item) DeleteLeave(item); });
        AddHolidayCommand = new RelayCommand(_ => AddHoliday());
        DeleteHolidayCommand = new RelayCommand(p => { if (p is OfficialHoliday h) DeleteHoliday(h); });
        AddAdjustmentCommand = new RelayCommand(_ => AddAdjustment());
        DeleteAdjustmentCommand = new RelayCommand(p => { if (p is AdjustmentDisplayItem item) DeleteAdjustment(item); });

        LoadData();
    }

    public void MarkDirty() => _isDirty = true;

    public void EnsureLoaded()
    {
        if (_isDirty)
            LoadData();
    }

    public void LoadData()
    {
        _isDirty = false;
        var empList = _db.Employees.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.DeviceUserId).ToList();
        Employees.Clear();
        foreach (var emp in empList)
            Employees.Add(emp);

        if (LeaveEmployee == null && Employees.Count > 0)
            LeaveEmployee = Employees[0];
        if (AdjustmentEmployee == null && Employees.Count > 0)
            AdjustmentEmployee = Employees[0];

        LoadRecords();
        LoadLeaves();
        LoadAdjustments();
        LoadHolidays();
    }

    private void LoadAdjustments()
    {
        Adjustments.Clear();
        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        var empMap = _db.Employees.AsNoTracking().ToDictionary(e => e.Id, e => e.ArabicName);

        foreach (var a in _db.SalaryAdjustments.AsNoTracking().Where(x => x.Date >= from && x.Date <= to).OrderByDescending(x => x.Date))
        {
            Adjustments.Add(new AdjustmentDisplayItem
            {
                Id = a.Id,
                EmployeeName = empMap.GetValueOrDefault(a.EmployeeId, $"#{a.EmployeeId}"),
                Date = a.Date,
                Type = a.Type,
                Amount = a.Amount,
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

        _db.SalaryAdjustments.Add(new SalaryAdjustment
        {
            EmployeeId = AdjustmentEmployee.Id,
            Date = DateOnly.FromDateTime(AdjustmentDate),
            Type = SelectedAdjustmentType,
            Amount = AdjustmentAmount,
            Notes = AdjustmentNotes.Trim()
        });
        _db.SaveChanges();

        AdjustmentAmount = 0;
        AdjustmentNotes = string.Empty;
        LoadAdjustments();
        _setStatus($"تم تسجيل بند مالي للموظف {AdjustmentEmployee.ArabicName}.");
    }

    private void DeleteAdjustment(AdjustmentDisplayItem item)
    {
        if (!_auth.IsAdmin) return;
        var entity = _db.SalaryAdjustments.FirstOrDefault(a => a.Id == item.Id);
        if (entity == null) return;
        _db.SalaryAdjustments.Remove(entity);
        _db.SaveChanges();
        LoadAdjustments();
        _setStatus("تم حذف البند المالي بنجاح.");
    }

    private void LoadHolidays()
    {
        Holidays.Clear();
        foreach (var h in _db.OfficialHolidays.AsNoTracking().OrderByDescending(x => x.Date))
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

        var query = _db.DailyAttendances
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
        var from = DateOnly.FromDateTime(FromDate);
        var to = DateOnly.FromDateTime(ToDate);
        var empMap = _db.Employees.AsNoTracking().ToDictionary(e => e.Id, e => e.ArabicName);

        var list = _db.LeaveRecords
            .AsNoTracking()
            .Where(l => l.Date >= from && l.Date <= to)
            .OrderByDescending(l => l.Date)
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

        var employees = _db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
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
        var rawPunches = _db.RawPunchLogs
            .AsNoTracking()
            .Where(p => p.Timestamp >= minTs && p.Timestamp <= maxTs)
            .ToList();

        var leaves = _db.LeaveRecords
            .AsNoTracking()
            .Where(l => l.Date >= from && l.Date <= to)
            .ToList();

        var holidays = _db.OfficialHolidays
            .AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .ToList();

        int updatedCount = 0;
        foreach (var emp in employees)
        {
            if (emp.Shift == null || emp.PayrollPolicy == null) continue;
            var calculated = _engine.CalculateRange(emp, emp.Shift, emp.PayrollPolicy, rawPunches, leaves, from, to, holidays);

            var existingMap = _db.DailyAttendances
                .Where(a => a.EmployeeId == emp.Id && a.WorkDate >= from && a.WorkDate <= to)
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
                    _db.DailyAttendances.Add(item);
                }
                updatedCount++;
            }
        }

        _db.SaveChanges();
        LoadRecords();
        _setStatus($"تم حساب الحضور للفترة ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}) — {updatedCount} سجل.");
    }

    private void EditSelected()
    {
        if (SelectedRecord == null) return;

        var dialog = new EditAttendanceDialog(SelectedRecord)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        if (dialog.ShowDialog() != true) return;

        var entity = _db.DailyAttendances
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

        if (newIn.HasValue && newOut.HasValue && newOut.Value < newIn.Value)
            newOut = newOut.Value.AddDays(1);

        entity.CheckIn = newIn;
        entity.CheckOut = newOut;
        entity.Status = dialog.SelectedStatus;
        entity.IsManuallyEdited = true;
        entity.EditReason = dialog.EditReason;

        if (newIn.HasValue && newOut.HasValue && entity.Employee?.Shift != null && entity.Employee.PayrollPolicy != null)
        {
            var shift = entity.Employee.Shift;
            var policy = entity.Employee.PayrollPolicy;
            entity.WorkedMinutes = (int)Math.Max(0, (newOut.Value - newIn.Value).TotalMinutes);

            var expectedStart = entity.WorkDate.ToDateTime(TimeOnly.FromTimeSpan(shift.StartTime));
            var lateDiff = (int)(newIn.Value - expectedStart).TotalMinutes;
            entity.LateMinutes = lateDiff > shift.GracePeriodMinutes ? lateDiff : 0;

            var expectedEnd = entity.WorkDate.ToDateTime(TimeOnly.FromTimeSpan(shift.EndTime));
            if (shift.EndTime < shift.StartTime) expectedEnd = expectedEnd.AddDays(1);
            var earlyDiff = (int)(expectedEnd - newOut.Value).TotalMinutes;
            entity.EarlyLeaveMinutes = earlyDiff > 0 ? earlyDiff : 0;

            var otDiff = (int)(newOut.Value - expectedEnd).TotalMinutes;
            entity.OvertimeMinutes = otDiff >= policy.OvertimeMinThresholdMinutes ? otDiff : 0;
        }
        else
        {
            entity.WorkedMinutes = 0;
            entity.LateMinutes = 0;
            entity.EarlyLeaveMinutes = 0;
            entity.OvertimeMinutes = 0;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "تعديل بصمة يدوي",
            Details = $"الموظف: {entity.Employee?.ArabicName} | التاريخ: {entity.WorkDate:yyyy-MM-dd} | السبب: {dialog.EditReason}"
        });

        _db.SaveChanges();
        LoadRecords();
        _setStatus($"تم حفظ التعديل اليدوي لبصمة {entity.Employee?.ArabicName} وتسجيله في سجل المراجعة.");
    }

    private void AddLeave()
    {
        if (LeaveEmployee == null)
        {
            AppDialog.ShowWarning("يرجى اختيار الموظف.");
            return;
        }

        var date = DateOnly.FromDateTime(LeaveDate);
        _db.LeaveRecords.Add(new LeaveRecord
        {
            EmployeeId = LeaveEmployee.Id,
            Date = date,
            Type = SelectedLeaveType,
            PermissionMinutes = SelectedLeaveType == LeaveType.Permission ? Math.Max(0, PermissionMinutes) : 0,
            Notes = LeaveNotes.Trim()
        });
        _db.SaveChanges();

        LeaveNotes = string.Empty;
        PermissionMinutes = 0;
        RecalculateEmployeeDate(LeaveEmployee.Id, date);
        LoadLeaves();
        LoadRecords();
        _setStatus($"تم تسجيل إجازة/إذن للموظف {LeaveEmployee.ArabicName} بتاريخ {date:yyyy-MM-dd} وتحديث سجل الحضور.");
    }

    private void DeleteLeave(LeaveDisplayItem item)
    {
        var entity = _db.LeaveRecords.FirstOrDefault(l => l.Id == item.Id);
        if (entity == null) return;
        int empId = entity.EmployeeId;
        var date = entity.Date;
        _db.LeaveRecords.Remove(entity);
        _db.SaveChanges();
        RecalculateEmployeeDate(empId, date);
        LoadLeaves();
        LoadRecords();
        _setStatus("تم حذف سجل الإجازة وتحديث سجل الحضور.");
    }

    private void RecalculateEmployeeDate(int employeeId, DateOnly date)
    {
        var emp = _db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
            .FirstOrDefault(e => e.Id == employeeId);
        if (emp?.Shift == null || emp.PayrollPolicy == null) return;

        var existing = _db.DailyAttendances.FirstOrDefault(a => a.EmployeeId == employeeId && a.WorkDate == date);
        if (existing is { IsManuallyEdited: true }) return;

        var minTs = date.ToDateTime(TimeOnly.MinValue).AddDays(-1);
        var maxTs = date.ToDateTime(TimeOnly.MinValue).AddDays(2);
        var rawPunches = _db.RawPunchLogs
            .AsNoTracking()
            .Where(p => p.DeviceUserId == emp.DeviceUserId && p.Timestamp >= minTs && p.Timestamp <= maxTs)
            .ToList();
        var leaves = _db.LeaveRecords.AsNoTracking().Where(l => l.EmployeeId == employeeId && l.Date == date).ToList();
        var holidays = _db.OfficialHolidays.AsNoTracking().Where(h => h.Date == date).ToList();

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
            _db.DailyAttendances.Add(calculated);
        }
        _db.SaveChanges();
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

        var query = _db.DailyAttendances.Where(a => a.WorkDate >= from && a.WorkDate <= to);
        if (FilterEmployee != null)
            query = query.Where(a => a.EmployeeId == FilterEmployee.Id);

        var targets = query.ToList();
        if (targets.Count == 0)
        {
            AppDialog.ShowInfo("لا توجد سجلات حضور في الفترة المحددة للحذف.");
            return;
        }

        string scope = FilterEmployee != null
            ? $"للموظف: {FilterEmployee.ArabicName}"
            : "لجميع الموظفين";

        if (!AppDialog.Confirm(
            $"هل أنت متأكد من حذف عدد ({targets.Count}) سجل حضور خلال الفترة من {from:yyyy-MM-dd} إلى {to:yyyy-MM-dd} ({scope})؟\n\nملاحظة: البصمات الخام الأصلية لن تُحذف ويمكنك إعادة الحساب لاحقاً.",
            "تأكيد حذف سجلات الحضور",
            isDanger: true))
            return;

        _db.DailyAttendances.RemoveRange(targets);
        _db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "حذف سجلات حضور",
            Details = $"تم حذف {targets.Count} سجل ({from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}) - {scope}"
        });
        _db.SaveChanges();

        LoadRecords();
        _setStatus($"تم حذف {targets.Count} سجل حضور للفترة المحددة بنجاح.");
    }

    private void AddHoliday()
    {
        if (string.IsNullOrWhiteSpace(HolidayName))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم العطلة الرسمية.");
            return;
        }
        var date = DateOnly.FromDateTime(HolidayDate);
        if (_db.OfficialHolidays.Any(h => h.Date == date))
        {
            AppDialog.ShowWarning($"التاريخ {date:yyyy-MM-dd} مسجل بالفعل كعطلة رسمية.");
            return;
        }

        _db.OfficialHolidays.Add(new OfficialHoliday
        {
            Date = date,
            Name = HolidayName.Trim()
        });
        _db.SaveChanges();
        HolidayName = string.Empty;
        LoadHolidays();
        _setStatus($"تمت إضافة عطلة رسمية بتاريخ {date:yyyy-MM-dd}. أعد حساب الحضور لتطبيقها.");
    }

    private void DeleteHoliday(OfficialHoliday item)
    {
        var entity = _db.OfficialHolidays.FirstOrDefault(h => h.Id == item.Id);
        if (entity == null) return;
        _db.OfficialHolidays.Remove(entity);
        _db.SaveChanges();
        LoadHolidays();
        _setStatus("تم حذف العطلة الرسمية.");
    }

    private void ExportAttendanceExcel()
    {
        var dlg = new SaveFileDialog
        {
            Title = "تصدير سجل الحضور والانصراف إلى Excel",
            InitialDirectory = AppPaths.ReportsFolder,
            FileName = $"Attendance_{FromDate:yyyyMMdd}_{ToDate:yyyyMMdd}.xlsx",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        var title = $"من {FromDate:yyyy-MM-dd} إلى {ToDate:yyyy-MM-dd}";
        _excelService.ExportAttendanceToExcel(Records, dlg.FileName, title);
        _setStatus($"تم تصدير سجل الحضور إلى Excel بنجاح: {dlg.FileName}");
        if (File.Exists(dlg.FileName))
            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
    }
}
