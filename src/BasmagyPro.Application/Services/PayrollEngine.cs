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
        decimal baseSalary = Math.Max(0m, employee.BaseSalary);
        int periodDays = Math.Max(1, policy.WorkingDaysPerPeriod);
        decimal dailyRate = baseSalary / periodDays;
        decimal hourlyRate = dailyRate / (decimal)Math.Max(1.0, shift.RequiredDailyHours);
        decimal minuteRate = hourlyRate / 60m;

        int presentDays = list.Count(a => a.Status == AttendanceStatus.Present);
        int absentDays = list.Count(a => a.Status == AttendanceStatus.Absent);
        int leaveDays = list.Count(a => a.Status == AttendanceStatus.Leave);
        int missingDays = list.Count(a => a.Status == AttendanceStatus.MissingPunch);
        int totalWorkedMins = list.Sum(a => Math.Max(0, a.WorkedMinutes));
        int totalLateMins = list.Sum(a => Math.Max(0, a.LateMinutes));
        int totalEarlyLeaveMins = list.Sum(a => Math.Max(0, a.EarlyLeaveMinutes));
        int totalOvertimeMins = list.Sum(a => Math.Max(0, a.OvertimeMinutes));

        decimal overtimeMultiplier = (decimal)Math.Max(0.0, policy.OvertimeMultiplier);
        decimal absentPenaltyDays = (decimal)Math.Max(0.0, policy.AbsentPenaltyDays);
        decimal missingPunchPenaltyDays = (decimal)Math.Max(0.0, policy.MissingPunchPenaltyDays);

        var unpaidDates = leaves?
            .Where(l => l.EmployeeId == employee.Id && l.Type == LeaveType.Unpaid)
            .Select(l => l.Date)
            .ToHashSet() ?? new HashSet<DateOnly>();

        int unpaidLeaveDays = list.Count(a => a.Status == AttendanceStatus.Leave && unpaidDates.Contains(a.WorkDate));
        int paidLeaveDays = Math.Max(0, leaveDays - unpaidLeaveDays);
        int nonWorkedHolidayDays = list.Count(a => a.Status == AttendanceStatus.Holiday && a.WorkedMinutes <= 0);

        var empAdjustments = adjustments?.Where(a => a.EmployeeId == employee.Id).ToList() ?? new List<SalaryAdjustment>();
        decimal bonusAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Bonus).Sum(a => Math.Max(0m, a.Amount)), 2);
        decimal advancesAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Advance).Sum(a => Math.Max(0m, a.Amount)), 2);
        decimal penaltiesAmount = Math.Round(empAdjustments.Where(a => a.Type == AdjustmentType.Penalty).Sum(a => Math.Max(0m, a.Amount)), 2);
        decimal adjustmentsDeduction = Math.Round(advancesAmount + penaltiesAmount, 2);

        decimal overtimeAmount;
        decimal deductions = 0m;
        decimal netSalary;

        if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedMinutes)
        {
            // ساعات الإضافي مشمولة بالسعر العادي (1.0x) داخل totalWorkedMins، فيُضاف فرق المعامل فقط (OvertimeMultiplier - 1)
            decimal premiumMultiplier = Math.Max(0m, overtimeMultiplier - 1m);
            overtimeAmount = Math.Round(totalOvertimeMins * minuteRate * premiumMultiplier, 2);
            decimal paidOffAmount = (paidLeaveDays + nonWorkedHolidayDays) * dailyRate;
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0m, Math.Round((totalWorkedMins * minuteRate) + paidOffAmount + overtimeAmount + bonusAmount - deductions, 2));
        }
        else if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedHours)
        {
            decimal workedHours = totalWorkedMins / 60m;
            decimal premiumMultiplier = Math.Max(0m, overtimeMultiplier - 1m);
            overtimeAmount = Math.Round(totalOvertimeMins * minuteRate * premiumMultiplier, 2);
            decimal paidOffAmount = (paidLeaveDays + nonWorkedHolidayDays) * dailyRate;
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0m, Math.Round((workedHours * hourlyRate) + paidOffAmount + overtimeAmount + bonusAmount - deductions, 2));
        }
        else // FixedWithDeductions
        {
            overtimeAmount = Math.Round(totalOvertimeMins * minuteRate * overtimeMultiplier, 2);

            // خصم الغياب ونقص البصمة والإجازة بدون راتب
            deductions += absentDays * dailyRate * absentPenaltyDays;
            deductions += missingDays * dailyRate * missingPunchPenaltyDays;
            deductions += unpaidLeaveDays * dailyRate;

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
                    if (matched == null)
                    {
                        deductions += dailyRate;
                    }
                    else if (matched.PenaltyMinutes.HasValue)
                    {
                        deductions += Math.Max(0, matched.PenaltyMinutes.Value) * minuteRate;
                    }
                    else
                    {
                        deductions += dailyRate * (decimal)Math.Max(0.0, matched.PenaltyDays);
                    }
                }
            }

            // خصم الانصراف المبكر بالدقيقة الفعلية
            deductions += totalEarlyLeaveMins * minuteRate;

            deductions = Math.Round(deductions + adjustmentsDeduction, 2);
            netSalary = Math.Max(0m, Math.Round(baseSalary + overtimeAmount + bonusAmount - deductions, 2));
        }

        return new PayrollSummaryDto
        {
            EmployeeId = employee.Id,
            DeviceUserId = employee.DeviceUserId,
            ArabicName = employee.ArabicName,
            Department = employee.Department,
            BaseSalary = baseSalary,
            PresentDays = presentDays,
            AbsentDays = absentDays,
            LeaveDays = leaveDays,
            MissingPunchDays = missingDays,
            TotalWorkedMinutes = totalWorkedMins,
            TotalLateMinutes = totalLateMins,
            TotalEarlyLeaveMinutes = totalEarlyLeaveMins,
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
