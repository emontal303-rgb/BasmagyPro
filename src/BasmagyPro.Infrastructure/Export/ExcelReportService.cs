using BasmagyPro.Application.DTOs;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using ClosedXML.Excel;

namespace BasmagyPro.Infrastructure.Export;

public class ExcelReportService
{
    public void ExportPayrollToExcel(IEnumerable<PayrollSummaryDto> rows, string outputPath, string periodTitle)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("كشف الرواتب");
        ws.RightToLeft = true;

        ws.Cell(1, 1).Value = $"كشف الرواتب - {periodTitle}";
        ws.Range(1, 1, 1, 16).Merge().Style.Font.SetBold().Font.SetFontSize(14);

        string[] headers = { "الكود", "الاسم", "القسم", "الأساسي", "حضور", "غياب", "إجازات", "نقص بصمة", "التأخير (د)", "انصراف مبكر (د)", "الإضافي", "المكافآت", "السلف", "الجزاءات", "إجمالي الخصومات", "الصافي" };
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
            cell.Style.Font.FontColor = XLColor.White;
        }

        int rowIdx = 4;
        foreach (var item in rows)
        {
            ws.Cell(rowIdx, 1).Value = item.DeviceUserId;
            ws.Cell(rowIdx, 2).Value = item.ArabicName;
            ws.Cell(rowIdx, 3).Value = item.Department;
            ws.Cell(rowIdx, 4).Value = item.BaseSalary;
            ws.Cell(rowIdx, 5).Value = item.PresentDays;
            ws.Cell(rowIdx, 6).Value = item.AbsentDays;
            ws.Cell(rowIdx, 7).Value = item.LeaveDays;
            ws.Cell(rowIdx, 8).Value = item.MissingPunchDays;
            ws.Cell(rowIdx, 9).Value = item.TotalLateMinutes;
            ws.Cell(rowIdx, 10).Value = item.TotalEarlyLeaveMinutes;
            ws.Cell(rowIdx, 11).Value = item.OvertimeAmount;
            ws.Cell(rowIdx, 12).Value = item.BonusAmount;
            ws.Cell(rowIdx, 13).Value = item.AdvancesAmount;
            ws.Cell(rowIdx, 14).Value = item.PenaltiesAmount;
            ws.Cell(rowIdx, 15).Value = item.TotalDeductions;
            ws.Cell(rowIdx, 16).Value = item.NetSalary;
            ws.Cell(rowIdx, 16).Style.Font.Bold = true;

            ws.Cell(rowIdx, 4).Style.NumberFormat.Format = "#,##0";
            for (int c = 11; c <= 16; c++)
                ws.Cell(rowIdx, c).Style.NumberFormat.Format = "#,##0";

            rowIdx++;
        }

        ws.Columns().AdjustToContents();
        wb.SaveAs(outputPath);
    }

    public void ExportAttendanceToExcel(IEnumerable<DailyAttendance> rows, string outputPath, string periodTitle)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("سجل الحضور والانصراف");
        ws.RightToLeft = true;

        ws.Cell(1, 1).Value = $"سجل الحضور والانصراف - {periodTitle}";
        ws.Range(1, 1, 1, 11).Merge().Style.Font.SetBold().Font.SetFontSize(14);

        string[] headers = { "الكود", "اسم الموظف", "التاريخ", "الدخول", "الخروج", "ساعات العمل", "التأخير (د)", "انصراف مبكر (د)", "الإضافي (د)", "الحالة", "ملاحظة" };
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
            cell.Style.Font.FontColor = XLColor.White;
        }

        int rowIdx = 4;
        foreach (var r in rows)
        {
            ws.Cell(rowIdx, 1).Value = r.Employee?.DeviceUserId ?? 0;
            ws.Cell(rowIdx, 2).Value = r.Employee?.ArabicName ?? "";
            ws.Cell(rowIdx, 3).Value = r.WorkDate.ToString("yyyy-MM-dd");
            ws.Cell(rowIdx, 4).Value = r.CheckIn?.ToString("HH:mm") ?? "-";
            ws.Cell(rowIdx, 5).Value = r.CheckOut?.ToString("HH:mm") ?? "-";
            ws.Cell(rowIdx, 6).Value = $"{r.WorkedMinutes / 60:D2}:{r.WorkedMinutes % 60:D2}";
            ws.Cell(rowIdx, 7).Value = r.LateMinutes;
            ws.Cell(rowIdx, 8).Value = r.EarlyLeaveMinutes;
            ws.Cell(rowIdx, 9).Value = r.OvertimeMinutes;
            ws.Cell(rowIdx, 10).Value = StatusToArabic(r.Status);
            ws.Cell(rowIdx, 11).Value = r.EditReason ?? "";
            rowIdx++;
        }

        ws.Columns().AdjustToContents();
        wb.SaveAs(outputPath);
    }

    private static string StatusToArabic(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "حضور",
        AttendanceStatus.Absent => "غياب",
        AttendanceStatus.MissingPunch => "نقص بصمة",
        AttendanceStatus.WeeklyOff => "إجازة أسبوعية",
        AttendanceStatus.Leave => "إجازة",
        AttendanceStatus.Holiday => "عطلة رسمية",
        _ => status.ToString()
    };
}
