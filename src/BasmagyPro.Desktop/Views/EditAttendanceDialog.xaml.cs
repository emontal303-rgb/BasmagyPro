using System.Windows;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;

namespace BasmagyPro.Desktop.Views;

public partial class EditAttendanceDialog : Window
{
    public TimeSpan? CheckInTime { get; private set; }
    public TimeSpan? CheckOutTime { get; private set; }
    public AttendanceStatus SelectedStatus { get; private set; }
    public string EditReason { get; private set; } = string.Empty;

    public EditAttendanceDialog(DailyAttendance record)
    {
        InitializeComponent();
        HeaderText.Text = $"{record.Employee?.ArabicName ?? "موظف"} — {record.WorkDate:yyyy-MM-dd}";
        CheckInBox.Text = record.CheckIn?.ToString("HH:mm") ?? string.Empty;
        CheckOutBox.Text = record.CheckOut?.ToString("HH:mm") ?? string.Empty;
        StatusCombo.ItemsSource = Enum.GetValues(typeof(AttendanceStatus));
        StatusCombo.SelectedItem = record.Status;
        ReasonBox.Text = record.EditReason ?? string.Empty;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ReasonBox.Text))
        {
            AppDialog.ShowWarning("يجب إدخال سبب التعديل اليدوي.");
            return;
        }

        TimeSpan? inTime = null;
        if (!string.IsNullOrWhiteSpace(CheckInBox.Text))
        {
            if (!TimeSpan.TryParse(CheckInBox.Text.Trim(), out var parsedIn))
            {
                AppDialog.ShowWarning("صيغة وقت الدخول غير صحيحة (مثال: 09:00).", "خطأ");
                return;
            }
            inTime = parsedIn;
        }

        TimeSpan? outTime = null;
        if (!string.IsNullOrWhiteSpace(CheckOutBox.Text))
        {
            if (!TimeSpan.TryParse(CheckOutBox.Text.Trim(), out var parsedOut))
            {
                AppDialog.ShowWarning("صيغة وقت الخروج غير صحيحة (مثال: 17:30).", "خطأ");
                return;
            }
            outTime = parsedOut;
        }

        CheckInTime = inTime;
        CheckOutTime = outTime;
        SelectedStatus = StatusCombo.SelectedItem is AttendanceStatus st ? st : AttendanceStatus.Present;
        EditReason = ReasonBox.Text.Trim();
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
