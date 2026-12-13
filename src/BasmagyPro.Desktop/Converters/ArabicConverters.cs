using System.Globalization;
using System.Windows;
using System.Windows.Data;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Desktop.Converters;

public class ArabicEnumConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            SalaryPeriod.Weekly => "أسبوعي",
            SalaryPeriod.Monthly => "شهري",
            SalaryCalculationMethod.FixedWithDeductions => "ثابت مع خصومات",
            SalaryCalculationMethod.ActualWorkedMinutes => "بالدقيقة الفعلية",
            SalaryCalculationMethod.ActualWorkedHours => "بالساعة الفعلية",
            DeductionMode.PerActualMinute => "بالدقيقة الفعلية",
            DeductionMode.BySlabs => "بالشرائح",
            SlabPenaltyUnit.Minutes => "دقيقة",
            SlabPenaltyUnit.Hours => "ساعة",
            SlabPenaltyUnit.Days => "يوم",
            OvertimeUnit.Hours => "ساعة",
            OvertimeUnit.Minutes => "دقيقة",
            AttendanceStatus.Present => "حضور",
            AttendanceStatus.Absent => "غياب",
            AttendanceStatus.MissingPunch => "نقص بصمة",
            AttendanceStatus.WeeklyOff => "إجازة أسبوعية",
            AttendanceStatus.Leave => "إجازة",
            AttendanceStatus.Holiday => "عطلة رسمية",
            LeaveType.Annual => "سنوية",
            LeaveType.Sick => "مرضية",
            LeaveType.Casual => "عارضة",
            LeaveType.Permission => "إذن تأخير",
            LeaveType.Unpaid => "بدون أجر",
            DayOfWeek.Saturday => "السبت",
            DayOfWeek.Sunday => "الأحد",
            DayOfWeek.Monday => "الاثنين",
            DayOfWeek.Tuesday => "الثلاثاء",
            DayOfWeek.Wednesday => "الأربعاء",
            DayOfWeek.Thursday => "الخميس",
            DayOfWeek.Friday => "الجمعة",
            UserRole.Admin => "مدير النظام",
            UserRole.User => "مستخدم",
            AdjustmentType.Bonus => "مكافأة",
            AdjustmentType.Advance => "سُلفة",
            AdjustmentType.Penalty => "جزاء / خصم",
            AdvanceRepaymentMode.FullNextPayroll => "خصم كامل مع الراتب القادم",
            AdvanceRepaymentMode.Installments => "تقسيط على دفعات",
            bool b => b ? "نعم" : "لا",
            _ => value?.ToString() ?? string.Empty
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class MinutesToHoursConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int mins)
            return $"{mins / 60:D2}:{mins % 60:D2}";
        return "00:00";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class ArabicDayOfWeekConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        DayOfWeek? day = value switch
        {
            DateOnly d => d.DayOfWeek,
            DateTime dt => dt.DayOfWeek,
            DayOfWeek dw => dw,
            _ => null
        };
        return day switch
        {
            DayOfWeek.Saturday => "السبت",
            DayOfWeek.Sunday => "الأحد",
            DayOfWeek.Monday => "الاثنين",
            DayOfWeek.Tuesday => "الثلاثاء",
            DayOfWeek.Wednesday => "الأربعاء",
            DayOfWeek.Thursday => "الخميس",
            DayOfWeek.Friday => "الجمعة",
            _ => string.Empty
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class IsTimeEditAuditActionConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string action) return false;
        return action.Contains("تعديل بصمة", StringComparison.Ordinal) ||
               action.Contains("وردية", StringComparison.Ordinal);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}
