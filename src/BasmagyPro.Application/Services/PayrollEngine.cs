using BasmagyPro.Application.DTOs;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Application.Services;

public class PayrollEngine
{
    public PayrollSummaryDto CalculatePayroll(
        Employee employee,
        Shift shift,
        PayrollPolicy policy,
        IEnumerable<DailyAttendance> attendanceRecords,
        IEnumerable<SalaryAdjustment>? adjustments = null,
        IEnumerable<LeaveRecord>? leaves = null)
    {
        var list = attendanceRecords.ToList();
        int periodDays = Math.Max(1, policy.WorkingDaysPerPeriod);
        decimal dailyRate = employee.BaseSalary / periodDays;
        decimal hourlyRate = dailyRate / (decimal)Math.Max(1.0, shift.RequiredDailyHours);
        decimal minuteRate = hourlyRate / 60m;

        int presentDays = list.Count(a => a.Status == AttendanceStatus.Present);
        int absentDays = list.Count(a => a.Status == AttendanceStatus.Absent);
        int leaveDays = list.Count(a => a.Status == AttendanceStatus.Leave);
        int missingDays = list.Count(a => a.Status == AttendanceStatus.MissingPunch);
        int totalWorkedMins = list.Sum(a => a.WorkedMinutes);
        int totalLateMins = list.Sum(a => a.LateMinutes);
        int totalOvertimeMins = list.Sum(a => a.OvertimeMinutes);

        decimal overtimeAmount = Math.Round(totalOvertimeMins * minuteRate * (decimal)policy.OvertimeMultiplier, 2);

        var empAdjustments = adjustments?.Where(a => a.EmployeeId == employee.Id).ToList() ?? new List<SalaryAdjustment>();
        decimal bonusAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Bonus).Sum(a => a.Amount), 2);
        decimal advancesAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Advance).Sum(a => a.Amount), 2);
        decimal penaltiesAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Penalty).Sum(a => a.Amount), 2);
        decimal adjustmentsDeduction = Math.Round(advancesAmount + penaltiesAmount, 2);

        decimal deductions = 0m;
        decimal netSalary;

        if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedMinutes)
        {
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0, Math.Round((totalWorkedMins * minuteRate) + bonusAmount - deductions, 2));
        }
        else if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedHours)
        {
            decimal workedHours = Math.Round(totalWorkedMins / 60m, 2);
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0, Math.Round((workedHours * hourlyRate) + bonusAmount - deductions, 2));
        }
        else // FixedWithDeductions
        {
            // خصم الغياب ونقص البصمة والإجازة بدون راتب
            deductions += absentDays * dailyRate * (decimal)policy.AbsentPenaltyDays;
            deductions += missingDays * dailyRate * (decimal)policy.MissingPunchPenaltyDays;

            if (leaves != null)
            {
                var unpaidDates = leaves
                    .Where(l => l.EmployeeId == employee.Id && l.Type == LeaveType.Unpaid)
                    .Select(l => l.Date)
                    .ToHashSet();
                int unpaidLeaveDays = list.Count(a => a.Status == AttendanceStatus.Leave && unpaidDates.Contains(a.WorkDate));
                deductions += unpaidLeaveDays * dailyRate;
            }

            // خصم التأخير
            if (policy.LateDeductionMode == DeductionMode.PerActualMinute)
            {
                deductions += totalLateMins * minuteRate;
            }
            else
            {
                var slabs = policy.GetEffectiveSlabs();
                foreach (var day in list.Where(d => d.LateMinutes > 0))
                {
                    var matched = slabs.FirstOrDefault(s => day.LateMinutes <= s.MaxMinutes);
                    deductions += matched != null
                        ? dailyRate * (decimal)matched.PenaltyDays
                        : dailyRate;
                }
            }

            deductions = Math.Round(deductions + adjustmentsDeduction, 2);
            netSalary = Math.Max(0, Math.Round(employee.BaseSalary + overtimeAmount + bonusAmount - deductions, 2));
        }

        return new PayrollSummaryDto
        {
            EmployeeId = employee.Id,
            DeviceUserId = employee.DeviceUserId,
            ArabicName = employee.ArabicName,
            Department = employee.Department,
            BaseSalary = employee.BaseSalary,
            PresentDays = presentDays,
            AbsentDays = absentDays,
            LeaveDays = leaveDays,
            MissingPunchDays = missingDays,
            TotalWorkedMinutes = totalWorkedMins,
            TotalLateMinutes = totalLateMins,
            TotalOvertimeMinutes = totalOvertimeMins,
            OvertimeAmount = overtimeAmount,
            BonusAmount = bonusAmount,
            AdvancesAmount = advancesAmount,
            PenaltiesAmount = penaltiesAmount,
            AdjustmentsDeduction = adjustmentsDeduction,
            TotalDeductions = deductions,
            NetSalary = netSalary
        };
    }
}
