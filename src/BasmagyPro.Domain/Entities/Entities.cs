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

    public List<LateSlabRule> GetEffectiveSlabs()
    {
        if (!string.IsNullOrWhiteSpace(LateSlabsJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<LateSlabRule>>(LateSlabsJson);
                if (parsed is { Count: > 0 })
                    return parsed.OrderBy(s => s.MaxMinutes).ToList();
            }
            catch { }
        }

        return new List<LateSlabRule>
        {
            new() { MaxMinutes = Slab1MaxMinutes, PenaltyDays = Slab1PenaltyDays },
            new() { MaxMinutes = Slab2MaxMinutes, PenaltyDays = Slab2PenaltyDays }
        };
    }
}

public class LateSlabRule
{
    public int MaxMinutes { get; set; }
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
}
