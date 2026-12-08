using System.Windows;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class UpdateAvailableDialog : Window
{
    private readonly UpdateCheckResult _update;
    private readonly GitHubUpdateService _updateService;

    public UpdateAvailableDialog(UpdateCheckResult update, GitHubUpdateService updateService)
    {
        InitializeComponent();
        _update = update;
        _updateService = updateService;

        CurrentVersionText.Text = update.CurrentVersion;
        LatestVersionText.Text = $"v{update.LatestVersion}";
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        LaterBtn.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        DownloadProgressPanel.Visibility = Visibility.Visible;

        try
        {
            var progress = new Progress<(int Percent, long DownloadedBytes, long? TotalBytes)>(p =>
            {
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

            bool launched = await _updateService.DownloadAndInstallAsync(_update, progress);
            if (launched)
            {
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
        catch (Exception ex)
        {
            DownloadProgressPanel.Visibility = Visibility.Collapsed;
            InstallBtn.IsEnabled = true;
            LaterBtn.IsEnabled = true;
            ErrorText.Text = $"تعذر تحميل التحديث: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
