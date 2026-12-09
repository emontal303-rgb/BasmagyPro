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
            TextAlignment = TextAlignment.Right
        };

        TextOptions.SetTextFormattingMode(doc, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(doc, TextRenderingMode.ClearType);
        return doc;
    }

    public static void AddProportionalColumns(Table table, double totalWidth, IReadOnlyList<double> weights)
    {
        double sum = weights.Sum();
        if (sum <= 0) return;

        foreach (var w in weights)
        {
            table.Columns.Add(new TableColumn
            {
                Width = new GridLength(Math.Max(24, totalWidth * (w / sum)))
            });
        }
    }

    public static TableCell CreateHeaderCell(string text, TextAlignment alignment = TextAlignment.Center, double fontSize = 13.5)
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
            Padding = new Thickness(5, 7, 5, 7),
            BorderBrush = BlackBrush,
            BorderThickness = new Thickness(0.5, 0, 0.5, 0)
        };
    }

    public static TableCell CreateBodyCell(
        string text,
        bool bold = false,
        TextAlignment alignment = TextAlignment.Right,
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
            Padding = padding ?? new Thickness(5, 5.5, 5, 5.5),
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
