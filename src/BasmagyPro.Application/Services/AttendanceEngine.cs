using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Application.Services;

public class AttendanceEngine
{
    /// <summary>
    /// توحيد الطابع الزمني على مستوى الدقيقة (HH:mm) لمنع أخطاء بتر الثواني عند حدود الشرائح وفترة السماح
    /// </summary>
    public static DateTime TruncateToMinute(DateTime dt) =>
        new(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0, dt.Kind);

    /// <summary>
    /// يحسب يوم العمل الذكي: أي بصمة قبل الحد الفاصل (مثلاً 06:00 صباحاً) تُنسب ليوم العمل السابق
    /// </summary>
    public DateOnly GetSmartWorkDate(DateTime punchTime, TimeSpan dayCutoffTime)
    {
        return punchTime.TimeOfDay < dayCutoffTime
            ? DateOnly.FromDateTime(punchTime.Date.AddDays(-1))
            : DateOnly.FromDateTime(punchTime.Date);
    }

    /// <summary>
    /// يحسب بداية ونهاية الوردية المتوقعة ليوم عمل محدد مع معالجة الورديات الليلية وما بعد منتصف الليل بدقة
    /// </summary>
    public static (DateTime ExpectedStart, DateTime ExpectedEnd) GetExpectedShiftWindow(DateOnly workDate, Shift shift)
    {
        var expectedStart = workDate.ToDateTime(TimeOnly.FromTimeSpan(shift.StartTime));
        if (shift.StartTime < shift.DayCutoffTime)
            expectedStart = expectedStart.AddDays(1);

        var expectedEnd = workDate.ToDateTime(TimeOnly.FromTimeSpan(shift.EndTime));
        if (shift.EndTime < shift.DayCutoffTime || expectedEnd <= expectedStart)
            expectedEnd = expectedEnd.AddDays(1);

        return (expectedStart, expectedEnd);
    }

    /// <summary>
    /// مصدر الحقيقة الموحّد لحساب ساعات العمل والتأخير والانصراف المبكر والإضافي (للحساب التلقائي والتعديل اليدوي معاً).
    /// الحضور المبكر قبل بداية الوردية يُحتسب بدءاً من وقت البداية الرسمي دون أي إضافي؛ الإضافي يُحتسب فقط بعد نهاية الوردية الرسمية وبعد استيفاء الساعات المطلوبة.
    /// </summary>
    public static void ApplyMetrics(
        DailyAttendance daily,
        DateOnly workDate,
        Shift shift,
        PayrollPolicy policy,
        int permissionMinutes = 0)
    {
        if (!daily.CheckIn.HasValue || !daily.CheckOut.HasValue)
        {
            daily.WorkedMinutes = 0;
            daily.LateMinutes = 0;
            daily.EarlyLeaveMinutes = 0;
            daily.OvertimeMinutes = 0;
            return;
        }

        int requiredShiftMinutes = (int)Math.Round(Math.Max(1.0, shift.RequiredDailyHours) * 60.0);
        int overtimeThreshold = Math.Max(0, policy.OvertimeMinThresholdMinutes);
        int permMins = Math.Max(0, permissionMinutes);

        var (expectedStart, expectedEnd) = GetExpectedShiftWindow(workDate, shift);
        var checkInMin = TruncateToMinute(daily.CheckIn.Value);
        var checkOutMin = TruncateToMinute(daily.CheckOut.Value);
        var expectedStartMin = TruncateToMinute(expectedStart);
        var expectedEndMin = TruncateToMinute(expectedEnd);

        // الحضور المبكر قبل ميعاد البداية الرسمي يُحتسب من بداية الوردية دون أي إضافي
        var effectiveCheckIn = checkInMin < expectedStartMin ? expectedStartMin : checkInMin;
        daily.WorkedMinutes = (int)Math.Max(0, (checkOutMin - effectiveCheckIn).TotalMinutes);

        // حساب التأخير مع خصم دقائق الإذن ومراعاة فترة السماح
        var lateDiff = (int)(checkInMin - expectedStartMin).TotalMinutes;
        int usedForLate = lateDiff > 0 ? Math.Min(lateDiff, permMins) : 0;
        lateDiff -= usedForLate;
        int remainingPerm = permMins - usedForLate;
        daily.LateMinutes = lateDiff > Math.Max(0, shift.GracePeriodMinutes) ? lateDiff : 0;

        // حساب الانصراف المبكر مع الاستفادة من بقية دقائق الإذن ومراعاة فترة السماح (انصراف)
        var earlyDiff = (int)(expectedEndMin - checkOutMin).TotalMinutes;
        if (earlyDiff > 0 && remainingPerm > 0)
            earlyDiff = Math.Max(0, earlyDiff - remainingPerm);
        daily.EarlyLeaveMinutes = earlyDiff > Math.Max(0, shift.EarlyLeaveGracePeriodMinutes) ? earlyDiff : 0;

        // الإضافي يُحتسب فقط بعد نهاية الوردية الرسمية وبعد استيفاء ساعات العمل المطلوبة للوردية
        var overtimeDiff = (int)(checkOutMin - expectedEndMin).TotalMinutes;
        var netExtraOverShift = Math.Max(0, daily.WorkedMinutes - requiredShiftMinutes);
        var effectiveOvertime = Math.Min(Math.Max(0, overtimeDiff), netExtraOverShift);
        daily.OvertimeMinutes = effectiveOvertime >= overtimeThreshold ? effectiveOvertime : 0;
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
        int overtimeThreshold = Math.Max(0, policy.OvertimeMinThresholdMinutes);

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
                if (groupedPunches.TryGetValue(date, out var holidayPunches) && holidayPunches.Count > 0)
                {
                    daily.TotalPunchesCount = holidayPunches.Count;
                    daily.CheckIn = holidayPunches.First().Timestamp;
                    if (holidayPunches.Count >= 2)
                    {
                        daily.CheckOut = holidayPunches.Last().Timestamp;
                        var inMin = TruncateToMinute(daily.CheckIn.Value);
                        var outMin = TruncateToMinute(daily.CheckOut.Value);
                        daily.WorkedMinutes = (int)Math.Max(0, (outMin - inMin).TotalMinutes);
                        daily.OvertimeMinutes = daily.WorkedMinutes >= overtimeThreshold ? daily.WorkedMinutes : 0;
                    }
                }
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

            int permMins = 0;
            if (leaveMap.TryGetValue(date, out var permLeaves))
            {
                permMins = permLeaves
                    .Where(l => l.Type == LeaveType.Permission)
                    .Sum(l => Math.Max(0, l.PermissionMinutes));
            }

            ApplyMetrics(daily, date, shift, policy, permMins);
            results.Add(daily);
        }

        return results;
    }
}
