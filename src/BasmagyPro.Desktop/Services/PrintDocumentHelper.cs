using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BasmagyPro.Desktop.Services;

/// <summary>
/// أدوات قياسية موحدة لبناء تقارير الطباعة بتباين عالٍ (أبيض وأسود فقط) وخطوط واضحة وهوامش مضبوطة.
/// </summary>
public static class PrintDocumentHelper
{
    // هوامش جانبية قليلة ومضبوطة (حوالي 5.3 مم يمين ويسار، و6 مم أعلى وأسفل)
    public const double DefaultMarginX = 20.0;
    public const double DefaultMarginY = 22.0;

    // في WPF مع FlowDirection=RightToLeft يتم عكس Left و Right:
    // TextAlignment.Left = بداية السطر (يمين الصفحة)
    // TextAlignment.Right = نهاية السطر (يسار الصفحة)
    public const TextAlignment RtlRightAlign = TextAlignment.Left;
    public const TextAlignment RtlLeftAlign = TextAlignment.Right;
    public const TextAlignment CenterAlign = TextAlignment.Center;

    // ألوان الطباعة القياسية (أبيض وأسود فقط بتباين عالٍ بدون أي ألوان)
    public static readonly Brush BlackBrush = Brushes.Black;
    public static readonly Brush WhiteBrush = Brushes.White;
    public static readonly Brush GridBorderBrush = CreateFrozenBrush("#333333");
    public static readonly Brush AltRowBrush = CreateFrozenBrush("#F0F0F0");
    public static readonly Brush SummaryBgBrush = CreateFrozenBrush("#E6E6E6");

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public static FontFamily GetPrintFontFamily()
    {
        try
        {
            if (System.Windows.Application.Current?.TryFindResource("CairoFont") is FontFamily resFont)
                return resFont;
        }
        catch { }

        return new FontFamily(new Uri("pack://application:,,,/"), "./Resources/Fonts/#Cairo, Segoe UI, Tahoma");
    }

    public static FlowDocument CreateBaseDocument(double baseFontSize = 13.5)
    {
        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = GetPrintFontFamily(),
            FontSize = baseFontSize,
            Foreground = BlackBrush,
            Background = WhiteBrush,
            ColumnWidth = double.PositiveInfinity,
            ColumnGap = 0,
            IsOptimalParagraphEnabled = false,
            IsHyphenationEnabled = false,
            TextAlignment = RtlRightAlign
        };

        TextOptions.SetTextFormattingMode(doc, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(doc, TextRenderingMode.Grayscale);
        return doc;
    }

    /// <summary>
    /// إضافة أعمدة متناسبة مع ترك هامش أمان للإطار الخارجي للجدول حتى لا يُقتطع الإطار الأيسر أو الأيمن.
    /// </summary>
    public static void AddProportionalColumns(Table table, double totalWidth, IReadOnlyList<double> weights)
    {
        double sum = weights.Sum();
        if (sum <= 0) return;

        // طرح 4 نقاط لضمان ظهور الإطار الخارجي الأيمن والأيسر للجدول بسمترية كاملة
        double usableWidth = Math.Max(160, totalWidth - 4.0);
        foreach (var w in weights)
        {
            table.Columns.Add(new TableColumn
            {
                Width = new GridLength(Math.Max(24, usableWidth * (w / sum)))
            });
        }
    }

    public static string GetArabicDayName(DayOfWeek day) => day switch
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

    public static string FormatArabicDateWithDay(DateOnly date)
        => $"{GetArabicDayName(date.DayOfWeek)} {date.Day}-{date.Month}-{date.Year}";

    public static string FormatArabicPeriodRange(DateOnly from, DateOnly to)
        => $"{FormatArabicDateWithDay(from)}   إلى   {FormatArabicDateWithDay(to)}";

    /// <summary>
    /// إنشاء ترويسة مركزية أنيقة (اسم الشركة والبيان بالمنتصف، مع الشعار مكبراً على الجانب الأيمن دون إزاحة رأسية أو تراكب).
    /// </summary>
    public static Block CreateCenteredReportHeader(string companyName, string subtitleLine, string? logoPath = null, double contentWidth = 0)
    {
        var grayLogo = LoadGrayscaleLogo(logoPath);
        if (grayLogo != null && contentWidth > 0)
        {
            double safeWidth = Math.Max(220, contentWidth - 4.0);
            double logoColWidth = 84.0;
            double centerColWidth = Math.Max(180, safeWidth - (logoColWidth * 2));

            var headerTable = new Table
            {
                CellSpacing = 0,
                Margin = new Thickness(0, 0, 0, 12),
                BorderBrush = BlackBrush,
                BorderThickness = new Thickness(0, 0, 0, 2)
            };
            headerTable.Columns.Add(new TableColumn { Width = new GridLength(logoColWidth) });
            headerTable.Columns.Add(new TableColumn { Width = new GridLength(centerColWidth) });
            headerTable.Columns.Add(new TableColumn { Width = new GridLength(logoColWidth) });

            var rg = new TableRowGroup();
            var row = new TableRow();

            var logoImg = new Image
            {
                Source = grayLogo,
                Width = 64,
                Height = 64,
                Stretch = Stretch.Uniform
            };
            var logoPara = new Paragraph(new InlineUIContainer(logoImg))
            {
                Margin = new Thickness(0),
                TextAlignment = RtlRightAlign
            };
            row.Cells.Add(new TableCell(logoPara) { Padding = new Thickness(0, 0, 0, 6) });

            var centerPara = new Paragraph
            {
                TextAlignment = CenterAlign,
                Margin = new Thickness(0)
            };
            centerPara.Inlines.Add(new Run(companyName + "\n")
            {
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = BlackBrush
            });
            centerPara.Inlines.Add(new Run(subtitleLine)
            {
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = BlackBrush
            });
            row.Cells.Add(new TableCell(centerPara) { Padding = new Thickness(4, 2, 4, 8) });

            row.Cells.Add(new TableCell(new Paragraph { Margin = new Thickness(0) }) { Padding = new Thickness(0) });

            rg.Rows.Add(row);
            headerTable.RowGroups.Add(rg);
            return headerTable;
        }

        var headerPara = new Paragraph
        {
            TextAlignment = CenterAlign,
            Margin = new Thickness(0, 0, 0, 12),
            BorderBrush = BlackBrush,
            BorderThickness = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(0, 0, 0, 8)
        };
        headerPara.Inlines.Add(new Run(companyName + "\n")
        {
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = BlackBrush
        });
        headerPara.Inlines.Add(new Run(subtitleLine)
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = BlackBrush
        });
        return headerPara;
    }

    public static TableCell CreateHeaderCell(string text, TextAlignment alignment = CenterAlign, double fontSize = 13.5)
    {
        var p = new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            Foreground = WhiteBrush,
            TextAlignment = alignment
        };

        return new TableCell(p)
        {
            Padding = new Thickness(6, 7, 6, 7),
            BorderBrush = BlackBrush,
            BorderThickness = new Thickness(0.5, 0, 0.5, 0)
        };
    }

    public static TableCell CreateBodyCell(
        string text,
        bool bold = false,
        TextAlignment alignment = RtlRightAlign,
        double? fontSize = null,
        Thickness? padding = null,
        Thickness? borderThickness = null,
        Brush? borderBrush = null)
    {
        var p = new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = BlackBrush,
            TextAlignment = alignment
        };
        if (fontSize.HasValue)
            p.FontSize = fontSize.Value;

        return new TableCell(p)
        {
            Padding = padding ?? new Thickness(6, 5.5, 6, 5.5),
            BorderBrush = borderBrush ?? GridBorderBrush,
            BorderThickness = borderThickness ?? new Thickness(0.5, 0, 0.5, 0.6)
        };
    }

    /// <summary>
    /// تحميل شعار الشركة وتحويله تلقائياً إلى تدرج رمادي (أبيض وأسود) لضمان خلو الطباعة من الألوان.
    /// </summary>
    public static BitmapSource? LoadGrayscaleLogo(string? logoPath)
    {
        if (string.IsNullOrWhiteSpace(logoPath) || !File.Exists(logoPath))
            return null;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(logoPath, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();

            var gray = new FormatConvertedBitmap(bmp, PixelFormats.Gray8, null, 0);
            gray.Freeze();
            return gray;
        }
        catch
        {
            return null;
        }
    }
}
