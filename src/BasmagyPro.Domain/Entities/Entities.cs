using System.Text.Json;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Domain.Entities;

public class Shift
{
    public int Id { get; set; }
    public string Name { get; set; } = "الوردية الرئيسية";
    public TimeSpan StartTime { get; set; } = new(12, 0, 0);
    public TimeSpan EndTime { get; set; } = new(22, 0, 0);
    public TimeSpan DayCutoffTime { get; set; } = new(6, 0, 0); // الحد الفاصل لتجاوز منتصف الليل
    public double RequiredDailyHours { get; set; } = 10.0;
    public int GracePeriodMinutes { get; set; } = 15;
    public int EarlyLeaveGracePeriodMinutes { get; set; } = 0;
    public DayOfWeek WeeklyOffDay { get; set; } = DayOfWeek.Friday;
    public bool CrossesMidnight => EndTime < StartTime;
}

public class PayrollPolicy
{
    public int Id { get; set; }
    public string Name { get; set; } = "اللائحة الافتراضية";
    public SalaryPeriod SalaryPeriod { get; set; } = SalaryPeriod.Monthly;
    public SalaryCalculationMethod CalculationMethod { get; set; } = SalaryCalculationMethod.FixedWithDeductions;
    public int WorkingDaysPerPeriod { get; set; } = 26; // 6 للأسبوعي، 26 للشهري
    public DeductionMode LateDeductionMode { get; set; } = DeductionMode.PerActualMinute;
    public DeductionMode EarlyLeaveDeductionMode { get; set; } = DeductionMode.PerActualMinute;
    public OvertimeUnit OvertimeUnit { get; set; } = OvertimeUnit.Hours;
    public double OvertimeMultiplier { get; set; } = 1.5;
    public int OvertimeMinThresholdMinutes { get; set; } = 30;
    public double MissingPunchPenaltyDays { get; set; } = 0.5;
    public double AbsentPenaltyDays { get; set; } = 1.0;
    // شرائح التأخير (مثال: حتى 30 دقيقة = ربع يوم، حتى 60 = نصف يوم)
    public int Slab1MaxMinutes { get; set; } = 30;
    public double Slab1PenaltyDays { get; set; } = 0.25;
    public int Slab2MaxMinutes { get; set; } = 60;
    public double Slab2PenaltyDays { get; set; } = 0.5;
    public string? LateSlabsJson { get; set; }
    public string? EarlyLeaveSlabsJson { get; set; }

    public decimal GetEffectiveOvertimeMultiplier()
        => OvertimeUnit == OvertimeUnit.Minutes ? 1m : (decimal)Math.Max(0.0, OvertimeMultiplier);

    public string OvertimeDisplay => OvertimeUnit == OvertimeUnit.Minutes
        ? "بالدقيقة (1:1)"
        : $"{OvertimeMultiplier:0.##} س";

    public List<LateSlabRule> GetEffectiveSlabs()
    {
        return ParseSlabsJson(LateSlabsJson, new List<LateSlabRule>
        {
            new() { MaxMinutes = Slab1MaxMinutes, PenaltyDays = Slab1PenaltyDays },
            new() { MaxMinutes = Slab2MaxMinutes, PenaltyDays = Slab2PenaltyDays }
        });
    }

    public List<LateSlabRule> GetEffectiveEarlyLeaveSlabs()
    {
        return ParseSlabsJson(EarlyLeaveSlabsJson, new List<LateSlabRule>
        {
            new() { MaxMinutes = 60, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 60 },
            new() { MaxMinutes = 120, PenaltyUnit = SlabPenaltyUnit.Minutes, PenaltyValue = 120 }
        });
    }

    private static List<LateSlabRule> ParseSlabsJson(string? json, List<LateSlabRule> fallback)
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<LateSlabRule>>(json);
                if (parsed is { Count: > 0 })
                    return parsed.OrderBy(s => s.MaxMinutes).ToList();
            }
            catch { }
        }
        return fallback;
    }
}

public class LateSlabRule
{
    public int MaxMinutes { get; set; }
    public SlabPenaltyUnit PenaltyUnit { get; set; } = SlabPenaltyUnit.Minutes;
    public double? PenaltyValue { get; set; }
    public int? PenaltyMinutes { get; set; }
    public double PenaltyDays { get; set; }
}

public class Employee
{
    public int Id { get; set; }
    public int DeviceUserId { get; set; } // كود البصمة الفريد
    public string ArabicName { get; set; } = string.Empty;
    public string EnglishDeviceName { get; set; } = string.Empty; // يُكتب في user.dat
    public string Department { get; set; } = "عام";
    public string JobTitle { get; set; } = "موظف";
    public string Phone { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    // إعدادات الراتب المخصصة لكل موظف
    public decimal BaseSalary { get; set; }
    public SalaryPeriod SalaryPeriod { get; set; } = SalaryPeriod.Monthly;
    public SalaryCalculationMethod CalculationMethod { get; set; } = SalaryCalculationMethod.FixedWithDeductions;
    public int WorkingDaysPerPeriod { get; set; } = 26; // 6 للأسبوعي، 26 للشهري

    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }

    public int PayrollPolicyId { get; set; }
    public PayrollPolicy? PayrollPolicy { get; set; }
}

public class RawPunchLog
{
    public long Id { get; set; }
    public int DeviceUserId { get; set; }
    public DateTime Timestamp { get; set; }
    public int VerifyMode { get; set; }
    public int PunchState { get; set; }
    public int WorkCode { get; set; }
    public int? ImportBatchId { get; set; }
}

public class DailyAttendance
{
    public long Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public DateOnly WorkDate { get; set; }
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public int TotalPunchesCount { get; set; }
    public int WorkedMinutes { get; set; }
    public int LateMinutes { get; set; }
    public int EarlyLeaveMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public AttendanceStatus Status { get; set; }
    public bool IsManuallyEdited { get; set; }
    public string? EditReason { get; set; }
}

public class LeaveRecord
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public LeaveType Type { get; set; }
    public int PermissionMinutes { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public class ImportBatch
{
    public int Id { get; set; }
    public DateTime ImportedAt { get; set; } = DateTime.Now;
    public string SourceFileName { get; set; } = string.Empty;
    public int TotalRecords { get; set; }
    public int InsertedRecords { get; set; }
    public int DuplicateRecords { get; set; }
}

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "admin";
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Admin;
}

public class AuditLog
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Username { get; set; } = "admin";
    public string Action { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
}

public class CompanySettings
{
    public int Id { get; set; }
    public string CompanyName { get; set; } = "شركتي";
    public string? LogoPath { get; set; }
    public string? BackupFolderPath { get; set; }
    public bool AutoBackupOnExit { get; set; } = true;
    public int MaxBackupsToKeep { get; set; } = 10;
    public double UiScale { get; set; } = 1.0;
    public bool EnableWeeklyPayrollReminder { get; set; } = true;
}

public class OfficialHoliday
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class SalaryAdjustment
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public AdjustmentType Type { get; set; } = AdjustmentType.Bonus;
    public decimal Amount { get; set; }
    public string Notes { get; set; } = string.Empty;

    // إعدادات سداد السُلف (خصم كامل أو تقسيط)
    public AdvanceRepaymentMode RepaymentMode { get; set; } = AdvanceRepaymentMode.FullNextPayroll;
    public SalaryPeriod InstallmentPeriod { get; set; } = SalaryPeriod.Monthly;
    public int InstallmentsCount { get; set; } = 1;
    public decimal PaidAmount { get; set; }
    public bool IsSettled { get; set; }

    public decimal RemainingAmount => Math.Max(0m, Amount - PaidAmount);

    public decimal GetScheduledAdvanceDeduction()
    {
        if (Type != AdjustmentType.Advance || IsSettled)
            return 0m;

        decimal remaining = RemainingAmount;
        if (remaining <= 0m)
            return 0m;

        // عند السداد الكامل أو القسط الأخير يُعاد المتبقي الدقيق لضمان تسوية السلفة بالكامل دون زيادة أو رصيد عالق
        if (RepaymentMode == AdvanceRepaymentMode.FullNextPayroll || InstallmentsCount <= 1)
            return remaining;

        decimal installment = Math.Round((Amount / InstallmentsCount) / 10m, 0, MidpointRounding.AwayFromZero) * 10m;
        if (installment <= 0m)
            return remaining;

        if (remaining <= installment || remaining - installment < 10m)
            return remaining;

        return installment;
    }
}

public class PayrollArchiveBatch
{
    public int Id { get; set; }
    public string PeriodTitle { get; set; } = string.Empty;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public SalaryPeriod? SalaryPeriodFilter { get; set; }
    public DateTime ClosedAt { get; set; } = DateTime.Now;
    public string ClosedBy { get; set; } = string.Empty;
    public int EmployeesCount { get; set; }
    public decimal TotalNetPayroll { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalOvertime { get; set; }
    public List<PayrollArchiveItem> Items { get; set; } = new();
}

public class PayrollArchiveItem
{
    public int Id { get; set; }
    public int BatchId { get; set; }
    public PayrollArchiveBatch? Batch { get; set; }
    public int EmployeeId { get; set; }
    public int DeviceUserId { get; set; }
    public string ArabicName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public decimal BaseSalary { get; set; }
    public int PresentDays { get; set; }
    public int AbsentDays { get; set; }
    public int LeaveDays { get; set; }
    public int MissingPunchDays { get; set; }
    public int TotalWorkedMinutes { get; set; }
    public int TotalLateMinutes { get; set; }
    public int TotalEarlyLeaveMinutes { get; set; }
    public int TotalOvertimeMinutes { get; set; }
    public decimal OvertimeAmount { get; set; }
    public decimal BonusAmount { get; set; }
    public decimal AdvancesAmount { get; set; }
    public decimal PenaltiesAmount { get; set; }
    public decimal AdjustmentsDeduction { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetSalary { get; set; }
}
