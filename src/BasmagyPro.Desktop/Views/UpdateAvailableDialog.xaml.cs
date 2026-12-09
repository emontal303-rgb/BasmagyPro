using System.Windows;
using System.Windows.Media;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class UpdateAvailableDialog : Window
{
    private readonly UpdateCheckResult _update;
    private readonly GitHubUpdateService _updateService;
    private CancellationTokenSource? _downloadCts;

    public UpdateAvailableDialog(UpdateCheckResult update, GitHubUpdateService updateService)
    {
        InitializeComponent();
        _update = update;
        _updateService = updateService;

        CurrentVersionText.Text = update.CurrentVersion;
        LatestVersionText.Text = $"v{update.LatestVersion}";

        string sizeText = update.AssetSizeBytes.HasValue && update.AssetSizeBytes.Value > 0
            ? $" ({update.AssetSizeBytes.Value / (1024.0 * 1024.0):N1} MB)"
            : string.Empty;

        if (update.IsDeltaUpdate)
        {
            UpdateTypeText.Text = $"تحديث تفاضلي سريع — سيتم تحميل فرق التحديثات فقط{sizeText} وتحديث النسخة الحالية مباشرة";
        }
        else if (update.VelopackUpdateInfo != null)
        {
            UpdateTypeText.Text = $"تحديث مباشر للنسخة الحالية{sizeText} بدون إنشاء نسخة إضافية";
            UpdateTypeBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF"));
            UpdateTypeBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#BFDBFE"));
            UpdateTypeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E40AF"));
        }
        else
        {
            UpdateTypeText.Text = $"حزمة التثبيت الكاملة{sizeText} (بعد هذا التثبيت ستعمل جميع التحديثات القادمة بتحميل الفرق فقط)";
            UpdateTypeBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
            UpdateTypeBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE68A"));
            UpdateTypeText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#92400E"));
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var ct = _downloadCts.Token;

        InstallBtn.IsEnabled = false;
        LaterBtn.Visibility = Visibility.Collapsed;
        CancelBtn.Visibility = Visibility.Visible;
        CancelBtn.IsEnabled = true;
        ErrorText.Visibility = Visibility.Collapsed;
        DownloadProgressBar.Value = 0;
        DownloadPercentText.Text = "0%";
        DownloadStatusText.Text = _update.IsDeltaUpdate
            ? "جارٍ بدء تحميل فرق التحديثات..."
            : "جارٍ بدء تحميل التحديث...";
        DownloadProgressPanel.Visibility = Visibility.Visible;

        try
        {
            var progress = new Progress<(int Percent, long DownloadedBytes, long? TotalBytes)>(p =>
            {
                if (ct.IsCancellationRequested) return;
                if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0)
                {
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = p.Percent;
                    DownloadPercentText.Text = $"{p.Percent}%";
                    double dlMb = p.DownloadedBytes / (1024.0 * 1024.0);
                    double totMb = p.TotalBytes.Value / (1024.0 * 1024.0);
                    DownloadStatusText.Text = $"جارٍ تحميل التحديث ({dlMb:N1} / {totMb:N1} MB)...";
                }
                else
                {
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = 50;
                    double dlMb = p.DownloadedBytes / (1024.0 * 1024.0);
                    DownloadPercentText.Text = $"{dlMb:N1} MB";
                    DownloadStatusText.Text = $"جارٍ تحميل التحديث ({dlMb:N1} MB)...";
                }
            });

            bool launched = await _updateService.DownloadAndInstallAsync(_update, progress, ct);
            if (launched)
            {
                CancelBtn.IsEnabled = false;
                DownloadStatusText.Text = _update.VelopackUpdateInfo != null
                    ? "تم التحميل! جارٍ تطبيق التحديث وإعادة التشغيل..."
                    : "تم التحميل! جارٍ فتح معالج التثبيت...";
                await Task.Delay(350);
                if (_update.VelopackUpdateInfo == null)
                    System.Windows.Application.Current.Shutdown();
                return;
            }
            Close();
        }
        catch (OperationCanceledException)
        {
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            CancelBtn.Visibility = Visibility.Collapsed;
            LaterBtn.Visibility = Visibility.Visible;
            LaterBtn.IsEnabled = true;
            InstallBtn.IsEnabled = true;
            ErrorText.Text = "تم إلغاء تحميل التحديث.";
            ErrorText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            CancelBtn.Visibility = Visibility.Collapsed;
            LaterBtn.Visibility = Visibility.Visible;
            LaterBtn.IsEnabled = true;
            InstallBtn.IsEnabled = true;
            ErrorText.Text = $"تعذر تحميل التحديث: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        CancelBtn.IsEnabled = false;
        DownloadStatusText.Text = "جارٍ إلغاء التحديث...";
        _downloadCts?.Cancel();
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _downloadCts = null;
        base.OnClosed(e);
    }
}
