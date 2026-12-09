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

        NetSalaryText.Text = $"{_summary.NetSalary:N0}";
        BaseSalaryText.Text = $"{_summary.BaseSalary:N0}";

        decimal totalEarnings = _summary.OvertimeAmount + _summary.BonusAmount;
        EarningsText.Text = $"{totalEarnings:N0}";
        EarningsSubText.Text = $"إضافي: {_summary.OvertimeAmount:N0} | مكافآت: {_summary.BonusAmount:N0}";

        DeductionsText.Text = $"{_summary.TotalDeductions:N0}";
        DeductionsSubText.Text = $"سلف: {_summary.AdvancesAmount:N0} | جزاءات: {_summary.PenaltiesAmount:N0}";

        DaysSummaryText.Text = $"حضور {_summary.PresentDays} / غياب {_summary.AbsentDays}";
        DaysSubText.Text = $"إجازات: {_summary.LeaveDays} | نقص بصمة: {_summary.MissingPunchDays}";

        HoursSummaryText.Text = $"{_summary.TotalWorkedMinutes / 60:D2}:{_summary.TotalWorkedMinutes % 60:D2} س";
        HoursSubText.Text = $"تأخير: {_summary.TotalLateMinutes} د | إضافي: {_summary.TotalOvertimeMinutes} د";
    }

    private void PrintDetails_Click(object sender, RoutedEventArgs e)
    {
        PrintPreviewDialog.ShowPreview(BuildPrintDocument, $"بيان راتب وحضور - {_summary.ArabicName}", defaultLandscape: false, owner: this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private FlowDocument BuildPrintDocument(double contentWidth)
    {
        var blackBrush = Brushes.Black;
        var darkTextBrush = BrushFrom("#111111");
        var borderBrush = Brushes.Black;
        var cellBorderBrush = BrushFrom("#666666");
        var zebraBgBrush = BrushFrom("#F2F2F2");

        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Cairo, Segoe UI, Tahoma"),
            FontSize = 12
        };

        // 1. ترويسة الشركة والتقرير
        var headerTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12) };
        double logoColWidth = 90;
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(200, contentWidth - logoColWidth)) });
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(logoColWidth) });
        var headerRg = new TableRowGroup();
        var headerRow = new TableRow();

        var titlePara = new Paragraph { Margin = new Thickness(0) };
        titlePara.Inlines.Add(new Run(_companyName + "\n") { FontSize = 18, FontWeight = FontWeights.Bold, Foreground = blackBrush });
        titlePara.Inlines.Add(new Run("بيان تفصيلي بالراتب والحضور والانصراف\n") { FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = blackBrush });
        titlePara.Inlines.Add(new Run($"الفترة: {_periodTitle}  ({_fromDate:yyyy-MM-dd} إلى {_toDate:yyyy-MM-dd})  —  تاريخ الطباعة: {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}") { FontSize = 10.5, Foreground = darkTextBrush });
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
            Background = zebraBgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 11.5
        };
        infoPara.Inlines.Add(new Run($"الموظف: {_summary.ArabicName}") { FontWeight = FontWeights.Bold, FontSize = 12.5, Foreground = blackBrush });
        infoPara.Inlines.Add(new Run($"    |    الكود: {_summary.DeviceUserId}    |    القسم: {dept}    |    {_shiftSummary}") { Foreground = blackBrush });
        doc.Blocks.Add(infoPara);

        // 3. جدول الملخص المالي وإحصائيات الحضور
        var summaryTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), FontSize = 11.5 };
        AddProportionalColumns(summaryTable, contentWidth, 1.35, 1.15, 1.45, 1.25);

        var sHeadGroup = new TableRowGroup();
        var sHeadRow = new TableRow { Background = blackBrush };
        string[] sHeaders = { "المستحقات والراتب", "القيمة", "الاستقطاعات وإحصائيات الدوام", "التفاصيل / القيمة" };
        for (int si = 0; si < sHeaders.Length; si++)
        {
            var align = (si == 1 || si == 3) ? TextAlignment.Center : TextAlignment.Right;
            sHeadRow.Cells.Add(MakeCell(sHeaders[si], true, Brushes.White, cellBorderBrush, align));
        }
        sHeadGroup.Rows.Add(sHeadRow);
        summaryTable.RowGroups.Add(sHeadGroup);

        var sBodyGroup = new TableRowGroup();
        decimal attendanceDeductions = Math.Max(0m, _summary.TotalDeductions - _summary.AdvancesAmount - _summary.PenaltiesAmount);
        string attendanceDaysLabel = (_summary.AbsentDays == 0 && _summary.LeaveDays == 0 && _summary.MissingPunchDays == 0)
            ? $"{_summary.PresentDays} أيام عمل كاملة"
            : $"حضور: {_summary.PresentDays} يوم | غياب: {_summary.AbsentDays} | إجازة: {_summary.LeaveDays}";
        string lateEarlyLabel = $"تأخير: {_summary.TotalLateMinutes} د | مبكر: {_summary.TotalEarlyLeaveMinutes} د";
        string loansPenaltiesLabel = $"سُلف: {_summary.AdvancesAmount:N0} | جزاءات: {_summary.PenaltiesAmount:N0}";

        void AddSummaryPair(string l1, string v1, string l2, string v2, bool alt = false)
        {
            var r = new TableRow { Background = alt ? zebraBgBrush : Brushes.White };
            r.Cells.Add(MakeCell(l1, false, blackBrush, cellBorderBrush, TextAlignment.Right));
            r.Cells.Add(MakeCell(v1, true, blackBrush, cellBorderBrush, TextAlignment.Center));
            r.Cells.Add(MakeCell(l2, false, blackBrush, cellBorderBrush, TextAlignment.Right));
            r.Cells.Add(MakeCell(v2, true, blackBrush, cellBorderBrush, TextAlignment.Center));
            sBodyGroup.Rows.Add(r);
        }

        AddSummaryPair("الراتب الأساسي", $"{_summary.BaseSalary:N0}", "أيام الحضور والدوام", attendanceDaysLabel);
        AddSummaryPair("بدل الإضافي", $"{_summary.OvertimeAmount:N0}", "أيام نقص البصمة", $"{_summary.MissingPunchDays} يوم", true);
        AddSummaryPair("المكافآت", $"{_summary.BonusAmount:N0}", "التأخير والانصراف المبكر", lateEarlyLabel);
        AddSummaryPair("إجمالي ساعات العمل الفعلية", $"{_summary.TotalWorkedMinutes / 60:D2}:{_summary.TotalWorkedMinutes % 60:D2} ساعة", "خصم التأخير والغياب والبصمة", $"{attendanceDeductions:N0}", true);
        AddSummaryPair("إجمالي المستحقات", $"{_summary.BaseSalary + _summary.OvertimeAmount + _summary.BonusAmount:N0}", "السُلف والجزاءات", loansPenaltiesLabel);
        summaryTable.RowGroups.Add(sBodyGroup);
        doc.Blocks.Add(summaryTable);

        // 4. مربع صافي الراتب المستحق
        var netTable = new Table { CellSpacing = 0, Background = zebraBgBrush, BorderBrush = borderBrush, BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 0, 14) };
        netTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(200, contentWidth - 200)) });
        netTable.Columns.Add(new TableColumn { Width = new GridLength(200) });
        var netRg = new TableRowGroup();
        var netRow = new TableRow();
        netRow.Cells.Add(new TableCell(new Paragraph(new Run("صافي الراتب المستحق للموظف") { FontWeight = FontWeights.Bold, FontSize = 13.5, Foreground = blackBrush }) { Margin = new Thickness(0) }) { Padding = new Thickness(12, 8, 12, 8) });
        netRow.Cells.Add(new TableCell(new Paragraph(new Run($"{_summary.NetSalary:N0}") { FontWeight = FontWeights.Bold, FontSize = 16, Foreground = blackBrush }) { Margin = new Thickness(0), TextAlignment = TextAlignment.Center }) { Padding = new Thickness(12, 8, 12, 8) });
        netRg.Rows.Add(netRow);
        netTable.RowGroups.Add(netRg);
        doc.Blocks.Add(netTable);

        // 5. جدول تفاصيل الحضور والانصراف اليومية
        doc.Blocks.Add(new Paragraph(new Run("تفاصيل الحضور والانصراف اليومية") { FontSize = 13, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 2, 0, 6) });

        var attTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(1), FontSize = 11.5 };
        AddProportionalColumns(attTable, contentWidth, 1.22, 0.85, 0.72, 0.72, 0.76, 0.68, 0.68, 0.72, 1.20, 1.25);

        var attHead = new TableRowGroup();
        var attHeadRow = new TableRow { Background = blackBrush };
        string[] attHeaders = { "التاريخ", "اليوم", "دخول", "خروج", "العمل", "تأخير", "مبكر", "إضافي", "الحالة", "ملاحظات" };
        for (int hi = 0; hi < attHeaders.Length; hi++)
        {
            var align = (hi <= 7) ? TextAlignment.Center : TextAlignment.Right;
            attHeadRow.Cells.Add(MakeCell(attHeaders[hi], true, Brushes.White, cellBorderBrush, align));
        }
        attHead.Rows.Add(attHeadRow);
        attTable.RowGroups.Add(attHead);

        var attBody = new TableRowGroup();
        int idx = 0;
        foreach (var r in _attendanceRows)
        {
            var rowBg = (idx++ % 2 == 1) ? zebraBgBrush : Brushes.White;
            bool highlightStatus = r.Status is AttendanceStatus.Absent or AttendanceStatus.MissingPunch;
            var tr = new TableRow { Background = rowBg };
            tr.Cells.Add(MakeCell(r.WorkDateDisplay, false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.DayNameArabic, false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.CheckInDisplay, false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.CheckOutDisplay, false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.WorkedDisplay, false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.LateMinutes.ToString(), false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.EarlyLeaveMinutes.ToString(), false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.OvertimeMinutes.ToString(), false, blackBrush, cellBorderBrush, TextAlignment.Center));
            tr.Cells.Add(MakeCell(r.StatusArabic, highlightStatus, blackBrush, cellBorderBrush));
            tr.Cells.Add(MakeCell(r.Notes, false, darkTextBrush, cellBorderBrush));
            attBody.Rows.Add(tr);
        }
        attTable.RowGroups.Add(attBody);
        doc.Blocks.Add(attTable);

        // 6. التسويات والإجازات (إن وجدت)
        if (_adjustmentRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("المكافآت والسلف والجزاءات") { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 10, 0, 4) });
            var adjTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(1), FontSize = 9 };
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(85) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(85) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(85) });
            adjTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(150, contentWidth - 255)) });

            var adjHead = new TableRowGroup();
            var adjHr = new TableRow { Background = blackBrush };
            foreach (var h in new[] { "التاريخ", "النوع", "المبلغ", "ملاحظات" })
                adjHr.Cells.Add(MakeCell(h, true, Brushes.White, cellBorderBrush));
            adjHead.Rows.Add(adjHr);
            adjTable.RowGroups.Add(adjHead);

            var adjBody = new TableRowGroup();
            foreach (var a in _adjustmentRows)
            {
                var tr = new TableRow();
                tr.Cells.Add(MakeCell(a.DateDisplay, false, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell(a.TypeArabic, true, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell($"{a.Amount:N0}", false, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell(a.Notes, false, darkTextBrush, cellBorderBrush));
                adjBody.Rows.Add(tr);
            }
            adjTable.RowGroups.Add(adjBody);
            doc.Blocks.Add(adjTable);
        }

        if (_leaveRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("الإجازات والأذونات") { FontSize = 11, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 10, 0, 4) });
            var lvTable = new Table { CellSpacing = 0, BorderBrush = borderBrush, BorderThickness = new Thickness(1), FontSize = 9 };
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(85) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(105) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(85) });
            lvTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(150, contentWidth - 275)) });

            var lvHead = new TableRowGroup();
            var lvHr = new TableRow { Background = blackBrush };
            foreach (var h in new[] { "التاريخ", "النوع", "دقائق الإذن", "ملاحظات" })
                lvHr.Cells.Add(MakeCell(h, true, Brushes.White, cellBorderBrush));
            lvHead.Rows.Add(lvHr);
            lvTable.RowGroups.Add(lvHead);

            var lvBody = new TableRowGroup();
            foreach (var l in _leaveRows)
            {
                var tr = new TableRow();
                tr.Cells.Add(MakeCell(l.DateDisplay, false, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell(l.TypeArabic, true, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell(l.PermissionMinutes.ToString(), false, blackBrush, cellBorderBrush));
                tr.Cells.Add(MakeCell(l.Notes, false, darkTextBrush, cellBorderBrush));
                lvBody.Rows.Add(tr);
            }
            lvTable.RowGroups.Add(lvBody);
            doc.Blocks.Add(lvTable);
        }

        // 7. تذييل التوقيعات
        var signTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 18, 0, 0) };
        signTable.Columns.Add(new TableColumn { Width = new GridLength(contentWidth / 2.0) });
        signTable.Columns.Add(new TableColumn { Width = new GridLength(contentWidth / 2.0) });
        var signRg = new TableRowGroup();
        var signRow = new TableRow();
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("توقيع الموظف بالاستلام: ....................................") { FontSize = 10, Foreground = blackBrush })));
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("اعتماد الإدارة / الموارد البشرية: ....................................") { FontSize = 10, Foreground = blackBrush }) { TextAlignment = TextAlignment.Left }));
        signRg.Rows.Add(signRow);
        signTable.RowGroups.Add(signRg);
        doc.Blocks.Add(signTable);

        return doc;
    }

    private static void AddProportionalColumns(Table table, double totalWidth, params double[] weights)
    {
        double sum = weights.Sum();
        foreach (var w in weights)
            table.Columns.Add(new TableColumn { Width = new GridLength(totalWidth * (w / sum)) });
    }

    private static TableCell MakeCell(string text, bool bold, Brush foreground, Brush border, TextAlignment alignment = TextAlignment.Right)
    {
        return new TableCell(new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = foreground,
            TextAlignment = alignment
        })
        {
            Padding = new Thickness(7, 5, 7, 5),
            BorderBrush = border,
            BorderThickness = new Thickness(0, 0, 0, 0.6)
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
