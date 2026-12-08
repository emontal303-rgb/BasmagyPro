using System.Windows;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class LicenseActivationDialog : Window
{
    private readonly LicenseService _licenseService;

    public LicenseActivationDialog(LicenseService licenseService, LicenseStatusInfo status)
    {
        InitializeComponent();
        _licenseService = licenseService;
        HardwareIdBox.Text = status.HardwareId;
        StatusSubtitle.Text = status.SummaryText;
        if (status.IsAppAllowed)
            StatusSubtitle.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 99, 235));
    }

    private void CopyHardwareId_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(HardwareIdBox.Text);
            ErrorText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
            ErrorText.Text = "تم نسخ كود الجهاز إلى الحافظة.";
            ErrorText.Visibility = Visibility.Visible;
        }
        catch { }
    }

    private void PasteKey_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                LicenseKeyBox.Text = Clipboard.GetText().Trim();
                ErrorText.Visibility = Visibility.Collapsed;
            }
        }
        catch { }
    }

    private void Activate_Click(object sender, RoutedEventArgs e)
    {
        if (_licenseService.TryActivate(LicenseKeyBox.Text, out var msg))
        {
            var successDlg = new LicenseActivatedDialog(msg, HardwareIdBox.Text) { Owner = this };
            successDlg.ShowDialog();
            DialogResult = true;
            Close();
        }
        else
        {
            ErrorText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
            ErrorText.Text = msg;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
