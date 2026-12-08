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

    private readonly FlowDocument _document;
    private readonly string _jobTitle;
    private bool _isInitializing = true;

    public PrintPreviewDialog(FlowDocument document, string jobTitle, bool defaultLandscape = false)
    {
        InitializeComponent();

        _document = document;
        _jobTitle = jobTitle;
        Title = $"معاينة قبل الطباعة — {jobTitle}";

        OrientationCombo.SelectedIndex = defaultLandscape ? 1 : 0;
        ApplyOrientation(defaultLandscape);
        LoadPrinters();

        PreviewViewer.Document = _document;
        _isInitializing = false;
    }

    public static void ShowPreview(FlowDocument document, string jobTitle, bool defaultLandscape = false, Window? owner = null)
    {
        var dlg = new PrintPreviewDialog(document, jobTitle, defaultLandscape)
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

        _document.PageWidth = w;
        _document.PageHeight = h;
        _document.PagePadding = new Thickness(30);
        _document.ColumnWidth = w - 60;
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

            _document.PageWidth = dlg.PrintableAreaWidth;
            _document.PageHeight = dlg.PrintableAreaHeight;
            _document.ColumnWidth = dlg.PrintableAreaWidth - 60;
            _document.PagePadding = new Thickness(30);

            dlg.PrintDocument(((IDocumentPaginatorSource)_document).DocumentPaginator, _jobTitle);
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

        _document.PageWidth = dlg.PrintableAreaWidth;
        _document.PageHeight = dlg.PrintableAreaHeight;
        _document.ColumnWidth = dlg.PrintableAreaWidth - 60;
        _document.PagePadding = new Thickness(30);

        dlg.PrintDocument(((IDocumentPaginatorSource)_document).DocumentPaginator, _jobTitle);
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
