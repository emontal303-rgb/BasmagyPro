using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using BasmagyPro.Desktop.Services;

namespace BasmagyPro.Desktop.Views;

public partial class LoginWindow : Window
{
    private readonly AuthService _auth;
    private bool _isPasswordVisible;

    private static string SavedLoginPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BasmagyPro",
        "login_prefs.dat");

    private class SavedCreds
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public LoginWindow(AuthService auth)
    {
        InitializeComponent();
        _auth = auth;
        LoadSavedCredentials();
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
            SaveOrClearCredentials(UsernameBox.Text.Trim(), password, RememberPasswordCheck.IsChecked == true);
            DialogResult = true;
            return;
        }

        ErrorText.Text = "اسم المستخدم أو كلمة المرور غير صحيحة.";
        ErrorText.Visibility = Visibility.Visible;
    }

    private static byte[] GetPrefsKey() =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{LicenseService.GetHardwareId()}|BasmagyPro-LoginPrefs"));

    private void LoadSavedCredentials()
    {
        try
        {
            if (!File.Exists(SavedLoginPath)) return;
            byte[] blob = File.ReadAllBytes(SavedLoginPath);
            if (blob.Length <= 28) return;

            byte[] iv = blob[..12];
            byte[] tag = blob[12..28];
            byte[] cipher = blob[28..];
            byte[] plain = new byte[cipher.Length];
            using var aes = new AesGcm(GetPrefsKey(), 16);
            aes.Decrypt(iv, cipher, tag, plain);

            var saved = JsonSerializer.Deserialize<SavedCreds>(Encoding.UTF8.GetString(plain));
            if (saved != null)
            {
                UsernameBox.Text = saved.Username;
                PasswordBox.Password = saved.Password;
                RememberPasswordCheck.IsChecked = true;
            }
        }
        catch { }
    }

    private static void SaveOrClearCredentials(string username, string password, bool remember)
    {
        try
        {
            if (!remember)
            {
                if (File.Exists(SavedLoginPath))
                    File.Delete(SavedLoginPath);
                return;
            }

            var dir = Path.GetDirectoryName(SavedLoginPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            byte[] plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new SavedCreds
            {
                Username = username,
                Password = password
            }));
            byte[] iv = RandomNumberGenerator.GetBytes(12);
            byte[] tag = new byte[16];
            byte[] cipher = new byte[plain.Length];
            using var aes = new AesGcm(GetPrefsKey(), 16);
            aes.Encrypt(iv, plain, cipher, tag);

            byte[] blob = new byte[12 + 16 + cipher.Length];
            Buffer.BlockCopy(iv, 0, blob, 0, 12);
            Buffer.BlockCopy(tag, 0, blob, 12, 16);
            Buffer.BlockCopy(cipher, 0, blob, 28, cipher.Length);
            File.WriteAllBytes(SavedLoginPath, blob);
        }
        catch { }
    }
}
