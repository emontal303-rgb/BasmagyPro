using BasmagyPro.Application.DTOs;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BasmagyPro.Infrastructure.Export;

public class PdfReportService
{
    private static bool _fontsRegistered;
    private static readonly object _fontLock = new();

    private static void EnsureFontsRegistered()
    {
        if (_fontsRegistered) return;
        lock (_fontLock)
        {
            if (_fontsRegistered) return;

            var asm = typeof(PdfReportService).Assembly;
            var embeddedTtfNames = asm.GetManifestResourceNames()
                .Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (embeddedTtfNames.Count > 0)
            {
                foreach (var resName in embeddedTtfNames)
                {
                    using var stream = asm.GetManifestResourceStream(resName);
                    if (stream != null)
                        FontManager.RegisterFont(stream);
                }
            }
            else
            {
                var fontsDir = Path.Combine(AppContext.BaseDirectory, "Resources", "Fonts");
                foreach (var fileName in new[] { "Cairo-Regular.ttf", "Cairo-SemiBold.ttf", "Cairo-Bold.ttf" })
                {
                    var path = Path.Combine(fontsDir, fileName);
                    if (File.Exists(path))
                    {
                        using var stream = File.OpenRead(path);
                        FontManager.RegisterFont(stream);
                    }
                }
            }
            _fontsRegistered = true;
        }
    }

    public void ExportPayrollToPdf(IEnumerable<PayrollSummaryDto> rows, string outputPath, string companyName, string periodTitle, string? logoPath = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        EnsureFontsRegistered();
        var list = rows.ToList();
        var logoBytes = TryLoadLogoBytes(logoPath);

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily("Cairo").FontSize(9));

                page.Header().BorderBottom(1).BorderColor("#CBD5E1").PaddingBottom(8).Row(row =>
                {
                    row.RelativeItem().AlignMiddle().Column(col =>
                    {
                        col.Item().Text(companyName).Bold().FontSize(16).FontColor("#1B365D");
                        col.Item().Text($"كشف الرواتب — {periodTitle}").FontSize(12);
                    });

                    if (logoBytes != null)
                    {
                        row.ConstantItem(72).Height(44).AlignMiddle().AlignLeft()
                            .Image(logoBytes).FitArea();
                    }
                });

                page.Content().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(34);
                        cols.RelativeColumn(1.7f);
                        cols.RelativeColumn(0.95f);
                        cols.RelativeColumn(0.65f);
                        cols.RelativeColumn(0.65f);
                        cols.RelativeColumn(0.65f);
                        cols.RelativeColumn(0.85f);
                        cols.RelativeColumn(0.85f);
                        cols.RelativeColumn(0.85f);
                        cols.RelativeColumn(0.85f);
                        cols.RelativeColumn(0.95f);
                        cols.RelativeColumn(1.0f);
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "الكود", "الاسم", "الأساسي", "حضور", "غياب", "إجازات", "الإضافي", "المكافآت", "السلف", "الجزاءات", "الخصومات", "الصافي" })
                            h.Cell().Background("#1B365D").Padding(4).Text(title).FontColor(Colors.White).Bold();
                    });

                    foreach (var r in list)
                    {
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.DeviceUserId.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.ArabicName);
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.BaseSalary:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.PresentDays.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.AbsentDays.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.LeaveDays.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.OvertimeAmount:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.BonusAmount:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.AdvancesAmount:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.PenaltiesAmount:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.TotalDeductions:N2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.NetSalary:N2}").Bold();
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Basmagy Pro — صفحة ");
                    x.CurrentPageNumber();
                });
            });
        }).GeneratePdf(outputPath);
    }

    public void ExportPayslipToPdf(PayrollSummaryDto row, string outputPath, string companyName, string periodTitle, string? logoPath = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        EnsureFontsRegistered();
        var logoBytes = TryLoadLogoBytes(logoPath);

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A5.Landscape());
                page.Margin(20);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily("Cairo").FontSize(10));

                page.Header().BorderBottom(1).BorderColor("#CBD5E1").PaddingBottom(8).Row(r =>
                {
                    r.RelativeItem().AlignMiddle().Column(col =>
                    {
                        col.Item().Text(companyName).Bold().FontSize(15).FontColor("#0F172A");
                        col.Item().Text($"قسيمة راتب موظف — {periodTitle}").FontSize(11).FontColor("#2563EB");
                    });

                    if (logoBytes != null)
                    {
                        r.ConstantItem(64).Height(40).AlignMiddle().AlignLeft()
                            .Image(logoBytes).FitArea();
                    }
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(8).Row(info =>
                    {
                        info.RelativeItem().Text($"الاسم: {row.ArabicName}").Bold();
                        info.RelativeItem().Text($"الكود: {row.DeviceUserId}");
                        info.RelativeItem().Text($"القسم: {row.Department}");
                    });

                    col.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(2);
                            cols.RelativeColumn(1);
                            cols.RelativeColumn(2);
                            cols.RelativeColumn(1);
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background("#0F172A").Padding(5).Text("المستحقات").FontColor(Colors.White).Bold();
                            h.Cell().Background("#0F172A").Padding(5).Text("القيمة").FontColor(Colors.White).Bold();
                            h.Cell().Background("#0F172A").Padding(5).Text("الاستقطاعات / الإحصائيات").FontColor(Colors.White).Bold();
                            h.Cell().Background("#0F172A").Padding(5).Text("القيمة").FontColor(Colors.White).Bold();
                        });

                        void AddRow(string eLabel, string eVal, string dLabel, string dVal)
                        {
                            table.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(5).Text(eLabel);
                            table.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(5).Text(eVal);
                            table.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(5).Text(dLabel);
                            table.Cell().BorderBottom(1).BorderColor("#E2E8F0").Padding(5).Text(dVal);
                        }

                        AddRow("الراتب الأساسي", $"{row.BaseSalary:N2}", "أيام الحضور / الغياب", $"{row.PresentDays} / {row.AbsentDays}");
                        AddRow("بدل الإضافي", $"{row.OvertimeAmount:N2}", "تأخير / انصراف مبكر (د)", $"{row.TotalLateMinutes} / {row.TotalEarlyLeaveMinutes}");
                        AddRow("المكافآت", $"{row.BonusAmount:N2}", "السلف / الجزاءات", $"{row.AdvancesAmount:N2} / {row.PenaltiesAmount:N2}");
                        AddRow("نقص البصمة (أيام)", $"{row.MissingPunchDays}", "إجمالي الخصومات والسلف", $"{row.TotalDeductions:N2}");
                    });

                    col.Item().PaddingTop(12).Background("#EFF6FF").Border(1).BorderColor("#93C5FD").Padding(10)
                        .Row(net =>
                        {
                            net.RelativeItem().Text("صافي الراتب المستحق").Bold().FontSize(13).FontColor("#0F172A");
                            net.ConstantItem(140).AlignLeft().Text($"{row.NetSalary:N2}").Bold().FontSize(15).FontColor("#16A34A");
                        });
                });

                page.Footer().AlignCenter().Text($"Basmagy Pro — {DateTime.Now:yyyy-MM-dd HH:mm}").FontSize(8).FontColor("#64748B");
            });
        }).GeneratePdf(outputPath);
    }

    public void ExportAttendanceToPdf(IEnumerable<DailyAttendance> rows, string outputPath, string companyName, string periodTitle, string? logoPath = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        EnsureFontsRegistered();
        var list = rows.ToList();
        var logoBytes = TryLoadLogoBytes(logoPath);

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily("Cairo").FontSize(9));

                page.Header().BorderBottom(1).BorderColor("#CBD5E1").PaddingBottom(8).Row(row =>
                {
                    row.RelativeItem().AlignMiddle().Column(col =>
                    {
                        col.Item().Text(companyName).Bold().FontSize(16).FontColor("#1B365D");
                        col.Item().Text($"سجل الحضور والانصراف — {periodTitle}").FontSize(11);
                    });

                    if (logoBytes != null)
                    {
                        row.ConstantItem(72).Height(44).AlignMiddle().AlignLeft()
                            .Image(logoBytes).FitArea();
                    }
                });

                page.Content().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(36);     // الكود
                        cols.RelativeColumn(1.6f);   // اسم الموظف
                        cols.ConstantColumn(68);     // التاريخ
                        cols.ConstantColumn(44);     // الدخول
                        cols.ConstantColumn(44);     // الخروج
                        cols.ConstantColumn(56);     // ساعات العمل
                        cols.ConstantColumn(52);     // التأخير
                        cols.ConstantColumn(62);     // انصراف مبكر
                        cols.ConstantColumn(52);     // الإضافي
                        cols.RelativeColumn(0.95f);  // الحالة
                        cols.RelativeColumn(1.2f);   // ملاحظة
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "الكود", "اسم الموظف", "التاريخ", "الدخول", "الخروج", "العمل", "التأخير (د)", "مبكر (د)", "الإضافي (د)", "الحالة", "ملاحظة" })
                            h.Cell().Background("#1B365D").Padding(4).Text(title).FontColor(Colors.White).Bold();
                    });

                    foreach (var r in list)
                    {
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text((r.Employee?.DeviceUserId ?? 0).ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.Employee?.ArabicName ?? "");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.WorkDate.ToString("yyyy-MM-dd"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.CheckIn?.ToString("HH:mm") ?? "-");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.CheckOut?.ToString("HH:mm") ?? "-");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text($"{r.WorkedMinutes / 60:D2}:{r.WorkedMinutes % 60:D2}");
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.LateMinutes.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.EarlyLeaveMinutes.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.OvertimeMinutes.ToString());
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(StatusToArabic(r.Status));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(r.EditReason ?? "");
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Basmagy Pro — صفحة ");
                    x.CurrentPageNumber();
                });
            });
        }).GeneratePdf(outputPath);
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

    private static byte[]? TryLoadLogoBytes(string? logoPath)
    {
        if (string.IsNullOrWhiteSpace(logoPath) || !File.Exists(logoPath))
            return null;
        try
        {
            return File.ReadAllBytes(logoPath);
        }
        catch
        {
            return null;
        }
    }
}
