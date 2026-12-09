using System.IO;
using System.IO.Packaging;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps.Packaging;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class PrintPreviewDialog : Window
{
    private const double A4ShortDip = 793.7;
    private const double A4LongDip = 1122.5;

    private readonly Func<double, FlowDocument> _documentBuilder;
    private readonly string _jobTitle;
    private double _fontScale = 1.0;
    private bool _isInitializing = true;

    private MemoryStream? _xpsStream;
    private Package? _xpsPackage;
    private XpsDocument? _xpsDocument;
    private Uri? _xpsUri;
    private FixedDocumentSequence? _fixedDocument;

    public PrintPreviewDialog(Func<double, FlowDocument> documentBuilder, string jobTitle, bool defaultLandscape = false)
    {
        InitializeComponent();

        _documentBuilder = documentBuilder;
        _jobTitle = jobTitle;
        Title = $"معاينة قبل الطباعة — {jobTitle}";

        LoadPrinters();
        OrientationCombo.SelectedIndex = defaultLandscape ? 1 : 0;
        RebuildPreview(defaultLandscape);

        _isInitializing = false;
    }

    public static void ShowPreview(Func<double, FlowDocument> documentBuilder, string jobTitle, bool defaultLandscape = false, Window? owner = null)
    {
        var dlg = new PrintPreviewDialog(documentBuilder, jobTitle, defaultLandscape)
        {
            Owner = owner ?? System.Windows.Application.Current?.MainWindow
        };
        dlg.ShowDialog();
    }

    protected override void OnClosed(EventArgs e)
    {
        ReleaseCurrentXps();
        base.OnClosed(e);
    }

    private void LoadPrinters()
    {
        try
        {
            using var server = new LocalPrintServer();
            var queues = server.GetPrintQueues(new[]
            {
                EnumeratedPrintQueueTypes.Local,
                EnumeratedPrintQueueTypes.Connections
            }).OrderBy(q => q.FullName).ToList();

            PrintersCombo.ItemsSource = queues;
            string? defaultName = null;
            try
            {
                defaultName = LocalPrintServer.GetDefaultPrintQueue()?.FullName;
            }
            catch { }

            var selected = queues.FirstOrDefault(q => q.FullName == defaultName) ?? queues.FirstOrDefault();
            PrintersCombo.SelectedItem = selected;
        }
        catch
        {
            PrintersCombo.ItemsSource = Array.Empty<PrintQueue>();
        }
    }

    private void PrintersCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        RebuildPreview(OrientationCombo.SelectedIndex == 1);
    }

    private void OrientationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        RebuildPreview(OrientationCombo.SelectedIndex == 1);
    }

    private (double PageWidth, double PageHeight, Thickness Padding) ResolvePageLayout(bool landscape, PrintQueue? queue)
    {
        double pageWidth = landscape ? A4LongDip : A4ShortDip;
        double pageHeight = landscape ? A4ShortDip : A4LongDip;
        double marginX = PrintDocumentHelper.DefaultMarginX;
        double marginY = PrintDocumentHelper.DefaultMarginY;

        if (queue != null)
        {
            try
            {
                var ticket = BuildPrintTicket(queue, landscape);
                var caps = queue.GetPrintCapabilities(ticket);
                if (caps?.OrientedPageMediaWidth is > 200 && caps.OrientedPageMediaHeight is > 200)
                {
                    pageWidth = caps.OrientedPageMediaWidth.Value;
                    pageHeight = caps.OrientedPageMediaHeight.Value;
                }

                if (caps?.PageImageableArea is { } area)
                {
                    double rightHardware = Math.Max(0, pageWidth - (area.OriginWidth + area.ExtentWidth));
                    double bottomHardware = Math.Max(0, pageHeight - (area.OriginHeight + area.ExtentHeight));
                    double safeLeft = Math.Max(marginX, area.OriginWidth + 4);
                    double safeRight = Math.Max(marginX, rightHardware + 4);
                    double safeTop = Math.Max(marginY, area.OriginHeight + 4);
                    double safeBottom = Math.Max(marginY, bottomHardware + 4);

                    // ضمان توازن الهامشين الأيمن والأيسر مع الحفاظ على هامش جانبي صغير وواضح
                    double balancedX = Math.Min(42, Math.Max(safeLeft, safeRight));
                    double balancedY = Math.Min(42, Math.Max(safeTop, safeBottom));
                    return (pageWidth, pageHeight, new Thickness(balancedX, balancedY, balancedX, balancedY));
                }
            }
            catch { }
        }

        return (pageWidth, pageHeight, new Thickness(marginX, marginY, marginX, marginY));
    }

    private static PrintTicket BuildPrintTicket(PrintQueue queue, bool landscape)
    {
        var baseTicket = queue.UserPrintTicket ?? queue.DefaultPrintTicket ?? new PrintTicket();
        var delta = new PrintTicket
        {
            PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4),
            PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait,
            OutputColor = OutputColor.Monochrome
        };

        try
        {
            var merged = queue.MergeAndValidatePrintTicket(baseTicket, delta);
            return merged.ValidatedPrintTicket ?? delta;
        }
        catch
        {
            return delta;
        }
    }

    private void RebuildPreview(bool landscape)
    {
        var queue = PrintersCombo.SelectedItem as PrintQueue;
        var (pageWidth, pageHeight, padding) = ResolvePageLayout(landscape, queue);
        double contentWidth = Math.Max(220, pageWidth - padding.Left - padding.Right);

        var flowDoc = _documentBuilder(contentWidth);
        flowDoc.PageWidth = pageWidth;
        flowDoc.PageHeight = pageHeight;
        flowDoc.PagePadding = padding;
        flowDoc.ColumnWidth = double.PositiveInfinity;
        flowDoc.ColumnGap = 0;
        flowDoc.IsOptimalParagraphEnabled = false;
        flowDoc.IsHyphenationEnabled = false;
        ApplyFontScale(flowDoc, _fontScale);

        // تحويل المستند إلى XPS ثابت داخل الذاكرة بحيث تكون المعاينة مطابقة 100% للورقة المطبوعة
        ReleaseCurrentXps();

        _xpsStream = new MemoryStream();
        _xpsPackage = Package.Open(_xpsStream, FileMode.Create, FileAccess.ReadWrite);
        _xpsUri = new Uri($"memorystream://basmagy_print_{Guid.NewGuid():N}.xps");
        PackageStore.AddPackage(_xpsUri, _xpsPackage);

        _xpsDocument = new XpsDocument(_xpsPackage, CompressionOption.Fast, _xpsUri.AbsoluteUri);
        var writer = XpsDocument.CreateXpsDocumentWriter(_xpsDocument);
        writer.Write(((IDocumentPaginatorSource)flowDoc).DocumentPaginator);

        _fixedDocument = _xpsDocument.GetFixedDocumentSequence();
        PreviewViewer.Document = _fixedDocument;

        int pageCount = _fixedDocument?.DocumentPaginator?.PageCount ?? 1;
        string orientLabel = landscape ? "أفقي A4" : "عمودي A4";
        PreviewInfoText.Text = $"معاينة مطابقة تماماً للطباعة — {orientLabel} — عدد الصفحات: {pageCount} — أبيض وأسود عالي التباين";

        Dispatcher.BeginInvoke(new Action(() =>
        {
            PreviewViewer.FitToWidth();
            UpdateZoomText();
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ReleaseCurrentXps()
    {
        PreviewViewer.Document = null;
        _fixedDocument = null;

        try { _xpsDocument?.Close(); } catch { }
        _xpsDocument = null;

        if (_xpsUri != null)
        {
            try { PackageStore.RemovePackage(_xpsUri); } catch { }
            _xpsUri = null;
        }

        try { _xpsPackage?.Close(); } catch { }
        _xpsPackage = null;

        try { _xpsStream?.Dispose(); } catch { }
        _xpsStream = null;
    }

    private void IncreaseFont_Click(object sender, RoutedEventArgs e)
    {
        if (_fontScale >= 1.5) return;
        _fontScale = Math.Round(_fontScale + 0.1, 2);
        UpdateFontScaleUiAndPreview();
    }

    private void DecreaseFont_Click(object sender, RoutedEventArgs e)
    {
        if (_fontScale <= 0.8) return;
        _fontScale = Math.Round(_fontScale - 0.1, 2);
        UpdateFontScaleUiAndPreview();
    }

    private void UpdateFontScaleUiAndPreview()
    {
        FontScaleText.Text = $"{Math.Round(_fontScale * 100):0}%";
        RebuildPreview(OrientationCombo.SelectedIndex == 1);
    }

    private void FitWidth_Click(object sender, RoutedEventArgs e)
    {
        PreviewViewer.FitToWidth();
        UpdateZoomText();
    }

    private void FitWholePage_Click(object sender, RoutedEventArgs e)
    {
        PreviewViewer.FitToMaxPagesAcross(1);
        UpdateZoomText();
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e)
    {
        PreviewViewer.IncreaseZoom();
        UpdateZoomText();
    }

    private void ZoomOut_Click(object sender, RoutedEventArgs e)
    {
        PreviewViewer.DecreaseZoom();
        UpdateZoomText();
    }

    private void UpdateZoomText()
    {
        ZoomText.Text = $"{Math.Round(PreviewViewer.Zoom):0}%";
    }

    private static void ApplyFontScale(FlowDocument doc, double scale)
    {
        if (Math.Abs(scale - 1.0) < 0.001) return;
        doc.FontSize *= scale;
        foreach (var block in doc.Blocks)
            ScaleBlock(block, scale);
    }

    private static void ScaleBlock(Block block, double scale)
    {
        if (block.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue)
            block.FontSize *= scale;

        switch (block)
        {
            case Paragraph p:
                foreach (var inline in p.Inlines)
                    ScaleInline(inline, scale);
                break;
            case Table t:
                foreach (var rg in t.RowGroups)
                {
                    foreach (var row in rg.Rows)
                    {
                        foreach (var cell in row.Cells)
                        {
                            if (cell.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue)
                                cell.FontSize *= scale;
                            foreach (var b in cell.Blocks)
                                ScaleBlock(b, scale);
                        }
                    }
                }
                break;
            case Section s:
                foreach (var b in s.Blocks)
                    ScaleBlock(b, scale);
                break;
        }
    }

    private static void ScaleInline(Inline inline, double scale)
    {
        if (inline.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue)
            inline.FontSize *= scale;

        if (inline is Span span)
        {
            foreach (var child in span.Inlines)
                ScaleInline(child, scale);
        }
    }

    private void PrintDirect_Click(object sender, RoutedEventArgs e)
    {
        if (PrintersCombo.SelectedItem is not PrintQueue queue)
        {
            PrintSystemDialog_Click(sender, e);
            return;
        }

        try
        {
            bool landscape = OrientationCombo.SelectedIndex == 1;
            if (_fixedDocument == null)
                RebuildPreview(landscape);

            var dlg = new PrintDialog
            {
                PrintQueue = queue,
                PrintTicket = BuildPrintTicket(queue, landscape)
            };

            // إرسال كل صفحة مصوّرة بدقة 300 DPI لضمان مطابقة 100% للمعاينة وتفادي اختفاء النصوص في تعريفات الطابعات
            var rasterPaginator = new RasterizedDocumentPaginator(_fixedDocument!.DocumentPaginator, dpi: 300);
            dlg.PrintDocument(rasterPaginator, _jobTitle);
            AppDialog.ShowInfo($"تم إرسال \"{_jobTitle}\" إلى الطابعة ({queue.Name}) بنجاح.", "تمت الطباعة");
            Close();
        }
        catch (Exception ex)
        {
            AppDialog.ShowError($"تعذر الإرسال للطابعة المختارة:\n{ex.Message}", "خطأ في الطباعة");
        }
    }

    private void PrintSystemDialog_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        bool landscape = OrientationCombo.SelectedIndex == 1;
        try
        {
            if (PrintersCombo.SelectedItem is PrintQueue selectedQueue)
            {
                dlg.PrintQueue = selectedQueue;
                dlg.PrintTicket = BuildPrintTicket(selectedQueue, landscape);
            }
            else
            {
                dlg.PrintTicket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
                dlg.PrintTicket.PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
                dlg.PrintTicket.OutputColor = OutputColor.Monochrome;
            }
        }
        catch { }

        if (dlg.ShowDialog() != true) return;

        bool chosenLandscape = dlg.PrintTicket?.PageOrientation == PageOrientation.Landscape;
        if (chosenLandscape != landscape || _fixedDocument == null)
            RebuildPreview(chosenLandscape);

        var rasterPaginator = new RasterizedDocumentPaginator(_fixedDocument!.DocumentPaginator, dpi: 300);
        dlg.PrintDocument(rasterPaginator, _jobTitle);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// يحوّل كل صفحة إلى صورة نقطية عالية الدقة (300 DPI) لحظة إرسالها للطابعة،
    /// لتفادي أخطاء GDIExporter / تعريفات الطابعات التي تُسقط بعض نصوص الخطوط العربية المدمجة أو العناوين البيضاء على خلفية سوداء.
    /// </summary>
    private sealed class RasterizedDocumentPaginator : DocumentPaginator
    {
        private readonly DocumentPaginator _source;
        private readonly double _dpi;

        public RasterizedDocumentPaginator(DocumentPaginator source, double dpi = 300)
        {
            _source = source;
            _dpi = dpi;
        }

        public override bool IsPageCountValid => _source.IsPageCountValid;
        public override int PageCount => _source.PageCount;

        public override Size PageSize
        {
            get => _source.PageSize;
            set => _source.PageSize = value;
        }

        public override IDocumentPaginatorSource Source => _source.Source;

        public override DocumentPage GetPage(int pageNumber)
        {
            using var srcPage = _source.GetPage(pageNumber);
            var size = (srcPage.Size.Width > 0 && srcPage.Size.Height > 0)
                ? srcPage.Size
                : _source.PageSize;

            if (srcPage.Visual is UIElement uie && (!uie.IsMeasureValid || !uie.IsArrangeValid))
            {
                uie.Measure(size);
                uie.Arrange(new Rect(size));
                uie.UpdateLayout();
            }

            double scale = _dpi / 96.0;
            int pixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width * scale));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height * scale));

            var container = new DrawingVisual();
            using (var dc = container.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, size.Width, size.Height));
                var brush = new VisualBrush(srcPage.Visual)
                {
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top
                };
                dc.DrawRectangle(brush, null, new Rect(0, 0, size.Width, size.Height));
            }

            var rtb = new RenderTargetBitmap(pixelWidth, pixelHeight, _dpi, _dpi, PixelFormats.Pbgra32);
            rtb.Render(container);
            rtb.Freeze();

            var outVisual = new DrawingVisual();
            using (var dc = outVisual.RenderOpen())
            {
                dc.DrawImage(rtb, new Rect(0, 0, size.Width, size.Height));
            }

            var bounds = new Rect(0, 0, size.Width, size.Height);
            return new DocumentPage(outVisual, size, bounds, bounds);
        }
    }
}
