using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Desktop.ViewModels;

public class SlabRuleItem : ViewModelBase
{
    private int _index = 1;
    public int Index
    {
        get => _index;
        set
        {
            if (SetProperty(ref _index, value))
                OnPropertyChanged(nameof(DisplayTitle));
        }
    }

    public string DisplayTitle => $"شريحة {Index}";

    private int _maxMinutes = 30;
    public int MaxMinutes { get => _maxMinutes; set => SetProperty(ref _maxMinutes, value); }

    private SlabPenaltyUnit _penaltyUnit = SlabPenaltyUnit.Minutes;
    public SlabPenaltyUnit PenaltyUnit
    {
        get => _penaltyUnit;
        set
        {
            if (SetProperty(ref _penaltyUnit, value))
                OnPropertyChanged(nameof(ValueTooltip));
        }
    }

    private double _penaltyValue = 60;
    public double PenaltyValue { get => _penaltyValue; set => SetProperty(ref _penaltyValue, value); }

    public string ValueTooltip => PenaltyUnit switch
    {
        SlabPenaltyUnit.Minutes => "أدخل مدة الخصم بالدقائق (مثال: 60 أو 120)",
        SlabPenaltyUnit.Hours => "أدخل مدة الخصم بالساعات (مثال: 1 أو 2 أو 1.5)",
        SlabPenaltyUnit.Days => "أدخل مقدار الخصم بالأيام (مثال: 0.25 أو 0.5 أو 1)",
        _ => "قيمة الخصم"
    };
}

public class ShiftsAndPoliciesViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly Action<int>? _onShiftSaved;
    private readonly Action<int>? _onPolicySaved;

    public ObservableCollection<Shift> Shifts { get; } = new();
    public ObservableCollection<PayrollPolicy> Policies { get; } = new();
    public ObservableCollection<SlabRuleItem> LateSlabs { get; } = new();
    public ObservableCollection<SlabRuleItem> EarlyLeaveSlabs { get; } = new();

    public Array DaysOfWeek => Enum.GetValues(typeof(DayOfWeek));
    public Array SalaryPeriods => Enum.GetValues(typeof(SalaryPeriod));
    public Array CalculationMethods => Enum.GetValues(typeof(SalaryCalculationMethod));
    public Array DeductionModes => Enum.GetValues(typeof(DeductionMode));
    public Array PenaltyUnits => Enum.GetValues(typeof(SlabPenaltyUnit));
    public Array OvertimeUnits => Enum.GetValues(typeof(OvertimeUnit));

    public bool IsAdmin => _auth.IsAdmin;

    // --- Shift Form ---
    private int? _editingShiftId;
    public string ShiftFormTitle => _editingShiftId.HasValue ? "تعديل بيانات الوردية الحالية" : "إضافة وردية جديدة";
    private Shift? _selectedShift;
    public Shift? SelectedShift
    {
        get => _selectedShift;
        set
        {
            if (SetProperty(ref _selectedShift, value) && value != null)
                LoadShiftForm(value);
        }
    }

    private string _shiftName = "وردية جديدة";
    public string ShiftName { get => _shiftName; set => SetProperty(ref _shiftName, value); }

    private bool _suppressAutoHours;

    private string _startTimeText = "09:00";
    public string StartTimeText
    {
        get => _startTimeText;
        set
        {
            if (SetProperty(ref _startTimeText, value) && !_suppressAutoHours)
                RecalculateRequiredHours();
        }
    }

    private string _endTimeText = "17:00";
    public string EndTimeText
    {
        get => _endTimeText;
        set
        {
            if (SetProperty(ref _endTimeText, value) && !_suppressAutoHours)
                RecalculateRequiredHours();
        }
    }

    private string _cutoffTimeText = "06:00";
    public string CutoffTimeText { get => _cutoffTimeText; set => SetProperty(ref _cutoffTimeText, value); }

    private double _requiredDailyHours = 8.0;
    public double RequiredDailyHours { get => _requiredDailyHours; set => SetProperty(ref _requiredDailyHours, value); }

    private int _gracePeriodMinutes = 15;
    public int GracePeriodMinutes { get => _gracePeriodMinutes; set => SetProperty(ref _gracePeriodMinutes, value); }

    private int _earlyLeaveGracePeriodMinutes = 0;
    public int EarlyLeaveGracePeriodMinutes { get => _earlyLeaveGracePeriodMinutes; set => SetProperty(ref _earlyLeaveGracePeriodMinutes, value); }

    private DayOfWeek _weeklyOffDay = DayOfWeek.Friday;
    public DayOfWeek WeeklyOffDay { get => _weeklyOffDay; set => SetProperty(ref _weeklyOffDay, value); }

    // --- Policy Form ---
    private int? _editingPolicyId;
    public string PolicyFormTitle => _editingPolicyId.HasValue ? "تعديل بيانات السياسة الحالية" : "إضافة سياسة جديدة";
    private PayrollPolicy? _selectedPolicy;
    public PayrollPolicy? SelectedPolicy
    {
        get => _selectedPolicy;
        set
        {
            if (SetProperty(ref _selectedPolicy, value) && value != null)
                LoadPolicyForm(value);
        }
    }

    private string _policyName = "لائحة جديدة";
    public string PolicyName { get => _policyName; set => SetProperty(ref _policyName, value); }

    private SalaryPeriod _policySalaryPeriod = SalaryPeriod.Monthly;
    public SalaryPeriod PolicySalaryPeriod
    {
        get => _policySalaryPeriod;
        set
        {
            if (SetProperty(ref _policySalaryPeriod, value))
            {
                if (value == SalaryPeriod.Weekly && WorkingDaysPerPeriod == 26)
                    WorkingDaysPerPeriod = 6;
                else if (value == SalaryPeriod.Monthly && WorkingDaysPerPeriod == 6)
                    WorkingDaysPerPeriod = 26;
            }
        }
    }

    private int _workingDaysPerPeriod = 26;
    public int WorkingDaysPerPeriod { get => _workingDaysPerPeriod; set => SetProperty(ref _workingDaysPerPeriod, value); }

    private SalaryCalculationMethod _policyCalculationMethod = SalaryCalculationMethod.FixedWithDeductions;
    public SalaryCalculationMethod PolicyCalculationMethod
    {
        get => _policyCalculationMethod;
        set
        {
            if (SetProperty(ref _policyCalculationMethod, value))
            {
                OnPropertyChanged(nameof(IsFixedDeductionMethod));
                OnPropertyChanged(nameof(IsSlabsSectionActive));
                OnPropertyChanged(nameof(IsEarlyLeaveSlabsActive));
            }
        }
    }

    private DeductionMode _lateDeductionMode = DeductionMode.PerActualMinute;
    public DeductionMode LateDeductionMode
    {
        get => _lateDeductionMode;
        set
        {
            if (SetProperty(ref _lateDeductionMode, value))
                OnPropertyChanged(nameof(IsSlabsSectionActive));
        }
    }

    private DeductionMode _earlyLeaveDeductionMode = DeductionMode.PerActualMinute;
    public DeductionMode EarlyLeaveDeductionMode
    {
        get => _earlyLeaveDeductionMode;
        set
        {
            if (SetProperty(ref _earlyLeaveDeductionMode, value))
                OnPropertyChanged(nameof(IsEarlyLeaveSlabsActive));
        }
    }

    public bool IsFixedDeductionMethod => PolicyCalculationMethod == SalaryCalculationMethod.FixedWithDeductions;
    public bool IsSlabsSectionActive => IsFixedDeductionMethod && LateDeductionMode == DeductionMode.BySlabs;
    public bool IsEarlyLeaveSlabsActive => IsFixedDeductionMethod && EarlyLeaveDeductionMode == DeductionMode.BySlabs;

    private OvertimeUnit _overtimeUnit = OvertimeUnit.Hours;
    public OvertimeUnit OvertimeUnit
    {
        get => _overtimeUnit;
        set
        {
            if (SetProperty(ref _overtimeUnit, value))
                OnPropertyChanged(nameof(IsOvertimeMultiplierEnabled));
        }
    }

    public bool IsOvertimeMultiplierEnabled => OvertimeUnit == OvertimeUnit.Hours;

    private double _overtimeMultiplier = 1.5;
    public double OvertimeMultiplier { get => _overtimeMultiplier; set => SetProperty(ref _overtimeMultiplier, value); }

    private int _overtimeMinThresholdMinutes = 30;
    public int OvertimeMinThresholdMinutes { get => _overtimeMinThresholdMinutes; set => SetProperty(ref _overtimeMinThresholdMinutes, value); }

    private double _missingPunchPenaltyDays = 0.5;
    public double MissingPunchPenaltyDays { get => _missingPunchPenaltyDays; set => SetProperty(ref _missingPunchPenaltyDays, value); }

    private double _absentPenaltyDays = 1.0;
    public double AbsentPenaltyDays { get => _absentPenaltyDays; set => SetProperty(ref _absentPenaltyDays, value); }

    private int _slab1MaxMinutes = 30;
    public int Slab1MaxMinutes { get => _slab1MaxMinutes; set => SetProperty(ref _slab1MaxMinutes, value); }

    private double _slab1PenaltyDays = 0.25;
    public double Slab1PenaltyDays { get => _slab1PenaltyDays; set => SetProperty(ref _slab1PenaltyDays, value); }

    private int _slab2MaxMinutes = 60;
    public int Slab2MaxMinutes { get => _slab2MaxMinutes; set => SetProperty(ref _slab2MaxMinutes, value); }

    private double _slab2PenaltyDays = 0.5;
    public double Slab2PenaltyDays { get => _slab2PenaltyDays; set => SetProperty(ref _slab2PenaltyDays, value); }

    public ICommand NewShiftCommand { get; }
    public ICommand SaveShiftCommand { get; }
    public ICommand NewPolicyCommand { get; }
    public ICommand SavePolicyCommand { get; }
    public ICommand AddSlabCommand { get; }
    public ICommand RemoveSlabCommand { get; }
    public ICommand AddEarlyLeaveSlabCommand { get; }
    public ICommand RemoveEarlyLeaveSlabCommand { get; }

    public ShiftsAndPoliciesViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        AuthService auth,
        Action<string> setStatus,
        Action<int>? onShiftSaved = null,
        Action<int>? onPolicySaved = null)
    {
        _dbFactory = dbFactory;
        _auth = auth;
        _setStatus = setStatus;
        _onShiftSaved = onShiftSaved;
        _onPolicySaved = onPolicySaved;

        _auth.AuthStateChanged += OnAuthStateChanged;

        NewShiftCommand = new RelayCommand(_ => ResetShiftForm());
        SaveShiftCommand = new RelayCommand(_ => SaveShift());
        NewPolicyCommand = new RelayCommand(_ => ResetPolicyForm());
        SavePolicyCommand = new RelayCommand(_ => SavePolicy());
        AddSlabCommand = new RelayCommand(_ => AddSlabToCollection(LateSlabs, defaultMaxStep: 30));
        RemoveSlabCommand = new RelayCommand(p => RemoveSlabFromCollection(LateSlabs, p as SlabRuleItem));
        AddEarlyLeaveSlabCommand = new RelayCommand(_ => AddSlabToCollection(EarlyLeaveSlabs, defaultMaxStep: 60));
        RemoveEarlyLeaveSlabCommand = new RelayCommand(p => RemoveSlabFromCollection(EarlyLeaveSlabs, p as SlabRuleItem));

        LoadData();
    }

    private void OnAuthStateChanged() => OnPropertyChanged(nameof(IsAdmin));

    public void Dispose()
    {
        _auth.AuthStateChanged -= OnAuthStateChanged;
    }

    public void LoadData()
    {
        using var db = _dbFactory.CreateDbContext();
        Shifts.Clear();
        foreach (var s in db.Shifts.AsNoTracking().OrderBy(x => x.Id).ToList())
            Shifts.Add(s);

        Policies.Clear();
        foreach (var p in db.PayrollPolicies.AsNoTracking().OrderBy(x => x.Id).ToList())
            Policies.Add(p);

        if (Shifts.Count > 0 && !_editingShiftId.HasValue)
            SelectedShift = Shifts[0];
        if (Policies.Count > 0 && !_editingPolicyId.HasValue)
            SelectedPolicy = Policies[0];
    }

    private void RecalculateRequiredHours()
    {
        if (!TimeSpan.TryParse(StartTimeText?.Trim(), out var start) ||
            !TimeSpan.TryParse(EndTimeText?.Trim(), out var end))
            return;

        if (start < TimeSpan.Zero || start >= TimeSpan.FromDays(1) ||
            end < TimeSpan.Zero || end >= TimeSpan.FromDays(1))
            return;

        var duration = end - start;
        if (duration <= TimeSpan.Zero)
            duration += TimeSpan.FromHours(24);

        RequiredDailyHours = Math.Round(duration.TotalHours, 2);
    }

    private void LoadShiftForm(Shift s)
    {
        _editingShiftId = s.Id;
        OnPropertyChanged(nameof(ShiftFormTitle));
        ShiftName = s.Name;
        _suppressAutoHours = true;
        try
        {
            StartTimeText = s.StartTime.ToString(@"hh\:mm");
            EndTimeText = s.EndTime.ToString(@"hh\:mm");
            CutoffTimeText = s.DayCutoffTime.ToString(@"hh\:mm");
            RequiredDailyHours = s.RequiredDailyHours;
        }
        finally
        {
            _suppressAutoHours = false;
        }
        GracePeriodMinutes = s.GracePeriodMinutes;
        EarlyLeaveGracePeriodMinutes = s.EarlyLeaveGracePeriodMinutes;
        WeeklyOffDay = s.WeeklyOffDay;
    }

    private void ResetShiftForm()
    {
        _editingShiftId = null;
        OnPropertyChanged(nameof(ShiftFormTitle));
        _selectedShift = null;
        OnPropertyChanged(nameof(SelectedShift));
        ShiftName = "وردية جديدة";
        _suppressAutoHours = true;
        try
        {
            StartTimeText = "09:00";
            EndTimeText = "17:00";
            CutoffTimeText = "06:00";
            RequiredDailyHours = 8.0;
        }
        finally
        {
            _suppressAutoHours = false;
        }
        GracePeriodMinutes = 15;
        EarlyLeaveGracePeriodMinutes = 0;
        WeeklyOffDay = DayOfWeek.Friday;
    }

    private void SaveShift()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعديل الورديات متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (string.IsNullOrWhiteSpace(ShiftName) ||
            !TimeSpan.TryParse(StartTimeText, out var start) ||
            !TimeSpan.TryParse(EndTimeText, out var end) ||
            !TimeSpan.TryParse(CutoffTimeText, out var cutoff))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم الوردية وأوقات صحيحة بصيغة HH:mm (مثال: 12:00).", "بيانات غير صالحة");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        Shift entity;
        if (_editingShiftId.HasValue)
        {
            var existing = db.Shifts.FirstOrDefault(x => x.Id == _editingShiftId.Value);
            if (existing == null)
            {
                LoadData();
                return;
            }
            entity = existing;
        }
        else
        {
            entity = new Shift();
            db.Shifts.Add(entity);
        }

        entity.Name = ShiftName.Trim();
        entity.StartTime = start;
        entity.EndTime = end;
        entity.DayCutoffTime = cutoff;
        entity.RequiredDailyHours = Math.Max(1.0, RequiredDailyHours);
        entity.GracePeriodMinutes = Math.Max(0, GracePeriodMinutes);
        entity.EarlyLeaveGracePeriodMinutes = Math.Max(0, EarlyLeaveGracePeriodMinutes);
        entity.WeeklyOffDay = WeeklyOffDay;

        db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "تعديل/إضافة وردية",
            Details = $"{entity.Name} ({start:hh\\:mm} - {end:hh\\:mm})"
        });
        db.SaveChanges();
        int savedShiftId = entity.Id;
        _setStatus($"تم حفظ الوردية: {entity.Name}");
        LoadData();
        _onShiftSaved?.Invoke(savedShiftId);
    }

    private void LoadPolicyForm(PayrollPolicy p)
    {
        _editingPolicyId = p.Id;
        OnPropertyChanged(nameof(PolicyFormTitle));
        PolicyName = p.Name;
        _policySalaryPeriod = p.SalaryPeriod;
        OnPropertyChanged(nameof(PolicySalaryPeriod));
        WorkingDaysPerPeriod = p.WorkingDaysPerPeriod;
        PolicyCalculationMethod = p.CalculationMethod;
        LateDeductionMode = p.LateDeductionMode;
        EarlyLeaveDeductionMode = p.EarlyLeaveDeductionMode;
        OnPropertyChanged(nameof(IsFixedDeductionMethod));
        OnPropertyChanged(nameof(IsSlabsSectionActive));
        OnPropertyChanged(nameof(IsEarlyLeaveSlabsActive));
        OvertimeUnit = p.OvertimeUnit;
        OnPropertyChanged(nameof(IsOvertimeMultiplierEnabled));
        OvertimeMultiplier = p.OvertimeMultiplier;
        OvertimeMinThresholdMinutes = p.OvertimeMinThresholdMinutes;
        MissingPunchPenaltyDays = p.MissingPunchPenaltyDays;
        AbsentPenaltyDays = p.AbsentPenaltyDays;
        Slab1MaxMinutes = p.Slab1MaxMinutes;
        Slab1PenaltyDays = p.Slab1PenaltyDays;
        Slab2MaxMinutes = p.Slab2MaxMinutes;
        Slab2PenaltyDays = p.Slab2PenaltyDays;

        LoadSlabItems(LateSlabs, p.GetEffectiveSlabs());
        LoadSlabItems(EarlyLeaveSlabs, p.GetEffectiveEarlyLeaveSlabs());
    }

    private void ResetPolicyForm()
    {
        _editingPolicyId = null;
        OnPropertyChanged(nameof(PolicyFormTitle));
        _selectedPolicy = null;
        OnPropertyChanged(nameof(SelectedPolicy));
        PolicyName = "لائحة خصم جديدة";
        _policySalaryPeriod = SalaryPeriod.Monthly;
        OnPropertyChanged(nameof(PolicySalaryPeriod));
        WorkingDaysPerPeriod = 26;
        PolicyCalculationMethod = SalaryCalculationMethod.FixedWithDeductions;
        LateDeductionMode = DeductionMode.PerActualMinute;
        EarlyLeaveDeductionMode = DeductionMode.PerActualMinute;
        OnPropertyChanged(nameof(IsFixedDeductionMethod));
        OnPropertyChanged(nameof(IsSlabsSectionActive));
        OnPropertyChanged(nameof(IsEarlyLeaveSlabsActive));
        OvertimeUnit = OvertimeUnit.Hours;
        OnPropertyChanged(nameof(IsOvertimeMultiplierEnabled));
        OvertimeMultiplier = 1.5;
        OvertimeMinThresholdMinutes = 30;
        MissingPunchPenaltyDays = 0.5;
        AbsentPenaltyDays = 1.0;
        Slab1MaxMinutes = 30;
        Slab1PenaltyDays = 0.25;
        Slab2MaxMinutes = 60;
        Slab2PenaltyDays = 0.5;

        LateSlabs.Clear();
        LateSlabs.Add(new SlabRuleItem { MaxMinutes = 30, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 60 });
        LateSlabs.Add(new SlabRuleItem { MaxMinutes = 60, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 120 });
        ReindexSlabs(LateSlabs);

        EarlyLeaveSlabs.Clear();
        EarlyLeaveSlabs.Add(new SlabRuleItem { MaxMinutes = 60, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 60 });
        EarlyLeaveSlabs.Add(new SlabRuleItem { MaxMinutes = 120, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 120 });
        ReindexSlabs(EarlyLeaveSlabs);
    }

    private static void LoadSlabItems(ObservableCollection<SlabRuleItem> target, List<LateSlabRule> source)
    {
        target.Clear();
        foreach (var slab in source)
        {
            var unit = slab.PenaltyValue.HasValue
                ? slab.PenaltyUnit
                : slab.PenaltyMinutes.HasValue
                    ? SlabPenaltyUnit.Minutes
                    : SlabPenaltyUnit.Days;
            double value = slab.PenaltyValue
                ?? (slab.PenaltyMinutes.HasValue ? slab.PenaltyMinutes.Value : slab.PenaltyDays);

            target.Add(new SlabRuleItem
            {
                MaxMinutes = slab.MaxMinutes,
                PenaltyUnit = unit,
                PenaltyValue = Math.Max(0.0, value)
            });
        }
        ReindexSlabs(target);
    }

    private static void AddSlabToCollection(ObservableCollection<SlabRuleItem> target, int defaultMaxStep)
    {
        var last = target.LastOrDefault();
        int nextMins = last != null ? last.MaxMinutes + defaultMaxStep : defaultMaxStep;
        var unit = last?.PenaltyUnit ?? SlabPenaltyUnit.Minutes;
        double step = unit switch
        {
            SlabPenaltyUnit.Minutes => 60,
            SlabPenaltyUnit.Hours => 1,
            SlabPenaltyUnit.Days => 0.25,
            _ => 60
        };
        double nextVal = last != null ? Math.Round(last.PenaltyValue + step, 2) : step;

        target.Add(new SlabRuleItem { MaxMinutes = nextMins, PenaltyUnit = unit, PenaltyValue = nextVal });
        ReindexSlabs(target);
    }

    private static void RemoveSlabFromCollection(ObservableCollection<SlabRuleItem> target, SlabRuleItem? item)
    {
        if (item == null) return;
        if (target.Count <= 1)
        {
            AppDialog.ShowInfo("يجب الإبقاء على شريحة واحدة على الأقل في نظام الشرائح.");
            return;
        }
        target.Remove(item);
        ReindexSlabs(target);
    }

    private static void ReindexSlabs(ObservableCollection<SlabRuleItem> target)
    {
        for (int i = 0; i < target.Count; i++)
            target[i].Index = i + 1;
    }

    private void SavePolicy()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعديل سياسات الخصم متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (string.IsNullOrWhiteSpace(PolicyName))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم السياسة.");
            return;
        }
        if ((OvertimeUnit == OvertimeUnit.Hours && OvertimeMultiplier < 0) || OvertimeMinThresholdMinutes < 0 || MissingPunchPenaltyDays < 0 || AbsentPenaltyDays < 0)
        {
            AppDialog.ShowWarning("قيم معامل الإضافي والخصومات والحد الأدنى لا يمكن أن تكون سالبة.", "بيانات غير صالحة");
            return;
        }
        if (HasDuplicateSlabLimits(LateSlabs))
        {
            AppDialog.ShowWarning("يوجد تكرار في حد الدقائق (حتى د) داخل شرائح التأخير. يرجى جعل كل شريحة بحد دقائق فريد.", "شرائح مكررة");
            return;
        }
        if (HasDuplicateSlabLimits(EarlyLeaveSlabs))
        {
            AppDialog.ShowWarning("يوجد تكرار في حد الدقائق (حتى د) داخل شرائح الانصراف المبكر. يرجى جعل كل شريحة بحد دقائق فريد.", "شرائح مكررة");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        PayrollPolicy entity;
        if (_editingPolicyId.HasValue)
        {
            var existing = db.PayrollPolicies.FirstOrDefault(x => x.Id == _editingPolicyId.Value);
            if (existing == null)
            {
                LoadData();
                return;
            }
            entity = existing;
        }
        else
        {
            entity = new PayrollPolicy();
            db.PayrollPolicies.Add(entity);
        }

        entity.Name = PolicyName.Trim();
        entity.SalaryPeriod = PolicySalaryPeriod;
        entity.WorkingDaysPerPeriod = Math.Max(1, WorkingDaysPerPeriod);
        entity.CalculationMethod = PolicyCalculationMethod;
        entity.LateDeductionMode = LateDeductionMode;
        entity.EarlyLeaveDeductionMode = EarlyLeaveDeductionMode;
        entity.OvertimeUnit = OvertimeUnit;
        entity.OvertimeMultiplier = Math.Max(0.0, OvertimeMultiplier);
        entity.OvertimeMinThresholdMinutes = Math.Max(0, OvertimeMinThresholdMinutes);
        entity.MissingPunchPenaltyDays = Math.Max(0.0, MissingPunchPenaltyDays);
        entity.AbsentPenaltyDays = Math.Max(0.0, AbsentPenaltyDays);

        var orderedLateSlabs = BuildOrderedSlabRules(LateSlabs, 30, 60);
        entity.LateSlabsJson = JsonSerializer.Serialize(orderedLateSlabs);
        entity.Slab1MaxMinutes = orderedLateSlabs[0].MaxMinutes;
        entity.Slab1PenaltyDays = orderedLateSlabs[0].PenaltyDays;
        entity.Slab2MaxMinutes = orderedLateSlabs.Count > 1 ? orderedLateSlabs[1].MaxMinutes : orderedLateSlabs[0].MaxMinutes;
        entity.Slab2PenaltyDays = orderedLateSlabs.Count > 1 ? orderedLateSlabs[1].PenaltyDays : orderedLateSlabs[0].PenaltyDays;

        var orderedEarlySlabs = BuildOrderedSlabRules(EarlyLeaveSlabs, 60, 120);
        entity.EarlyLeaveSlabsJson = JsonSerializer.Serialize(orderedEarlySlabs);

        // مزامنة إعدادات الفترة للموظفين المرتبطين بهذه السياسة
        if (_editingPolicyId.HasValue)
        {
            var linkedEmployees = db.Employees.Where(e => e.PayrollPolicyId == entity.Id).ToList();
            foreach (var emp in linkedEmployees)
            {
                emp.SalaryPeriod = entity.SalaryPeriod;
                emp.WorkingDaysPerPeriod = entity.WorkingDaysPerPeriod;
                emp.CalculationMethod = entity.CalculationMethod;
            }
        }

        db.AuditLogs.Add(new AuditLog
        {
            Username = _auth.CurrentUsername,
            Action = "تعديل/إضافة سياسة خصم",
            Details = entity.Name
        });
        db.SaveChanges();
        int savedPolicyId = entity.Id;
        _setStatus($"تم حفظ سياسة الخصم: {entity.Name}");
        LoadData();
        _onPolicySaved?.Invoke(savedPolicyId);
    }

    private static bool HasDuplicateSlabLimits(IEnumerable<SlabRuleItem> items)
    {
        var seen = new HashSet<int>();
        foreach (var s in items.Where(x => x.MaxMinutes > 0))
        {
            if (!seen.Add(s.MaxMinutes))
                return true;
        }
        return false;
    }

    private static List<LateSlabRule> BuildOrderedSlabRules(IEnumerable<SlabRuleItem> items, int fallback1Max, int fallback2Max)
    {
        var ordered = items
            .Where(s => s.MaxMinutes > 0)
            .OrderBy(s => s.MaxMinutes)
            .Select(s => new LateSlabRule
            {
                MaxMinutes = s.MaxMinutes,
                PenaltyUnit = s.PenaltyUnit,
                PenaltyValue = Math.Max(0.0, s.PenaltyValue)
            })
            .ToList();
        if (ordered.Count == 0)
        {
            ordered.Add(new LateSlabRule { MaxMinutes = fallback1Max, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 60 });
            ordered.Add(new LateSlabRule { MaxMinutes = fallback2Max, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 120 });
        }
        return ordered;
    }
}
