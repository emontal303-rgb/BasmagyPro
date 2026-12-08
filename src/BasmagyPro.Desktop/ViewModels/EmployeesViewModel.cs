using System.Collections.ObjectModel;
using System.Windows.Input;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Desktop.ViewModels;

public class EmployeesViewModel : ViewModelBase
{
    private readonly BasmagyDbContext _db;
    private readonly Action<string> _setStatus;
    private readonly Action? _onEmployeesRegistered;

    public ObservableCollection<Employee> Employees { get; } = new();
    public ObservableCollection<Shift> Shifts { get; } = new();
    public ObservableCollection<PayrollPolicy> Policies { get; } = new();
    public ObservableCollection<int> UnregisteredCodes { get; } = new();

    private Employee? _selectedEmployee;
    public Employee? SelectedEmployee
    {
        get => _selectedEmployee;
        set
        {
            if (SetProperty(ref _selectedEmployee, value) && value != null)
                LoadIntoForm(value);
        }
    }

    private int? _editingId;
    public bool IsEditing => _editingId.HasValue;
    public string FormTitle => IsEditing ? "تعديل بيانات موظف" : "إضافة موظف جديد";

    private int _deviceUserId;
    public int DeviceUserId { get => _deviceUserId; set => SetProperty(ref _deviceUserId, value); }

    private string _arabicName = string.Empty;
    public string ArabicName { get => _arabicName; set => SetProperty(ref _arabicName, value); }

    private string _englishDeviceName = string.Empty;
    public string EnglishDeviceName { get => _englishDeviceName; set => SetProperty(ref _englishDeviceName, value); }

    private string _department = "عام";
    public string Department { get => _department; set => SetProperty(ref _department, value); }

    private string _jobTitle = "موظف";
    public string JobTitle { get => _jobTitle; set => SetProperty(ref _jobTitle, value); }

    private string _phone = string.Empty;
    public string Phone { get => _phone; set => SetProperty(ref _phone, value); }

    private bool _isActive = true;
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }

    private decimal _baseSalary;
    public decimal BaseSalary { get => _baseSalary; set => SetProperty(ref _baseSalary, value); }

    private Shift? _selectedShift;
    public Shift? SelectedShift { get => _selectedShift; set => SetProperty(ref _selectedShift, value); }

    private PayrollPolicy? _selectedPolicy;
    public PayrollPolicy? SelectedPolicy { get => _selectedPolicy; set => SetProperty(ref _selectedPolicy, value); }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
                LoadEmployeesOnly();
        }
    }

    public bool HasUnregisteredCodes => UnregisteredCodes.Count > 0;

    public ICommand NewEmployeeCommand { get; }
    public ICommand SaveEmployeeCommand { get; }
    public ICommand ToggleActiveCommand { get; }
    public ICommand DeleteEmployeeCommand { get; }
    public ICommand QuickRegisterCodeCommand { get; }
    public ICommand QuickRegisterAllCommand { get; }
    public ICommand RefreshCommand { get; }

    public EmployeesViewModel(BasmagyDbContext db, Action<string> setStatus, Action? onEmployeesRegistered = null)
    {
        _db = db;
        _setStatus = setStatus;
        _onEmployeesRegistered = onEmployeesRegistered;

        NewEmployeeCommand = new RelayCommand(_ => ResetForm());
        SaveEmployeeCommand = new RelayCommand(_ => SaveEmployee());
        ToggleActiveCommand = new RelayCommand(_ => ToggleActive(), _ => SelectedEmployee != null);
        DeleteEmployeeCommand = new RelayCommand(_ => DeleteEmployee(), _ => SelectedEmployee != null);
        QuickRegisterCodeCommand = new RelayCommand(p => { if (p is int code) QuickRegisterCode(code); });
        QuickRegisterAllCommand = new RelayCommand(_ => QuickRegisterAllCodes(), _ => UnregisteredCodes.Count > 0);
        RefreshCommand = new RelayCommand(_ => LoadData());

        LoadData();
    }

    public void LoadData()
    {
        Shifts.Clear();
        foreach (var s in _db.Shifts.AsNoTracking().OrderBy(x => x.Id))
            Shifts.Add(s);

        Policies.Clear();
        foreach (var p in _db.PayrollPolicies.AsNoTracking().OrderBy(x => x.Id))
            Policies.Add(p);

        LoadEmployeesOnly();
        LoadUnregisteredCodes();

        if (!IsEditing)
            ResetForm();
    }

    public void SelectEmployeeById(int employeeId)
    {
        LoadData();
        var match = Employees.FirstOrDefault(e => e.Id == employeeId);
        if (match != null)
            SelectedEmployee = match;
    }

    private void LoadEmployeesOnly()
    {
        Employees.Clear();
        var query = _db.Employees
            .Include(e => e.Shift)
            .Include(e => e.PayrollPolicy)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(e =>
                e.ArabicName.Contains(term) ||
                e.EnglishDeviceName.Contains(term) ||
                e.Department.Contains(term) ||
                e.DeviceUserId.ToString().Contains(term));
        }

        foreach (var emp in query.OrderBy(e => e.DeviceUserId))
            Employees.Add(emp);
    }

    private void LoadUnregisteredCodes()
    {
        UnregisteredCodes.Clear();
        var registeredIds = _db.Employees.Select(e => e.DeviceUserId).ToHashSet();
        var punchIds = _db.RawPunchLogs.Select(p => p.DeviceUserId).Distinct().ToList();
        foreach (var id in punchIds.Where(id => !registeredIds.Contains(id)).OrderBy(id => id))
            UnregisteredCodes.Add(id);

        OnPropertyChanged(nameof(HasUnregisteredCodes));
    }

    private void LoadIntoForm(Employee emp)
    {
        _editingId = emp.Id;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));

        DeviceUserId = emp.DeviceUserId;
        ArabicName = emp.ArabicName;
        EnglishDeviceName = emp.EnglishDeviceName;
        Department = emp.Department;
        JobTitle = emp.JobTitle;
        Phone = emp.Phone;
        IsActive = emp.IsActive;
        BaseSalary = emp.BaseSalary;
        SelectedShift = Shifts.FirstOrDefault(s => s.Id == emp.ShiftId) ?? Shifts.FirstOrDefault();
        SelectedPolicy = Policies.FirstOrDefault(p => p.Id == emp.PayrollPolicyId) ?? Policies.FirstOrDefault();
    }

    private void ResetForm()
    {
        _editingId = null;
        _selectedEmployee = null;
        OnPropertyChanged(nameof(SelectedEmployee));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));

        var nextCode = _db.Employees.Any() ? _db.Employees.Max(e => e.DeviceUserId) + 1 : 1;
        DeviceUserId = nextCode;
        ArabicName = string.Empty;
        EnglishDeviceName = string.Empty;
        Department = "عام";
        JobTitle = "موظف";
        Phone = string.Empty;
        IsActive = true;
        BaseSalary = 0;
        SelectedShift = Shifts.FirstOrDefault();
        SelectedPolicy = Policies.FirstOrDefault();
    }

    private void SaveEmployee()
    {
        if (DeviceUserId <= 0)
        {
            AppDialog.ShowWarning("يرجى إدخال كود بصمة صحيح أكبر من الصفر.");
            return;
        }
        if (string.IsNullOrWhiteSpace(ArabicName))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم الموظف بالعربية.");
            return;
        }
        if (SelectedShift == null || SelectedPolicy == null)
        {
            AppDialog.ShowWarning("يرجى اختيار الوردية وسياسة الراتب.");
            return;
        }

        int currentId = _editingId ?? 0;
        var duplicate = _db.Employees.Any(e => e.DeviceUserId == DeviceUserId && e.Id != currentId);
        if (duplicate)
        {
            AppDialog.ShowWarning($"كود البصمة ({DeviceUserId}) مسجل بالفعل لموظف آخر.", "تكرار الكود");
            return;
        }

        Employee entity;
        if (_editingId.HasValue)
        {
            entity = _db.Employees.First(e => e.Id == _editingId.Value);
        }
        else
        {
            entity = new Employee();
            _db.Employees.Add(entity);
        }

        entity.DeviceUserId = DeviceUserId;
        entity.ArabicName = ArabicName.Trim();
        entity.EnglishDeviceName = string.IsNullOrWhiteSpace(EnglishDeviceName) ? $"Emp {DeviceUserId}" : EnglishDeviceName.Trim();
        entity.Department = string.IsNullOrWhiteSpace(Department) ? "عام" : Department.Trim();
        entity.JobTitle = string.IsNullOrWhiteSpace(JobTitle) ? "موظف" : JobTitle.Trim();
        entity.Phone = Phone.Trim();
        entity.IsActive = IsActive;
        entity.SalaryPeriod = SelectedPolicy.SalaryPeriod;
        entity.BaseSalary = BaseSalary;
        entity.WorkingDaysPerPeriod = Math.Max(1, SelectedPolicy.WorkingDaysPerPeriod);
        entity.CalculationMethod = SelectedPolicy.CalculationMethod;
        entity.ShiftId = SelectedShift.Id;
        entity.PayrollPolicyId = SelectedPolicy.Id;

        _db.SaveChanges();
        _setStatus($"تم حفظ بيانات الموظف: {entity.ArabicName} (كود {entity.DeviceUserId}).");
        LoadData();
        ResetForm();
    }

    private void ToggleActive()
    {
        if (SelectedEmployee == null) return;
        var entity = _db.Employees.FirstOrDefault(e => e.Id == SelectedEmployee.Id);
        if (entity == null) return;

        entity.IsActive = !entity.IsActive;
        _db.SaveChanges();
        _setStatus(entity.IsActive
            ? $"تم تفعيل الموظف: {entity.ArabicName}"
            : $"تم إيقاف الموظف: {entity.ArabicName}");
        LoadData();
    }

    private void DeleteEmployee()
    {
        if (SelectedEmployee == null) return;
        var targetName = SelectedEmployee.ArabicName;
        var targetCode = SelectedEmployee.DeviceUserId;
        var targetId = SelectedEmployee.Id;

        if (!AppDialog.Confirm(
            $"هل أنت متأكد من حذف الموظف:\n{targetName} (كود {targetCode})؟\nسيتم حذف سجلات حضوره وإجازاته المحسوبة فقط مع بقاء البصمات الخام.",
            "تأكيد حذف موظف",
            isDanger: true))
            return;

        var entity = _db.Employees.FirstOrDefault(e => e.Id == targetId);
        if (entity == null) return;

        var att = _db.DailyAttendances.Where(a => a.EmployeeId == targetId);
        _db.DailyAttendances.RemoveRange(att);
        var leaves = _db.LeaveRecords.Where(l => l.EmployeeId == targetId);
        _db.LeaveRecords.RemoveRange(leaves);
        _db.Employees.Remove(entity);

        _db.AuditLogs.Add(new AuditLog
        {
            Action = "حذف موظف",
            Details = $"{targetName} (كود {targetCode})"
        });
        _db.SaveChanges();

        _setStatus($"تم حذف الموظف: {targetName} (كود {targetCode}).");
        LoadData();
        ResetForm();
    }

    private void QuickRegisterCode(int code)
    {
        var defaultShift = _db.Shifts.FirstOrDefault();
        var defaultPolicy = _db.PayrollPolicies.FirstOrDefault();
        if (defaultShift == null || defaultPolicy == null) return;

        if (_db.Employees.Any(e => e.DeviceUserId == code))
        {
            LoadUnregisteredCodes();
            return;
        }

        var emp = new Employee
        {
            DeviceUserId = code,
            ArabicName = $"موظف {code}",
            EnglishDeviceName = $"Emp {code}",
            Department = "عام",
            JobTitle = "موظف",
            IsActive = true,
            SalaryPeriod = SalaryPeriod.Monthly,
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            ShiftId = defaultShift.Id,
            PayrollPolicyId = defaultPolicy.Id
        };

        _db.Employees.Add(emp);
        _db.SaveChanges();
        _onEmployeesRegistered?.Invoke();
        _setStatus($"تم تعريف كود البصمة ({code}) تلقائياً. يمكنك تعديل الاسم والراتب الآن.");
        LoadData();
        var created = Employees.FirstOrDefault(e => e.DeviceUserId == code);
        if (created != null)
            SelectedEmployee = created;
    }

    private void QuickRegisterAllCodes()
    {
        var defaultShift = _db.Shifts.FirstOrDefault();
        var defaultPolicy = _db.PayrollPolicies.FirstOrDefault();
        if (defaultShift == null || defaultPolicy == null) return;

        var existingIds = _db.Employees.Select(e => e.DeviceUserId).ToHashSet();
        int added = 0;
        foreach (var code in UnregisteredCodes.ToList())
        {
            if (existingIds.Contains(code)) continue;
            _db.Employees.Add(new Employee
            {
                DeviceUserId = code,
                ArabicName = $"موظف {code}",
                EnglishDeviceName = $"Emp {code}",
                Department = "عام",
                JobTitle = "موظف",
                IsActive = true,
                SalaryPeriod = SalaryPeriod.Monthly,
                WorkingDaysPerPeriod = 26,
                CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
                ShiftId = defaultShift.Id,
                PayrollPolicyId = defaultPolicy.Id
            });
            added++;
        }

        if (added > 0)
        {
            _db.SaveChanges();
            _onEmployeesRegistered?.Invoke();
            _setStatus($"تم تعريف {added} موظف من الأكواد غير المسجلة وحساب حضورهم بنجاح.");
            LoadData();
        }
    }
}
