namespace BasmagyPro.Desktop.Services;

public static class DateRangeHelper
{
    public static (DateTime From, DateTime To) GetCurrentWorkWeek(DateTime? reference = null, DayOfWeek weeklyOffDay = DayOfWeek.Friday)
    {
        var today = (reference ?? DateTime.Today).Date;
        var weekStartDay = (DayOfWeek)(((int)weeklyOffDay + 1) % 7);
        int daysSinceStart = ((int)today.DayOfWeek - (int)weekStartDay + 7) % 7;
        var start = today.AddDays(-daysSinceStart);
        var end = start.AddDays(5);
        return (start, end);
    }

    public static (DateTime From, DateTime To) GetCurrentMonth(DateTime? reference = null)
    {
        var today = (reference ?? DateTime.Today).Date;
        var first = new DateTime(today.Year, today.Month, 1);
        var last = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        return (first, last);
    }
}
