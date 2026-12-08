using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BasmagyPro.Application.DTOs;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Desktop.Views;

public partial class EmployeePayrollDetailsDialog : Window
{
    private readonly PayrollSummaryDto _summary;
    private readonly DateOnly _fromDate;
    private readonly DateOnly _toDate;
    private readonly string _periodTitle;
    private readonly string _companyName;
    private readonly string? _logoPath;
    private readonly string _shiftSummary;
    private readonly List<AttendanceDetailRow> _attendanceRows;
    private readonly List<AdjustmentDetailRow> _adjustmentRows;
    private readonly List<LeaveDetailRow> _leaveRows;

    private sealed class AttendanceDetailRow
    {
        public string WorkDateDisplay { get; init; } = "";
        public string DayNameArabic { get; init; } = "";
        public string CheckInDisplay { get; init; } = "-";
        public string CheckOutDisplay { get; init; } = "-";
        public string WorkedDisplay { get; init; } = "00:00";
        public int LateMinutes { get; init; }
        public int EarlyLeaveMinutes { get; init; }
        public int OvertimeMinutes { get; init; }
        public AttendanceStatus Status { get; init; }
        public string StatusArabic { get; init; } = "";
        public string Notes { get; init; } = "";
    }

    private sealed class AdjustmentDetailRow
    {
        public string DateDisplay { get; init; } = "";
        public string TypeArabic { get; init; } = "";
        public decimal Amount { get; init; }
        public string Notes { get; init; } = "";
    }

    private sealed class LeaveDetailRow
    {
        public string DateDisplay { get; init; } = "";
        public string TypeArabic { get; init; } = "";
        public int PermissionMinutes { get; init; }
        public string Notes { get; init; } = "";
    }

    public EmployeePayrollDetailsDialog(
        PayrollSummaryDto summary,
        DateOnly fromDate,
        DateOnly toDate,
        string periodTitle,
        string companyName,
        string? logoPath,
        string shiftSummary,
        IEnumerable<DailyAttendance> attendanceRecords,
        IEnumerable<SalaryAdjustment> adjustments,
        IEnumerable<LeaveRecord> leaves)
    {
        InitializeComponent();

        _summary = summary;
        _fromDate = fromDate;
        _toDate = toDate;
        _periodTitle = periodTitle;
        _companyName = companyName;
        _logoPath = logoPath;
        _shiftSummary = shiftSummary;

        _attendanceRows = attendanceRecords
            .OrderBy(a => a.WorkDate)
            .Select(a => new AttendanceDetailRow
            {
                WorkDateDisplay = a.WorkDate.ToString("yyyy-MM-dd"),
                DayNameArabic = GetArabicDayName(a.WorkDate.DayOfWeek),
                CheckInDisplay = a.CheckIn?.ToString("HH:mm") ?? "-",
                CheckOutDisplay = a.CheckOut?.ToString("HH:mm") ?? "-",
                WorkedDisplay = $"{a.WorkedMinutes / 60:D2}:{a.WorkedMinutes % 60:D2}",
                LateMinutes = a.LateMinutes,
                EarlyLeaveMinutes = a.EarlyLeaveMinutes,
                OvertimeMinutes = a.OvertimeMinutes,
                Status = a.Status,
                StatusArabic = StatusToArabic(a.Status),
                Notes = a.EditReason ?? ""
            })
            .ToList();

        _adjustmentRows = adjustments
            .OrderBy(a => a.Date)
            .Select(a => new AdjustmentDetailRow
            {
                DateDisplay = a.Date.ToString("yyyy-MM-dd"),
                TypeArabic = AdjustmentTypeToArabic(a.Type),
                Amount = a.Amount,
                Notes = a.Notes
            })
            .ToList();

        _leaveRows = leaves
            .OrderBy(l => l.Date)
            .Select(l => new LeaveDetailRow
            {
                DateDisplay = l.Date.ToString("yyyy-MM-dd"),
                TypeArabic = LeaveTypeToArabic(l.Type),
                PermissionMinutes = l.PermissionMinutes,
                Notes = l.Notes
            })
            .ToList();

        BindSummary();
        AttendanceGrid.ItemsSource = _attendanceRows;
        AdjustmentsGrid.ItemsSource = _adjustmentRows;
        LeavesGrid.ItemsSource = _leaveRows;
    }

    private void BindSummary()
    {
        Title = $"التفاصيل الشاملة — {_summary.ArabicName}";
        EmployeeNameText.Text = _summary.ArabicName;
        var dept = string.IsNullOrWhiteSpace(_summary.Department) ? "غير محدد" : _summary.Department;
        EmployeeMetaText.Text = $"كود: {_summary.DeviceUserId}  |  القسم: {dept}  |  {_shiftSummary}  |  الفترة: {_fromDate:yyyy-MM-dd} إلى {_toDate:yyyy-MM-dd}";

        NetSalaryText.Text = $"{_summary.NetSalary:N2}";
        BaseSalaryText.Text = $"{_summary.BaseSalary:N2}";

        decimal totalEarnings = _summary.OvertimeAmount + _summary.BonusAmount;
        EarningsText.Text = $"{totalEarnings:N2}";
        EarningsSubText.Text = $"إضافي: {_summary.OvertimeAmount:N2} | مكافآت: {_summary.BonusAmount:N2}";

        DeductionsText.Text = $"{_summary.TotalDeductions:N2}";
        DeductionsSubText.Text = $"سلف: {_summary.AdvancesAmount:N2} | جزاءات: {_summary.PenaltiesAmount:N2}";

        DaysSummaryText.Text = $"حضور {_summary.PresentDays} / غياب {_summary.AbsentDays}";
        DaysSubText.Text = $"إجازات: {_summary.LeaveDays} | نقص بصمة: {_summary.MissingPunchDays}";

        HoursSummaryText.Text = $"{_summary.TotalWorkedMinutes / 60:D2}:{_summary.TotalWorkedMinutes % 60:D2} س";
        HoursSubText.Text = $"تأخير: {_summary.TotalLateMinutes} د | إضافي: {_summary.TotalOvertimeMinutes} د";
    }

    private void PrintDetails_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;

        var doc = BuildPrintDocument();
        doc.PageWidth = dlg.PrintableAreaWidth;
        doc.PageHeight = dlg.PrintableAreaHeight;
        doc.ColumnWidth = dlg.PrintableAreaWidth;
        doc.PagePadding = new Thickness(32);

        dlg.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"بيان راتب وحضور - {_summary.ArabicName}");
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private FlowDocument BuildPrintDocument()
    {
        var navyBrush = BrushFrom("#1B365D");
        var darkBrush = BrushFrom("#0F172A");
        var mutedBrush = BrushFrom("#64748B");
        var borderBrush = BrushFrom("#CBD5E1");
        var lightBorderBrush = BrushFrom("#E2E8F0");
        var softBgBrush = BrushFrom("#F8FAFC");
        var greenBrush = BrushFrom("#16A34A");
        var redBrush = BrushFrom("#DC2626");
        var orangeBrush = BrushFrom("#EA580C");

        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Cairo, Segoe UI, Tahoma"),
            FontSize = 10
        };

        // 1. ترويسة الشركة والتقرير
        var headerTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 10) };
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(90) });
        var headerRg = new TableRowGroup();
        var headerRow = new TableRow();

        var titlePara = new Paragraph { Margin = new Thickness(0) };
        titlePara.Inlines.Add(new Run(_companyName + "\n") { FontSize = 16, FontWeight = FontWeights.Bold, Foreground = navyBrush });
        titlePara.Inlines.Add(new Run("بيان تفصيلي بالراتب والحضور والانصراف\n") { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = BrushFrom("#2563EB") });
        titlePara.Inlines.Add(new Run($"الفترة: {_periodTitle}  ({_fromDate:yyyy-MM-dd} إلى {_toDate:yyyy-MM-dd})  —  تاريخ الطباعة: {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}") { FontSize = 9, Foreground = mutedBrush });
        headerRow.Cells.Add(new TableCell(titlePara) { BorderBrush = borderBrush, BorderThickness = new Thickness(0, 0, 0, 1.5), Padding = new Thickness(0, 0, 0, 8) });

        var logoCell = new TableCell { BorderBrush = borderBrush, BorderThickness = new Thickness(0, 0, 0, 1.5), Padding = new Thickness(0, 0, 0, 8) };
        if (!string.IsNullOrWhiteSpace(_logoPath) && File.Exists(_logoPath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(_logoPath, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                var img = new Image { Source = bmp, Height = 46, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
                logoCell.Blocks.Add(new BlockUIContainer(img));
            }
            catch { }
        }
        headerRow.Cells.Add(logoCell);
        headerRg.Rows.Add(headerRow);
        headerTable.RowGroups.Add(headerRg);
        doc.Blocks.Add(headerTable);

        // 2. بطاقة بيانات الموظف
        var dept = string.IsNullOrWhiteSpace(_summary.Department) ? "غير محدد" : _summary.Department;
        var infoPara = new Paragraph
        {
            Background = softBgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 10)
        };
        infoPara.Inlines.Add(new Run($"الموظف: {_summary.ArabicName}") { FontWeight = FontWeights.Bold, FontSize = 11, Foreground = darkBrush });
        infoPara.Inlines.Add(new Run($"    |    الكود: {_summary.DeviceUserId}    |    القسم: {dept}    |    {_shiftSummary}") { Foreground = BrushFrom("#334155") });
        doc.Blocks.Add(infoPara);

        // 3. جدول الملخص المالي وإحصائيات الحضور
        var summaryTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(0.8), Margin = new Thickness(0, 0, 0, 10) };
        summaryTable.Columns.Add(new TableColumn { Width = new GridLength(1.6, GridUnitType.Star) });
        summaryTable.Columns.Add(new TableColumn { Width = new GridLength(1.0, GridUnitType.Star) });
        summaryTable.Columns.Add(new TableColumn { Width = new GridLength(1.6, GridUnitType.Star) });
        summaryTable.Columns.Add(new TableColumn { Width = new GridLength(1.0, GridUnitType.Star) });

        var sHeadGroup = new TableRowGroup();
        var sHeadRow = new TableRow { Background = navyBrush };
        foreach (var h in new[] { "المستحقات والراتب", "القيمة", "الاستقطاعات وإحصائيات الدوام", "القيمة" })
            sHeadRow.Cells.Add(MakeCell(h, true, Brushes.White, lightBorderBrush));
        sHeadGroup.Rows.Add(sHeadRow);
        summaryTable.RowGroups.Add(sHeadGroup);

        var sBodyGroup = new TableRowGroup();
        decimal attendanceDeductions = Math.Max(0m, _summary.TotalDeductions - _summary.AdvancesAmount - _summary.PenaltiesAmount);
        void AddSummaryPair(string l1, string v1, string l2, string v2, bool alt = false)
        {
            var r = new TableRow { Background = alt ? softBgBrush : Brushes.White };
            r.Cells.Add(MakeCell(l1, false, darkBrush, lightBorderBrush));
            r.Cells.Add(MakeCell(v1, true, darkBrush, lightBorderBrush));
            r.Cells.Add(MakeCell(l2, false, darkBrush, lightBorderBrush));
            r.Cells.Add(MakeCell(v2, true, darkBrush, lightBorderBrush));
            sBodyGroup.Rows.Add(r);
        }

        AddSummaryPair("الراتب الأساسي", $"{_summary.BaseSalary:N2}", "أيام الحضور / الغياب / الإجازات", $"{_summary.PresentDays} / {_summary.AbsentDays} / {_summary.LeaveDays}");
        AddSummaryPair("بدل الإضافي", $"{_summary.OvertimeAmount:N2}", "نقص البصمة (أيام)", $"{_summary.MissingPunchDays}", true);
        AddSummaryPair("المكافآت", $"{_summary.BonusAmount:N2}", "إجمالي التأخير / الانصراف المبكر", $"{_summary.TotalLateMinutes} د / {_summary.TotalEarlyLeaveMinutes} د");
        AddSummaryPair("إجمالي ساعات العمل الفعلية", $"{_summary.TotalWorkedMinutes / 60:D2}:{_summary.TotalWorkedMinutes % 60:D2}", "خصم الحضور والتأخير والغياب", $"{attendanceDeductions:N2}", true);
        AddSummaryPair("إجمالي المستحقات", $"{_summary.BaseSalary + _summary.OvertimeAmount + _summary.BonusAmount:N2}", "السلف / الجزاءات", $"{_summary.AdvancesAmount:N2} / {_summary.PenaltiesAmount:N2}");
        summaryTable.RowGroups.Add(sBodyGroup);
        doc.Blocks.Add(summaryTable);

        // 4. مربع صافي الراتب المستحق
        var netTable = new Table { CellSpacing = 0, Background = BrushFrom("#EFF6FF"), BorderBrush = BrushFrom("#3B82F6"), BorderThickness = new Thickness(1.2), Margin = new Thickness(0, 0, 0, 12) };
        netTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        netTable.Columns.Add(new TableColumn { Width = new GridLength(180) });
        var netRg = new TableRowGroup();
        var netRow = new TableRow();
        netRow.Cells.Add(new TableCell(new Paragraph(new Run("صافي الراتب المستحق للموظف") { FontWeight = FontWeights.Bold, FontSize = 12, Foreground = navyBrush }) { Margin = new Thickness(10, 7, 10, 7) }));
        netRow.Cells.Add(new TableCell(new Paragraph(new Run($"{_summary.NetSalary:N2}") { FontWeight = FontWeights.Bold, FontSize = 14, Foreground = greenBrush }) { Margin = new Thickness(10, 7, 10, 7), TextAlignment = TextAlignment.Left }));
        netRg.Rows.Add(netRow);
        netTable.RowGroups.Add(netRg);
        doc.Blocks.Add(netTable);

        // 5. جدول تفاصيل الحضور والانصراف اليومية
        doc.Blocks.Add(new Paragraph(new Run("تفاصيل الحضور والانصراف اليومية") { FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = navyBrush }) { Margin = new Thickness(0, 2, 0, 5) });

        var attTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(0.6), FontSize = 9 };
        double[] widths = { 66, 52, 42, 42, 46, 42, 42, 42, 68, 120 };
        foreach (var w in widths)
            attTable.Columns.Add(new TableColumn { Width = new GridLength(w) });

        var attHead = new TableRowGroup();
        var attHeadRow = new TableRow { Background = navyBrush };
        foreach (var h in new[] { "التاريخ", "اليوم", "دخول", "خروج", "العمل", "تأخير", "مبكر", "إضافي", "الحالة", "ملاحظات" })
            attHeadRow.Cells.Add(MakeCell(h, true, Brushes.White, lightBorderBrush));
        attHead.Rows.Add(attHeadRow);
        attTable.RowGroups.Add(attHead);

        var attBody = new TableRowGroup();
        int idx = 0;
        foreach (var r in _attendanceRows)
        {
            var rowBg = (idx++ % 2 == 1) ? softBgBrush : Brushes.White;
            var statusColor = r.Status switch
            {
                AttendanceStatus.Absent => redBrush,
                AttendanceStatus.MissingPunch => orangeBrush,
                AttendanceStatus.Present => greenBrush,
                _ => darkBrush
            };
            var tr = new TableRow { Background = rowBg };
            tr.Cells.Add(MakeCell(r.WorkDateDisplay, false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.DayNameArabic, false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.CheckInDisplay, false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.CheckOutDisplay, false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.WorkedDisplay, false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.LateMinutes.ToString(), false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.EarlyLeaveMinutes.ToString(), false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.OvertimeMinutes.ToString(), false, darkBrush, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.StatusArabic, true, statusColor, lightBorderBrush));
            tr.Cells.Add(MakeCell(r.Notes, false, mutedBrush, lightBorderBrush));
            attBody.Rows.Add(tr);
        }
        attTable.RowGroups.Add(attBody);
        doc.Blocks.Add(attTable);

        // 6. التسويات والإجازات (إن وجدت)
        if (_adjustmentRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("المكافآت والسلف والجزاءات") { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = navyBrush }) { Margin = new Thickness(0, 10, 0, 4) });
            var adjTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(0.6), FontSize = 9 };
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(80) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(80) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(80) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

            var adjHead = new TableRowGroup();
            var adjHr = new TableRow { Background = navyBrush };
            foreach (var h in new[] { "التاريخ", "النوع", "المبلغ", "ملاحظات" })
                adjHr.Cells.Add(MakeCell(h, true, Brushes.White, lightBorderBrush));
            adjHead.Rows.Add(adjHr);
            adjTable.RowGroups.Add(adjHead);

            var adjBody = new TableRowGroup();
            foreach (var a in _adjustmentRows)
            {
                var tr = new TableRow();
                tr.Cells.Add(MakeCell(a.DateDisplay, false, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell(a.TypeArabic, true, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell($"{a.Amount:N2}", false, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell(a.Notes, false, mutedBrush, lightBorderBrush));
                adjBody.Rows.Add(tr);
            }
            adjTable.RowGroups.Add(adjBody);
            doc.Blocks.Add(adjTable);
        }

        if (_leaveRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("الإجازات والأذونات") { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = navyBrush }) { Margin = new Thickness(0, 10, 0, 4) });
            var lvTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(0.6), FontSize = 9 };
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(80) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(100) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(80) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

            var lvHead = new TableRowGroup();
            var lvHr = new TableRow { Background = navyBrush };
            foreach (var h in new[] { "التاريخ", "النوع", "دقائق الإذن", "ملاحظات" })
                lvHr.Cells.Add(MakeCell(h, true, Brushes.White, lightBorderBrush));
            lvHead.Rows.Add(lvHr);
            lvTable.RowGroups.Add(lvHead);

            var lvBody = new TableRowGroup();
            foreach (var l in _leaveRows)
            {
                var tr = new TableRow();
                tr.Cells.Add(MakeCell(l.DateDisplay, false, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell(l.TypeArabic, true, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell(l.PermissionMinutes.ToString(), false, darkBrush, lightBorderBrush));
                tr.Cells.Add(MakeCell(l.Notes, false, mutedBrush, lightBorderBrush));
                lvBody.Rows.Add(tr);
            }
            lvTable.RowGroups.Add(lvBody);
            doc.Blocks.Add(lvTable);
        }

        // 7. تذييل التوقيعات
        var signTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 18, 0, 0) };
        signTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        signTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var signRg = new TableRowGroup();
        var signRow = new TableRow();
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("توقيع الموظف بالاستلام: ....................................") { FontSize = 10, Foreground = darkBrush })));
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("اعتماد الإدارة / الموارد البشرية: ....................................") { FontSize = 10, Foreground = darkBrush }) { TextAlignment = TextAlignment.Left }));
        signRg.Rows.Add(signRow);
        signTable.RowGroups.Add(signRg);
        doc.Blocks.Add(signTable);

        return doc;
    }

    private static TableCell MakeCell(string text, bool bold, Brush foreground, Brush border)
    {
        return new TableCell(new Paragraph(new Run(text))
        {
            Margin = new Thickness(4, 3.5, 4, 3.5),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = foreground
        })
        {
            BorderBrush = border,
            BorderThickness = new Thickness(0, 0, 0, 0.5)
        };
    }

    private static SolidColorBrush BrushFrom(string hex)
        => new((Color)ColorConverter.ConvertFromString(hex));

    private static string GetArabicDayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Saturday => "السبت",
        DayOfWeek.Sunday => "الأحد",
        DayOfWeek.Monday => "الاثنين",
        DayOfWeek.Tuesday => "الثلاثاء",
        DayOfWeek.Wednesday => "الأربعاء",
        DayOfWeek.Thursday => "الخميس",
        DayOfWeek.Friday => "الجمعة",
        _ => ""
    };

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

    private static string AdjustmentTypeToArabic(AdjustmentType type) => type switch
    {
        AdjustmentType.Bonus => "مكافأة",
        AdjustmentType.Advance => "سلفة",
        AdjustmentType.Penalty => "جزاء",
        _ => type.ToString()
    };

    private static string LeaveTypeToArabic(LeaveType type) => type switch
    {
        LeaveType.Annual => "إجازة سنوية",
        LeaveType.Sick => "إجازة مرضية",
        LeaveType.Casual => "إجازة عارضة",
        LeaveType.Unpaid => "بدون أجر",
        LeaveType.Permission => "إذن ساعات",
        _ => type.ToString()
    };
}
