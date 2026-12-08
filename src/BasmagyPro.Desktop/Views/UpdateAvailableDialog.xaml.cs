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

        if (!string.IsNullOrWhiteSpace(update.ReleaseNotes))
        {
            NotesText.Text = update.ReleaseNotes.Trim();
            NotesBorder.Visibility = Visibility.Visible;
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        InstallBtn.IsEnabled = false;
        LaterBtn.IsEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        DownloadProgressPanel.Visibility = Visibility.Visible;

        try
        {
            bool launched = await _updateService.DownloadAndInstallAsync(_update);
            if (launched)
            {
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
