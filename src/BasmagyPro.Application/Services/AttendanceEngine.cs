using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Application.Services;

public class AttendanceEngine
{
    /// <summary>
    /// يحسب يوم العمل الذكي: أي بصمة قبل الحد الفاصل (مثلاً 06:00 صباحاً) تُنسب ليوم العمل السابق
    /// </summary>
    public DateOnly GetSmartWorkDate(DateTime punchTime, TimeSpan dayCutoffTime)
    {
        return punchTime.TimeOfDay < dayCutoffTime
            ? DateOnly.FromDateTime(punchTime.Date.AddDays(-1))
            : DateOnly.FromDateTime(punchTime.Date);
    }

    public List<DailyAttendance> CalculateRange(
        Employee employee,
        Shift shift,
        PayrollPolicy policy,
        IEnumerable<RawPunchLog> rawPunches,
        IEnumerable<LeaveRecord> leaves,
        DateOnly fromDate,
        DateOnly toDate,
        IEnumerable<OfficialHoliday>? holidays = null)
    {
        var results = new List<DailyAttendance>();

        var groupedPunches = rawPunches
            .Where(p => p.DeviceUserId == employee.DeviceUserId)
            .GroupBy(p => GetSmartWorkDate(p.Timestamp, shift.DayCutoffTime))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Timestamp).ToList());

        var leaveMap = leaves
            .Where(l => l.EmployeeId == employee.Id)
            .GroupBy(l => l.Date)
            .ToDictionary(g => g.Key, g => g.ToList());

        var holidaySet = holidays?.Select(h => h.Date).ToHashSet() ?? new HashSet<DateOnly>();

        for (var date = fromDate; date <= toDate; date = date.AddDays(1))
        {
            var daily = new DailyAttendance
            {
                EmployeeId = employee.Id,
                WorkDate = date
            };

            if (holidaySet.Contains(date))
            {
                daily.Status = AttendanceStatus.Holiday;
                results.Add(daily);
                continue;
            }

            if (leaveMap.TryGetValue(date, out var dayLeaves) && dayLeaves.Any(l => l.Type != LeaveType.Permission))
            {
                daily.Status = AttendanceStatus.Leave;
                results.Add(daily);
                continue;
            }

            if (!groupedPunches.TryGetValue(date, out var punches) || punches.Count == 0)
            {
                daily.Status = date.DayOfWeek == shift.WeeklyOffDay
                    ? AttendanceStatus.WeeklyOff
                    : AttendanceStatus.Absent;
                results.Add(daily);
                continue;
            }

            daily.TotalPunchesCount = punches.Count;
            daily.CheckIn = punches.First().Timestamp;

            if (punches.Count == 1)
            {
                daily.Status = AttendanceStatus.MissingPunch;
                results.Add(daily);
                continue;
            }

            daily.CheckOut = punches.Last().Timestamp;
            daily.Status = AttendanceStatus.Present;
            daily.WorkedMinutes = (int)Math.Max(0, (daily.CheckOut.Value - daily.CheckIn.Value).TotalMinutes);

            // حساب التأخير
            var expectedStart = date.ToDateTime(TimeOnly.FromTimeSpan(shift.StartTime));
            var lateDiff = (int)(daily.CheckIn.Value - expectedStart).TotalMinutes;
            if (leaveMap.TryGetValue(date, out var permLeaves))
            {
                int permMins = permLeaves.Where(l => l.Type == LeaveType.Permission).Sum(l => Math.Max(0, l.PermissionMinutes));
                lateDiff -= permMins;
            }
            daily.LateMinutes = lateDiff > shift.GracePeriodMinutes ? lateDiff : 0;

            // حساب الانصراف المبكر والإضافي
            var expectedEnd = date.ToDateTime(TimeOnly.FromTimeSpan(shift.EndTime));
            if (shift.EndTime < shift.StartTime)
                expectedEnd = expectedEnd.AddDays(1);

            var earlyDiff = (int)(expectedEnd - daily.CheckOut.Value).TotalMinutes;
            daily.EarlyLeaveMinutes = earlyDiff > 0 ? earlyDiff : 0;

            var overtimeDiff = (int)(daily.CheckOut.Value - expectedEnd).TotalMinutes;
            daily.OvertimeMinutes = overtimeDiff >= policy.OvertimeMinThresholdMinutes ? overtimeDiff : 0;

            results.Add(daily);
        }

        return results;
    }
}
