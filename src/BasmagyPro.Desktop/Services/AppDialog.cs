using System.Windows;
using BasmagyPro.Desktop.Views;

namespace BasmagyPro.Desktop.Services;

public static class AppDialog
{
    public static void ShowInfo(string message, string title = "معلومة")
        => Show(title, message, DialogTone.Info, false);

    public static void ShowSuccess(string message, string title = "تم بنجاح")
        => Show(title, message, DialogTone.Success, false);

    public static void ShowWarning(string message, string title = "تنبيه", string? warningNote = null)
        => Show(title, message, DialogTone.Warning, false, warningNote);

    public static void ShowError(string message, string title = "خطأ")
        => Show(title, message, DialogTone.Danger, false);

    public static bool Confirm(string message, string title = "تأكيد الإجراء", bool isDanger = false, string? warningNote = null)
        => Show(title, message, isDanger ? DialogTone.Danger : DialogTone.Warning, true, warningNote);

    private static bool Show(string title, string message, DialogTone tone, bool isConfirmation, string? warningNote = null)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var dlg = new ModernMessageDialog(title, message, tone, isConfirmation, warningNote);
        if (owner != null && owner.IsLoaded && owner.IsVisible)
            dlg.Owner = owner;
        else
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        return dlg.ShowDialog() == true;
    }
}
