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
        decimal rawBaseSalary = Math.Max(0m, employee.BaseSalary);
        decimal baseSalary = RoundToNearest10(rawBaseSalary);
        int periodDays = Math.Max(1, policy.WorkingDaysPerPeriod);
        decimal dailyRate = rawBaseSalary / periodDays;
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
        decimal bonusAmount = RoundToNearest10(empAdjustments.Where(a => a.Type == AdjustmentType.Bonus).Sum(a => Math.Max(0m, a.Amount)));
        decimal advancesAmount = RoundToNearest10(empAdjustments.Where(a => a.Type == AdjustmentType.Advance).Sum(a => a.GetScheduledAdvanceDeduction()));
        decimal penaltiesAmount = RoundToNearest10(empAdjustments.Where(a => a.Type == AdjustmentType.Penalty).Sum(a => Math.Max(0m, a.Amount)));
        decimal adjustmentsDeduction = advancesAmount + penaltiesAmount;

        decimal overtimeAmount;
        decimal deductions = 0m;
        decimal netSalary;

        if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedMinutes)
        {
            // ساعات الإضافي مشمولة بالسعر العادي (1.0x) داخل totalWorkedMins، فيُضاف فرق المعامل فقط (OvertimeMultiplier - 1)
            decimal premiumMultiplier = Math.Max(0m, overtimeMultiplier - 1m);
            overtimeAmount = RoundToNearest10(totalOvertimeMins * minuteRate * premiumMultiplier);
            decimal paidOffAmount = (paidLeaveDays + nonWorkedHolidayDays) * dailyRate;
            decimal grossWorked = RoundToNearest10((totalWorkedMins * minuteRate) + paidOffAmount);
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0m, RoundToNearest10(grossWorked + overtimeAmount + bonusAmount - deductions));
        }
        else if (policy.CalculationMethod == SalaryCalculationMethod.ActualWorkedHours)
        {
            decimal workedHours = totalWorkedMins / 60m;
            decimal premiumMultiplier = Math.Max(0m, overtimeMultiplier - 1m);
            overtimeAmount = RoundToNearest10(totalOvertimeMins * minuteRate * premiumMultiplier);
            decimal paidOffAmount = (paidLeaveDays + nonWorkedHolidayDays) * dailyRate;
            decimal grossWorked = RoundToNearest10((workedHours * hourlyRate) + paidOffAmount);
            deductions = adjustmentsDeduction;
            netSalary = Math.Max(0m, RoundToNearest10(grossWorked + overtimeAmount + bonusAmount - deductions));
        }
        else // FixedWithDeductions
        {
            overtimeAmount = RoundToNearest10(totalOvertimeMins * minuteRate * overtimeMultiplier);

            // خصم الغياب ونقص البصمة والإجازة بدون راتب
            deductions += absentDays * dailyRate * absentPenaltyDays;
            deductions += missingDays * dailyRate * missingPunchPenaltyDays;
            deductions += unpaidLeaveDays * dailyRate;

            // خصم التأخير
            if (policy.LateDeductionMode == DeductionMode.PerActualMinute)
                deductions += totalLateMins * minuteRate;
            else
                deductions += CalculateSlabDeductions(list.Where(d => d.LateMinutes > 0).Select(d => d.LateMinutes), policy.GetEffectiveSlabs(), dailyRate, hourlyRate, minuteRate);

            // خصم الانصراف المبكر
            if (policy.EarlyLeaveDeductionMode == DeductionMode.PerActualMinute)
                deductions += totalEarlyLeaveMins * minuteRate;
            else
                deductions += CalculateSlabDeductions(list.Where(d => d.EarlyLeaveMinutes > 0).Select(d => d.EarlyLeaveMinutes), policy.GetEffectiveEarlyLeaveSlabs(), dailyRate, hourlyRate, minuteRate);

            // تقريب إجمالي الخصومات لأقرب 10
            deductions = RoundToNearest10(deductions + adjustmentsDeduction);
            netSalary = Math.Max(0m, RoundToNearest10(baseSalary + overtimeAmount + bonusAmount - deductions));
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

    private static decimal CalculateSlabDeductions(
        IEnumerable<int> violationMinutes,
        List<LateSlabRule> slabs,
        decimal dailyRate,
        decimal hourlyRate,
        decimal minuteRate)
    {
        decimal total = 0m;
        foreach (var mins in violationMinutes)
        {
            var matched = slabs.FirstOrDefault(s => mins <= s.MaxMinutes);
            if (matched == null)
            {
                total += dailyRate;
            }
            else if (matched.PenaltyValue.HasValue)
            {
                decimal val = (decimal)Math.Max(0.0, matched.PenaltyValue.Value);
                total += matched.PenaltyUnit switch
                {
                    SlabPenaltyUnit.Minutes => val * minuteRate,
                    SlabPenaltyUnit.Hours => val * hourlyRate,
                    SlabPenaltyUnit.Days => val * dailyRate,
                    _ => val * minuteRate
                };
            }
            else if (matched.PenaltyMinutes.HasValue)
            {
                total += Math.Max(0, matched.PenaltyMinutes.Value) * minuteRate;
            }
            else
            {
                total += dailyRate * (decimal)Math.Max(0.0, matched.PenaltyDays);
            }
        }
        return total;
    }

    public static decimal RoundToNearest10(decimal value)
        => Math.Round(value / 10m, 0, MidpointRounding.AwayFromZero) * 10m;
}
