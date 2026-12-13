namespace BasmagyPro.Domain.Enums;

public enum SalaryPeriod
{
    Weekly = 1,
    Monthly = 2
}

public enum SalaryCalculationMethod
{
    FixedWithDeductions = 1,
    ActualWorkedMinutes = 2,
    ActualWorkedHours = 3
}

public enum DeductionMode
{
    PerActualMinute = 1,
    BySlabs = 2
}

public enum SlabPenaltyUnit
{
    Minutes = 1,
    Hours = 2,
    Days = 3
}

public enum OvertimeUnit
{
    Hours = 1,
    Minutes = 2
}

public enum AttendanceStatus
{
    Present = 1,
    Absent = 2,
    MissingPunch = 3,
    WeeklyOff = 4,
    Leave = 5,
    Holiday = 6
}

public enum LeaveType
{
    Annual = 1,
    Sick = 2,
    Casual = 3,
    Permission = 4,
    Unpaid = 5
}

public enum UserRole
{
    Admin = 1,
    User = 2
}

public enum AdjustmentType
{
    Bonus = 1,
    Advance = 2,
    Penalty = 3
}

public enum AdvanceRepaymentMode
{
    FullNextPayroll = 1,
    Installments = 2
}
