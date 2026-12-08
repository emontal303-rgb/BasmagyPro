namespace BasmagyPro.Application.DTOs;

public class PayrollSummaryDto
{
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
