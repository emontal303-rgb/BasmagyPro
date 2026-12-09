using BasmagyPro.Desktop.Services;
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
        var blackBrush = PrintDocumentHelper.BlackBrush;
        var whiteBrush = PrintDocumentHelper.WhiteBrush;
        var cellBorderBrush = PrintDocumentHelper.GridBorderBrush;
        var zebraBgBrush = PrintDocumentHelper.AltRowBrush;
        var summaryBgBrush = PrintDocumentHelper.SummaryBgBrush;

        var doc = PrintDocumentHelper.CreateBaseDocument(13.5);

        // 1. ترويسة الشركة والتقرير (أبيض وأسود عالي التباين)
        var grayLogo = PrintDocumentHelper.LoadGrayscaleLogo(_logoPath);
        var headerTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12) };
        double logoColWidth = grayLogo != null ? 92 : 0;
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(220, contentWidth - logoColWidth)) });
        if (grayLogo != null)
            headerTable.Columns.Add(new TableColumn { Width = new GridLength(logoColWidth) });

        var headerRg = new TableRowGroup();
        var headerRow = new TableRow();

        var titlePara = new Paragraph { Margin = new Thickness(0) };
        titlePara.Inlines.Add(new Run(_companyName + "\n") { FontSize = 22, FontWeight = FontWeights.Bold, Foreground = blackBrush });
        titlePara.Inlines.Add(new Run("بيان تفصيلي بالراتب والحضور والانصراف\n") { FontSize = 15.5, FontWeight = FontWeights.Bold, Foreground = blackBrush });
        titlePara.Inlines.Add(new Run($"الفترة: {_periodTitle}  ({_fromDate:yyyy-MM-dd} إلى {_toDate:yyyy-MM-dd})   —   تاريخ الطباعة: {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}") { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = blackBrush });
        headerRow.Cells.Add(new TableCell(titlePara) { BorderBrush = blackBrush, BorderThickness = new Thickness(0, 0, 0, 2), Padding = new Thickness(0, 0, 0, 8) });

        if (grayLogo != null)
        {
            var logoCell = new TableCell { BorderBrush = blackBrush, BorderThickness = new Thickness(0, 0, 0, 2), Padding = new Thickness(0, 0, 0, 8) };
            var img = new Image { Source = grayLogo, Height = 52, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            logoCell.Blocks.Add(new BlockUIContainer(img));
            headerRow.Cells.Add(logoCell);
        }

        headerRg.Rows.Add(headerRow);
        headerTable.RowGroups.Add(headerRg);
        doc.Blocks.Add(headerTable);

        // 2. بطاقة بيانات الموظف
        var dept = string.IsNullOrWhiteSpace(_summary.Department) ? "غير محدد" : _summary.Department;
        var infoPara = new Paragraph
        {
            Background = zebraBgBrush,
            BorderBrush = blackBrush,
            BorderThickness = new Thickness(1.2),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 13.5
        };
        infoPara.Inlines.Add(new Run($"الموظف: {_summary.ArabicName}") { FontWeight = FontWeights.Bold, FontSize = 14.5, Foreground = blackBrush });
        infoPara.Inlines.Add(new Run($"   |   الكود: {_summary.DeviceUserId}   |   القسم: {dept}\n") { FontWeight = FontWeights.SemiBold, Foreground = blackBrush });
        infoPara.Inlines.Add(new Run(_shiftSummary) { FontSize = 12.5, Foreground = blackBrush });
        doc.Blocks.Add(infoPara);

        // 3. جدول الملخص المالي وإحصائيات الحضور
        var summaryTable = new Table { CellSpacing = 0, BorderBrush = blackBrush, BorderThickness = new Thickness(1.2), Margin = new Thickness(0, 0, 0, 12), FontSize = 13.5 };
        PrintDocumentHelper.AddProportionalColumns(summaryTable, contentWidth, new[] { 1.45, 1.05, 1.55, 1.35 });

        var sHeadGroup = new TableRowGroup();
        var sHeadRow = new TableRow { Background = blackBrush };
        string[] sHeaders = { "المستحقات والراتب", "القيمة", "الاستقطاعات وإحصائيات الدوام", "التفاصيل / القيمة" };
        for (int si = 0; si < sHeaders.Length; si++)
        {
            var align = (si == 1 || si == 3) ? TextAlignment.Center : TextAlignment.Right;
            sHeadRow.Cells.Add(PrintDocumentHelper.CreateHeaderCell(sHeaders[si], align, 13.5));
        }
        sHeadGroup.Rows.Add(sHeadRow);
        summaryTable.RowGroups.Add(sHeadGroup);

        var sBodyGroup = new TableRowGroup();
        decimal attendanceDeductions = Math.Max(0m, _summary.TotalDeductions - _summary.AdvancesAmount - _summary.PenaltiesAmount);
        string attendanceDaysLabel = (_summary.AbsentDays == 0 && _summary.LeaveDays == 0 && _summary.MissingPunchDays == 0)
            ? $"{_summary.PresentDays} أيام عمل كاملة"
            : $"حضور: {_summary.PresentDays} | غياب: {_summary.AbsentDays} | إجازة: {_summary.LeaveDays}";
        string lateEarlyLabel = $"تأخير: {_summary.TotalLateMinutes} د | مبكر: {_summary.TotalEarlyLeaveMinutes} د";
        string loansPenaltiesLabel = $"سُلف: {_summary.AdvancesAmount:N0} | جزاءات: {_summary.PenaltiesAmount:N0}";

        void AddSummaryPair(string l1, string v1, string l2, string v2, bool alt = false)
        {
            var r = new TableRow { Background = alt ? zebraBgBrush : whiteBrush };
            r.Cells.Add(PrintDocumentHelper.CreateBodyCell(l1, false, TextAlignment.Right));
            r.Cells.Add(PrintDocumentHelper.CreateBodyCell(v1, true, TextAlignment.Center));
            r.Cells.Add(PrintDocumentHelper.CreateBodyCell(l2, false, TextAlignment.Right));
            r.Cells.Add(PrintDocumentHelper.CreateBodyCell(v2, true, TextAlignment.Center));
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
        var netTable = new Table { CellSpacing = 0, Background = summaryBgBrush, BorderBrush = blackBrush, BorderThickness = new Thickness(1.8), Margin = new Thickness(0, 0, 0, 14) };
        double netValWidth = 210;
        netTable.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(220, contentWidth - netValWidth)) });
        netTable.Columns.Add(new TableColumn { Width = new GridLength(netValWidth) });
        var netRg = new TableRowGroup();
        var netRow = new TableRow();
        netRow.Cells.Add(new TableCell(new Paragraph(new Run("صافي الراتب المستحق للموظف") { FontWeight = FontWeights.Bold, FontSize = 16, Foreground = blackBrush }) { Margin = new Thickness(0) }) { Padding = new Thickness(14, 9, 14, 9) });
        netRow.Cells.Add(new TableCell(new Paragraph(new Run($"{_summary.NetSalary:N0}") { FontWeight = FontWeights.Bold, FontSize = 20, Foreground = blackBrush }) { Margin = new Thickness(0), TextAlignment = TextAlignment.Center }) { Padding = new Thickness(14, 9, 14, 9), BorderBrush = blackBrush, BorderThickness = new Thickness(0, 0, 1.2, 0) });
        netRg.Rows.Add(netRow);
        netTable.RowGroups.Add(netRg);
        doc.Blocks.Add(netTable);

        // 5. جدول تفاصيل الحضور والانصراف اليومية (مع إخفاء عمود الملاحظات تلقائياً إذا كان فارغاً)
        doc.Blocks.Add(new Paragraph(new Run("تفاصيل الحضور والانصراف اليومية") { FontSize = 15.5, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 2, 0, 6) });

        bool hasAttNotes = _attendanceRows.Any(r => !string.IsNullOrWhiteSpace(r.Notes));
        var attCols = new List<(string Header, double Weight, TextAlignment Align, Func<AttendanceDetailRow, (string Text, bool Bold)> Selector)>
        {
            ("التاريخ", 1.32, TextAlignment.Center, r => (r.WorkDateDisplay, false)),
            ("اليوم", 0.90, TextAlignment.Center, r => (r.DayNameArabic, false)),
            ("دخول", 0.78, TextAlignment.Center, r => (r.CheckInDisplay, false)),
            ("خروج", 0.78, TextAlignment.Center, r => (r.CheckOutDisplay, false)),
            ("العمل", 0.82, TextAlignment.Center, r => (r.WorkedDisplay, false)),
            ("تأخير", 0.72, TextAlignment.Center, r => (r.LateMinutes.ToString(), r.LateMinutes > 0)),
            ("مبكر", 0.72, TextAlignment.Center, r => (r.EarlyLeaveMinutes.ToString(), r.EarlyLeaveMinutes > 0)),
            ("إضافي", 0.78, TextAlignment.Center, r => (r.OvertimeMinutes.ToString(), r.OvertimeMinutes > 0)),
            ("الحالة", 1.18, TextAlignment.Center, r => (r.StatusArabic, r.Status is AttendanceStatus.Absent or AttendanceStatus.MissingPunch))
        };
        if (hasAttNotes)
            attCols.Add(("ملاحظات", 1.45, TextAlignment.Right, r => (r.Notes, false)));

        var attTable = new Table { CellSpacing = 0, BorderBrush = blackBrush, BorderThickness = new Thickness(1.2), FontSize = 13 };
        PrintDocumentHelper.AddProportionalColumns(attTable, contentWidth, attCols.Select(c => c.Weight).ToList());

        var attHead = new TableRowGroup();
        var attHeadRow = new TableRow { Background = blackBrush };
        foreach (var col in attCols)
            attHeadRow.Cells.Add(PrintDocumentHelper.CreateHeaderCell(col.Header, col.Align, 13));
        attHead.Rows.Add(attHeadRow);
        attTable.RowGroups.Add(attHead);

        var attBody = new TableRowGroup();
        int idx = 0;
        foreach (var r in _attendanceRows)
        {
            var tr = new TableRow { Background = (idx++ % 2 == 1) ? zebraBgBrush : whiteBrush };
            foreach (var col in attCols)
            {
                var (text, bold) = col.Selector(r);
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(text, bold, col.Align));
            }
            attBody.Rows.Add(tr);
        }
        attTable.RowGroups.Add(attBody);
        doc.Blocks.Add(attTable);

        // 6. التسويات والإجازات (إن وجدت) مع إخفاء عمود الملاحظات إذا كان فارغاً
        if (_adjustmentRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("المكافآت والسُلف والجزاءات") { FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 12, 0, 5) });
            bool hasAdjNotes = _adjustmentRows.Any(a => !string.IsNullOrWhiteSpace(a.Notes));
            var adjWeights = hasAdjNotes ? new[] { 1.1, 1.1, 1.0, 2.4 } : new[] { 1.2, 1.3, 1.1 };
            var adjHeaders = hasAdjNotes ? new[] { "التاريخ", "النوع", "المبلغ", "ملاحظات" } : new[] { "التاريخ", "النوع", "المبلغ" };

            var adjTable = new Table { CellSpacing = 0, BorderBrush = blackBrush, BorderThickness = new Thickness(1.2), FontSize = 13 };
            PrintDocumentHelper.AddProportionalColumns(adjTable, contentWidth, adjWeights);

            var adjHead = new TableRowGroup();
            var adjHr = new TableRow { Background = blackBrush };
            for (int i = 0; i < adjHeaders.Length; i++)
                adjHr.Cells.Add(PrintDocumentHelper.CreateHeaderCell(adjHeaders[i], i == 3 ? TextAlignment.Right : TextAlignment.Center, 13));
            adjHead.Rows.Add(adjHr);
            adjTable.RowGroups.Add(adjHead);

            var adjBody = new TableRowGroup();
            int aIdx = 0;
            foreach (var a in _adjustmentRows)
            {
                var tr = new TableRow { Background = (aIdx++ % 2 == 1) ? zebraBgBrush : whiteBrush };
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(a.DateDisplay, false, TextAlignment.Center));
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(a.TypeArabic, true, TextAlignment.Center));
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell($"{a.Amount:N0}", true, TextAlignment.Center));
                if (hasAdjNotes)
                    tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(a.Notes, false, TextAlignment.Right));
                adjBody.Rows.Add(tr);
            }
            adjTable.RowGroups.Add(adjBody);
            doc.Blocks.Add(adjTable);
        }

        if (_leaveRows.Count > 0)
        {
            doc.Blocks.Add(new Paragraph(new Run("الإجازات والأذونات") { FontSize = 14.5, FontWeight = FontWeights.Bold, Foreground = blackBrush }) { Margin = new Thickness(0, 12, 0, 5) });
            bool hasLeaveNotes = _leaveRows.Any(l => !string.IsNullOrWhiteSpace(l.Notes));
            var lvWeights = hasLeaveNotes ? new[] { 1.1, 1.3, 1.0, 2.2 } : new[] { 1.2, 1.4, 1.0 };
            var lvHeaders = hasLeaveNotes ? new[] { "التاريخ", "النوع", "دقائق الإذن", "ملاحظات" } : new[] { "التاريخ", "النوع", "دقائق الإذن" };

            var lvTable = new Table { CellSpacing = 0, BorderBrush = blackBrush, BorderThickness = new Thickness(1.2), FontSize = 13 };
            PrintDocumentHelper.AddProportionalColumns(lvTable, contentWidth, lvWeights);

            var lvHead = new TableRowGroup();
            var lvHr = new TableRow { Background = blackBrush };
            for (int i = 0; i < lvHeaders.Length; i++)
                lvHr.Cells.Add(PrintDocumentHelper.CreateHeaderCell(lvHeaders[i], i == 3 ? TextAlignment.Right : TextAlignment.Center, 13));
            lvHead.Rows.Add(lvHr);
            lvTable.RowGroups.Add(lvHead);

            var lvBody = new TableRowGroup();
            int lIdx = 0;
            foreach (var l in _leaveRows)
            {
                var tr = new TableRow { Background = (lIdx++ % 2 == 1) ? zebraBgBrush : whiteBrush };
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(l.DateDisplay, false, TextAlignment.Center));
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(l.TypeArabic, true, TextAlignment.Center));
                tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(l.PermissionMinutes.ToString(), false, TextAlignment.Center));
                if (hasLeaveNotes)
                    tr.Cells.Add(PrintDocumentHelper.CreateBodyCell(l.Notes, false, TextAlignment.Right));
                lvBody.Rows.Add(tr);
            }
            lvTable.RowGroups.Add(lvBody);
            doc.Blocks.Add(lvTable);
        }

        // 7. تذييل التوقيعات
        var signTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 22, 0, 0) };
        signTable.Columns.Add(new TableColumn { Width = new GridLength(contentWidth / 2.0) });
        signTable.Columns.Add(new TableColumn { Width = new GridLength(contentWidth / 2.0) });
        var signRg = new TableRowGroup();
        var signRow = new TableRow();
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("توقيع الموظف بالاستلام: ....................................") { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = blackBrush }) { Margin = new Thickness(0) }));
        signRow.Cells.Add(new TableCell(new Paragraph(new Run("اعتماد الإدارة / الموارد البشرية: ....................................") { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = blackBrush }) { Margin = new Thickness(0), TextAlignment = TextAlignment.Left }));
        signRg.Rows.Add(signRow);
        signTable.RowGroups.Add(signRg);
        doc.Blocks.Add(signTable);

        return doc;
    }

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
