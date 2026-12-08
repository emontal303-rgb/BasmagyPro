namespace BasmagyPro.Desktop.Services;

public static class DateRangeHelper
{
    public static (DateTime From, DateTime To) GetCurrentWorkWeek(DateTime? reference = null)
    {
        var today = (reference ?? DateTime.Today).Date;
        int daysSinceSaturday = ((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        var saturday = today.AddDays(-daysSinceSaturday);
        var thursday = saturday.AddDays(5);
        return (saturday, thursday);
    }

    public static (DateTime From, DateTime To) GetCurrentMonth(DateTime? reference = null)
    {
        var today = (reference ?? DateTime.Today).Date;
        var first = new DateTime(today.Year, today.Month, 1);
        var last = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        return (first, last);
    }
}
