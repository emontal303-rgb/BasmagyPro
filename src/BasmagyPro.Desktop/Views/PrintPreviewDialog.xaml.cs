using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class PrintPreviewDialog : Window
{
    private const double A4ShortDip = 793.7;
    private const double A4LongDip = 1122.5;
    private const double PageMargin = 34.0;

    private readonly Func<double, FlowDocument> _documentBuilder;
    private readonly string _jobTitle;
    private FlowDocument _document = null!;
    private bool _isInitializing = true;

    public PrintPreviewDialog(Func<double, FlowDocument> documentBuilder, string jobTitle, bool defaultLandscape = false)
    {
        InitializeComponent();

        _documentBuilder = documentBuilder;
        _jobTitle = jobTitle;
        Title = $"معاينة قبل الطباعة — {jobTitle}";

        OrientationCombo.SelectedIndex = defaultLandscape ? 1 : 0;
        ApplyOrientation(defaultLandscape);
        LoadPrinters();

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

    private void OrientationCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        bool landscape = OrientationCombo.SelectedIndex == 1;
        ApplyOrientation(landscape);
    }

    private void ApplyOrientation(bool landscape)
    {
        double w = landscape ? A4LongDip : A4ShortDip;
        double h = landscape ? A4ShortDip : A4LongDip;
        double contentWidth = w - (PageMargin * 2);

        _document = _documentBuilder(contentWidth);
        _document.PageWidth = w;
        _document.PageHeight = h;
        _document.PagePadding = new Thickness(PageMargin);
        _document.ColumnWidth = contentWidth;

        PreviewViewer.Document = _document;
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
            var dlg = new PrintDialog
            {
                PrintQueue = queue
            };
            dlg.PrintTicket.PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait;

            double w = dlg.PrintableAreaWidth;
            double h = dlg.PrintableAreaHeight;
            double contentWidth = Math.Max(200, w - (PageMargin * 2));

            var docToPrint = _documentBuilder(contentWidth);
            docToPrint.PageWidth = w;
            docToPrint.PageHeight = h;
            docToPrint.ColumnWidth = contentWidth;
            docToPrint.PagePadding = new Thickness(PageMargin);

            dlg.PrintDocument(((IDocumentPaginatorSource)docToPrint).DocumentPaginator, _jobTitle);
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
            dlg.PrintTicket.PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
        }
        catch { }

        if (dlg.ShowDialog() != true) return;

        double w = dlg.PrintableAreaWidth;
        double h = dlg.PrintableAreaHeight;
        double contentWidth = Math.Max(200, w - (PageMargin * 2));

        var docToPrint = _documentBuilder(contentWidth);
        docToPrint.PageWidth = w;
        docToPrint.PageHeight = h;
        docToPrint.ColumnWidth = contentWidth;
        docToPrint.PagePadding = new Thickness(PageMargin);

        dlg.PrintDocument(((IDocumentPaginatorSource)docToPrint).DocumentPaginator, _jobTitle);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
