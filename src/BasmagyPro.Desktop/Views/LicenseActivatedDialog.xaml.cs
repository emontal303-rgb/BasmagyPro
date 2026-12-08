using System.Windows;

namespace BasmagyPro.Desktop.Views;

public partial class LicenseActivatedDialog : Window
{
    public LicenseActivatedDialog(string message, string hardwareId)
    {
        InitializeComponent();
        MessageText.Text = message;
        HardwareIdText.Text = hardwareId;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
