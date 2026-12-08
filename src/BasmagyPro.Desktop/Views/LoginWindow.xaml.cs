using System.Windows;
using System.Windows.Media;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly AuthService _auth;
    private bool _isPasswordVisible;

    public LoginWindow(AuthService auth)
    {
        InitializeComponent();
        _auth = auth;
        PasswordBox.Focus();
    }

    private void TogglePassword_Click(object sender, RoutedEventArgs e)
    {
        _isPasswordVisible = !_isPasswordVisible;
        if (_isPasswordVisible)
        {
            VisiblePasswordBox.Text = PasswordBox.Password;
            PasswordBox.Visibility = Visibility.Collapsed;
            VisiblePasswordBox.Visibility = Visibility.Visible;
            EyeIcon.Foreground = (Brush)FindResource("AccentBlue");
            VisiblePasswordBox.Focus();
            VisiblePasswordBox.CaretIndex = VisiblePasswordBox.Text.Length;
        }
        else
        {
            PasswordBox.Password = VisiblePasswordBox.Text;
            VisiblePasswordBox.Visibility = Visibility.Collapsed;
            PasswordBox.Visibility = Visibility.Visible;
            EyeIcon.Foreground = (Brush)FindResource("TextMuted");
            PasswordBox.Focus();
        }
    }

    private void Login_Click(object sender, RoutedEventArgs e)
    {
        var password = _isPasswordVisible ? VisiblePasswordBox.Text : PasswordBox.Password;
        if (_auth.Login(UsernameBox.Text, password))
        {
            DialogResult = true;
            return;
        }

        ErrorText.Text = "اسم المستخدم أو كلمة المرور غير صحيحة.";
        ErrorText.Visibility = Visibility.Visible;
    }
}
