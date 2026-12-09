using System.Collections.ObjectModel;
using System.Windows.Input;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Desktop.ViewModels;

public class EmployeesViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly Action? _onEmployeesRegistered;
    private readonly Action<int>? _onEmployeeSaved;

    public ObservableCollection<Employee> Employees { get; } = new();
    public ObservableCollection<Shift> Shifts { get; } = new();
    public ObservableCollection<PayrollPolicy> Policies { get; } = new();
    public ObservableCollection<int> UnregisteredCodes { get; } = new();

    public bool IsAdmin => _auth.IsAdmin;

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

    public EmployeesViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        AuthService auth,
        Action<string> setStatus,
        Action? onEmployeesRegistered = null,
        Action<int>? onEmployeeSaved = null)
    {
        _dbFactory = dbFactory;
        _auth = auth;
        _setStatus = setStatus;
        _onEmployeesRegistered = onEmployeesRegistered;
        _onEmployeeSaved = onEmployeeSaved;

        _auth.AuthStateChanged += OnAuthStateChanged;

        NewEmployeeCommand = new RelayCommand(_ => ResetForm());
        SaveEmployeeCommand = new RelayCommand(_ => SaveEmployee());
        ToggleActiveCommand = new RelayCommand(_ => ToggleActive(), _ => SelectedEmployee != null);
        DeleteEmployeeCommand = new RelayCommand(_ => DeleteEmployee(), _ => SelectedEmployee != null);
        QuickRegisterCodeCommand = new RelayCommand(p => { if (p is int code) QuickRegisterCode(code); });
        QuickRegisterAllCommand = new RelayCommand(_ => QuickRegisterAllCodes(), _ => UnregisteredCodes.Count > 0);
        RefreshCommand = new RelayCommand(_ => LoadData());

        LoadData();
    }

    private void OnAuthStateChanged() => OnPropertyChanged(nameof(IsAdmin));

    public void Dispose()
    {
        _auth.AuthStateChanged -= OnAuthStateChanged;
    }

    public void LoadData()
    {
        using (var db = _dbFactory.CreateDbContext())
        {
            Shifts.Clear();
            foreach (var s in db.Shifts.AsNoTracking().OrderBy(x => x.Id).ToList())
                Shifts.Add(s);

            Policies.Clear();
            foreach (var p in db.PayrollPolicies.AsNoTracking().OrderBy(x => x.Id).ToList())
                Policies.Add(p);
        }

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
        using var db = _dbFactory.CreateDbContext();
        var query = db.Employees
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

        foreach (var emp in query.OrderBy(e => e.DeviceUserId).ToList())
            Employees.Add(emp);
    }

    private void LoadUnregisteredCodes()
    {
        UnregisteredCodes.Clear();
        using var db = _dbFactory.CreateDbContext();
        var registeredIds = db.Employees.AsNoTracking().Select(e => e.DeviceUserId).ToHashSet();
        var punchIds = db.RawPunchLogs.AsNoTracking().Select(p => p.DeviceUserId).Distinct().ToList();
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

        using var db = _dbFactory.CreateDbContext();
        var nextCode = db.Employees.AsNoTracking().Any() ? db.Employees.AsNoTracking().Max(e => e.DeviceUserId) + 1 : 1;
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
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("إضافة وتعديل بيانات الموظفين متاحة لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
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
        if (BaseSalary < 0)
        {
            AppDialog.ShowWarning("الراتب الأساسي لا يمكن أن يكون قيمة سالبة.");
            return;
        }
        if (SelectedShift == null || SelectedPolicy == null)
        {
            AppDialog.ShowWarning("يرجى اختيار الوردية وسياسة الراتب.");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        int currentId = _editingId ?? 0;
        var duplicate = db.Employees.Any(e => e.DeviceUserId == DeviceUserId && e.Id != currentId);
        if (duplicate)
        {
            AppDialog.ShowWarning($"كود البصمة ({DeviceUserId}) مسجل بالفعل لموظف آخر.", "تكرار الكود");
            return;
        }

        Employee entity;
        if (_editingId.HasValue)
        {
            var existing = db.Employees.FirstOrDefault(e => e.Id == _editingId.Value);
            if (existing == null)
            {
                AppDialog.ShowWarning("لم يعد الموظف موجوداً في قاعدة البيانات.");
                LoadData();
                return;
            }
            entity = existing;
        }
        else
        {
            entity = new Employee();
            db.Employees.Add(entity);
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

        db.SaveChanges();
        int savedEmployeeId = entity.Id;
        _setStatus($"تم حفظ بيانات الموظف: {entity.ArabicName} (كود {entity.DeviceUserId}).");
        LoadData();
        ResetForm();
        _onEmployeeSaved?.Invoke(savedEmployeeId);
    }

    private void ToggleActive()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تفعيل أو إيقاف الموظفين متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (SelectedEmployee == null) return;

        using var db = _dbFactory.CreateDbContext();
        var entity = db.Employees.FirstOrDefault(e => e.Id == SelectedEmployee.Id);
        if (entity == null) return;

        entity.IsActive = !entity.IsActive;
        db.SaveChanges();
        _setStatus(entity.IsActive
            ? $"تم تفعيل الموظف: {entity.ArabicName}"
            : $"تم إيقاف الموظف: {entity.ArabicName}");
        LoadData();
    }

    private void DeleteEmployee()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف الموظفين متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (SelectedEmployee == null) return;
        var targetName = SelectedEmployee.ArabicName;
        var targetCode = SelectedEmployee.DeviceUserId;
        var targetId = SelectedEmployee.Id;

        if (!AppDialog.Confirm(
            $"هل أنت متأكد من حذف الموظف:\n{targetName} (كود {targetCode})؟\nسيتم حذف سجلات حضوره وإجازاته وبنوده المالية المحسوبة مع بقاء البصمات الخام.",
            "تأكيد حذف موظف",
            isDanger: true))
            return;

        using var db = _dbFactory.CreateDbContext();
        var entity = db.Employees.FirstOrDefault(e => e.Id == targetId);
        if (entity == null) return;

        var att = db.DailyAttendances.Where(a => a.EmployeeId == targetId);
        db.DailyAttendances.RemoveRange(att);
        var leaves = db.LeaveRecords.Where(l => l.EmployeeId == targetId);
        db.LeaveRecords.RemoveRange(leaves);
        var adjustments = db.SalaryAdjustments.Where(s => s.EmployeeId == targetId);
        db.SalaryAdjustments.RemoveRange(adjustments);
        db.Employees.Remove(entity);

        db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "حذف موظف",
            Details = $"{targetName} (كود {targetCode})"
        });
        db.SaveChanges();

        _setStatus($"تم حذف الموظف: {targetName} (كود {targetCode}).");
        LoadData();
        ResetForm();
    }

    private void QuickRegisterCode(int code)
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعريف الموظفين متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        using (var db = _dbFactory.CreateDbContext())
        {
            var defaultShift = db.Shifts.AsNoTracking().FirstOrDefault();
            var defaultPolicy = db.PayrollPolicies.AsNoTracking().FirstOrDefault();
            if (defaultShift == null || defaultPolicy == null) return;

            if (db.Employees.Any(e => e.DeviceUserId == code))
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
                SalaryPeriod = defaultPolicy.SalaryPeriod,
                WorkingDaysPerPeriod = Math.Max(1, defaultPolicy.WorkingDaysPerPeriod),
                CalculationMethod = defaultPolicy.CalculationMethod,
                ShiftId = defaultShift.Id,
                PayrollPolicyId = defaultPolicy.Id
            };

            db.Employees.Add(emp);
            db.SaveChanges();
        }

        _onEmployeesRegistered?.Invoke();
        _setStatus($"تم تعريف كود البصمة ({code}) تلقائياً. يمكنك تعديل الاسم والراتب الآن.");
        LoadData();
        var created = Employees.FirstOrDefault(e => e.DeviceUserId == code);
        if (created != null)
            SelectedEmployee = created;
    }

    private void QuickRegisterAllCodes()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعريف الموظفين متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        int added = 0;
        using (var db = _dbFactory.CreateDbContext())
        {
            var defaultShift = db.Shifts.AsNoTracking().FirstOrDefault();
            var defaultPolicy = db.PayrollPolicies.AsNoTracking().FirstOrDefault();
            if (defaultShift == null || defaultPolicy == null) return;

            var existingIds = db.Employees.AsNoTracking().Select(e => e.DeviceUserId).ToHashSet();
            foreach (var code in UnregisteredCodes.ToList())
            {
                if (existingIds.Contains(code)) continue;
                db.Employees.Add(new Employee
                {
                    DeviceUserId = code,
                    ArabicName = $"موظف {code}",
                    EnglishDeviceName = $"Emp {code}",
                    Department = "عام",
                    JobTitle = "موظف",
                    IsActive = true,
                    SalaryPeriod = defaultPolicy.SalaryPeriod,
                    WorkingDaysPerPeriod = Math.Max(1, defaultPolicy.WorkingDaysPerPeriod),
                    CalculationMethod = defaultPolicy.CalculationMethod,
                    ShiftId = defaultShift.Id,
                    PayrollPolicyId = defaultPolicy.Id
                });
                added++;
            }

            if (added > 0)
                db.SaveChanges();
        }

        if (added > 0)
        {
            _onEmployeesRegistered?.Invoke();
            _setStatus($"تم تعريف {added} موظف من الأكواد غير المسجلة وحساب حضورهم بنجاح.");
            LoadData();
        }
    }
}
