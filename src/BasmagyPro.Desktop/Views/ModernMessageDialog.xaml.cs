using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace BasmagyPro.Desktop.Views;

public enum DialogTone
{
    Info,
    Success,
    Warning,
    Danger
}

public partial class ModernMessageDialog : Window
{
    public ModernMessageDialog(string title, string message, DialogTone tone, bool isConfirmation, string? warningNote = null)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        if (!string.IsNullOrWhiteSpace(warningNote))
        {
            WarningNoteText.Text = warningNote;
            WarningNoteText.Visibility = Visibility.Visible;
        }

        switch (tone)
        {
            case DialogTone.Success:
                IconGlyph.Text = "\uE73E";
                IconGlyph.Foreground = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
                OkBtn.Style = (Style)FindResource("SuccessButtonStyle");
                break;
            case DialogTone.Warning:
                IconGlyph.Text = "\uE7BA";
                IconGlyph.Foreground = new SolidColorBrush(Color.FromRgb(234, 88, 12));
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(255, 247, 237));
                OkBtn.Style = (Style)FindResource("WarningButtonStyle");
                break;
            case DialogTone.Danger:
                IconGlyph.Text = "\uEA39";
                IconGlyph.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
                OkBtn.Style = (Style)FindResource("DangerButtonStyle");
                break;
            default:
                IconGlyph.Text = "\uE946";
                IconGlyph.Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                break;
        }

        if (isConfirmation)
        {
            CancelBtn.Visibility = Visibility.Visible;
            OkBtn.Content = "تأكيد";
        }
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
