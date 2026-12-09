using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Backup;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace BasmagyPro.Desktop.ViewModels;

public class BackupFileInfo : ViewModelBase
{
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
    public string FileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string SizeFormatted { get; set; } = string.Empty;
}

public class SettingsAndBackupViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
    private readonly SqliteBackupService _backupService;
    private readonly CacheService _cacheService;
    private readonly AuthService _auth;
    private readonly Action<string> _setStatus;
    private readonly Action _requestSwitchUser;
    private readonly Action? _onFactoryReset;
    private readonly Action? _onDatabaseRestored;
    private readonly Action<double>? _onUiScaleChanged;
    private readonly Action? _onWeeklyReminderChanged;
    private readonly GitHubUpdateService _updateService = new();
    private readonly LicenseService _licenseService = new();
    private UpdateCheckResult? _latestUpdateResult;

    private static readonly double[] ZoomLevels = { 0.85, 0.90, 0.95, 1.00, 1.05, 1.10, 1.15 };
    private int _zoomIndex = 3; // 1.00 الافتراضي

    public ObservableCollection<BackupFileInfo> AvailableBackups { get; } = new();
    public ObservableCollection<AuditLog> RecentAuditLogs { get; } = new();
    public ObservableCollection<AppUser> AppUsers { get; } = new();

    public Array UserRoles => Enum.GetValues(typeof(UserRole));

    public bool IsAdmin => _auth.IsAdmin;
    public string CurrentUserDisplay => $"{_auth.CurrentUsername} ({_auth.CurrentRoleDisplay})";

    private string _companyName = "شركتي";
    public string CompanyName { get => _companyName; set => SetProperty(ref _companyName, value); }

    private string _logoPath = string.Empty;
    public string LogoPath { get => _logoPath; set => SetProperty(ref _logoPath, value); }

    private string _backupFolderPath = AppPaths.BackupsFolder;
    public string BackupFolderPath { get => _backupFolderPath; set => SetProperty(ref _backupFolderPath, value); }

    private bool _autoBackupOnExit = true;
    public bool AutoBackupOnExit { get => _autoBackupOnExit; set => SetProperty(ref _autoBackupOnExit, value); }

    private bool _enableWeeklyPayrollReminder = true;
    public bool EnableWeeklyPayrollReminder { get => _enableWeeklyPayrollReminder; set => SetProperty(ref _enableWeeklyPayrollReminder, value); }

    private int _maxBackupsToKeep = 10;
    public int MaxBackupsToKeep { get => _maxBackupsToKeep; set => SetProperty(ref _maxBackupsToKeep, value); }

    public bool CanZoomIn => _zoomIndex < ZoomLevels.Length - 1;
    public bool CanZoomOut => _zoomIndex > 0;
    public bool IsNotDefaultZoom => _zoomIndex != 3;
    public string UiScaleDisplay
    {
        get
        {
            int pct = (int)Math.Round(ZoomLevels[_zoomIndex] * 100);
            int delta = _zoomIndex - 3;
            return delta == 0
                ? $"{pct}% (الافتراضي)"
                : delta > 0 ? $"{pct}% (+{delta})" : $"{pct}% ({delta})";
        }
    }

    private int _backupsToDeleteCount = 5;
    public int BackupsToDeleteCount { get => _backupsToDeleteCount; set => SetProperty(ref _backupsToDeleteCount, value); }

    private string _lastCacheCleanupText = "التنظيف التلقائي اليومي مفعّل";
    public string LastCacheCleanupText { get => _lastCacheCleanupText; set => SetProperty(ref _lastCacheCleanupText, value); }

    private BackupFileInfo? _selectedBackup;
    public BackupFileInfo? SelectedBackup { get => _selectedBackup; set => SetProperty(ref _selectedBackup, value); }

    // --- User Management ---
    private AppUser? _selectedAppUser;
    public AppUser? SelectedAppUser
    {
        get => _selectedAppUser;
        set
        {
            if (SetProperty(ref _selectedAppUser, value) && value != null)
            {
                EditUsername = value.Username;
                EditUserRole = value.Role;
                EditNewPassword = string.Empty;
            }
        }
    }

    private string _editUsername = string.Empty;
    public string EditUsername { get => _editUsername; set => SetProperty(ref _editUsername, value); }

    private string _editNewPassword = string.Empty;
    public string EditNewPassword { get => _editNewPassword; set => SetProperty(ref _editNewPassword, value); }

    private UserRole _editUserRole = UserRole.User;
    public UserRole EditUserRole { get => _editUserRole; set => SetProperty(ref _editUserRole, value); }

    public ICommand BrowseLogoCommand { get; }
    public ICommand BrowseBackupFolderCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand SaveBackupSettingsCommand { get; }
    public ICommand CreateBackupNowCommand { get; }
    public ICommand SaveBackupToCustomPathCommand { get; }
    public ICommand CleanCacheNowCommand { get; }
    public ICommand RestoreBackupCommand { get; }
    public ICommand DeleteSelectedBackupsCommand { get; }
    public ICommand DeleteOldestCountCommand { get; }
    public ICommand RefreshBackupsCommand { get; }
    public ICommand SwitchUserCommand { get; }
    public ICommand SaveUserChangesCommand { get; }
    public ICommand AddNewUserCommand { get; }
    public ICommand FactoryResetCommand { get; }
    public string CurrentAppVersion => $"الإصدار {GitHubUpdateService.GetCurrentVersionString()}";

    private string _updateStatusText = "جاهز للتحقق من التحديثات";
    public string UpdateStatusText { get => _updateStatusText; set => SetProperty(ref _updateStatusText, value); }

    private bool _isCheckingUpdate;
    public bool IsCheckingUpdate
    {
        get => _isCheckingUpdate;
        set
        {
            if (SetProperty(ref _isCheckingUpdate, value))
                OnPropertyChanged(nameof(IsNotCheckingUpdate));
        }
    }
    public bool IsNotCheckingUpdate => !IsCheckingUpdate;

    private bool _isUpdateAvailable;
    public bool IsUpdateAvailable { get => _isUpdateAvailable; set => SetProperty(ref _isUpdateAvailable, value); }

    private string _hardwareId = LicenseService.GetHardwareId();
    public string HardwareId { get => _hardwareId; set => SetProperty(ref _hardwareId, value); }

    private string _licenseStatusText = string.Empty;
    public string LicenseStatusText { get => _licenseStatusText; set => SetProperty(ref _licenseStatusText, value); }

    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ResetZoomCommand { get; }
    public ICommand CheckForUpdatesCommand { get; }
    public ICommand InstallUpdateCommand { get; }
    public ICommand CopyHardwareIdCommand { get; }
    public ICommand OpenActivationCommand { get; }

    public SettingsAndBackupViewModel(
        IDbContextFactory<BasmagyDbContext> dbFactory,
        SqliteBackupService backupService,
        CacheService cacheService,
        AuthService auth,
        Action<string> setStatus,
        Action requestSwitchUser,
        Action? onFactoryReset = null,
        Action? onDatabaseRestored = null,
        Action<double>? onUiScaleChanged = null,
        Action? onWeeklyReminderChanged = null)
    {
        _dbFactory = dbFactory;
        _backupService = backupService;
        _cacheService = cacheService;
        _auth = auth;
        _setStatus = setStatus;
        _requestSwitchUser = requestSwitchUser;
        _onFactoryReset = onFactoryReset;
        _onDatabaseRestored = onDatabaseRestored;
        _onUiScaleChanged = onUiScaleChanged;
        _onWeeklyReminderChanged = onWeeklyReminderChanged;

        _auth.AuthStateChanged += OnAuthStateChanged;

        BrowseLogoCommand = new RelayCommand(_ => BrowseLogo());
        BrowseBackupFolderCommand = new RelayCommand(_ => BrowseBackupFolder());
        SaveSettingsCommand = new RelayCommand(_ => SaveSettings());
        SaveBackupSettingsCommand = new RelayCommand(_ => SaveBackupSettings());
        CreateBackupNowCommand = new RelayCommand(_ => CreateBackupNow());
        SaveBackupToCustomPathCommand = new RelayCommand(_ => SaveBackupToCustomPath());
        CleanCacheNowCommand = new RelayCommand(_ => CleanCacheNow());
        RestoreBackupCommand = new RelayCommand(_ => RestoreSelectedBackup(), _ => SelectedBackup != null);
        DeleteSelectedBackupsCommand = new RelayCommand(_ => DeleteSelectedBackups());
        DeleteOldestCountCommand = new RelayCommand(_ => DeleteOldestCount());
        RefreshBackupsCommand = new RelayCommand(_ => LoadBackups());
        SwitchUserCommand = new RelayCommand(_ => _requestSwitchUser());
        SaveUserChangesCommand = new RelayCommand(_ => SaveUserChanges(), _ => SelectedAppUser != null);
        AddNewUserCommand = new RelayCommand(_ => AddNewUser());
        FactoryResetCommand = new RelayCommand(_ => FactoryReset());
        ZoomInCommand = new RelayCommand(_ => SetZoomIndex(_zoomIndex + 1), _ => CanZoomIn);
        ZoomOutCommand = new RelayCommand(_ => SetZoomIndex(_zoomIndex - 1), _ => CanZoomOut);
        ResetZoomCommand = new RelayCommand(_ => SetZoomIndex(3), _ => IsNotDefaultZoom);
        CheckForUpdatesCommand = new RelayCommand(_ => _ = CheckForUpdatesAsync(), _ => IsNotCheckingUpdate);
        InstallUpdateCommand = new RelayCommand(_ => _ = InstallUpdateAsync(), _ => IsUpdateAvailable && IsNotCheckingUpdate);
        CopyHardwareIdCommand = new RelayCommand(_ => CopyHardwareId());
        OpenActivationCommand = new RelayCommand(_ => OpenActivation());

        LoadData();
    }

    private void OnAuthStateChanged()
    {
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(CurrentUserDisplay));
    }

    public void Dispose()
    {
        _auth.AuthStateChanged -= OnAuthStateChanged;
    }

    public void LoadData()
    {
        using (var db = _dbFactory.CreateDbContext())
        {
            var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
            if (settings != null)
            {
                CompanyName = settings.CompanyName;
                LogoPath = settings.LogoPath ?? string.Empty;
                BackupFolderPath = string.IsNullOrWhiteSpace(settings.BackupFolderPath) ? AppPaths.BackupsFolder : settings.BackupFolderPath;
                AutoBackupOnExit = settings.AutoBackupOnExit;
                EnableWeeklyPayrollReminder = settings.EnableWeeklyPayrollReminder;
                MaxBackupsToKeep = settings.MaxBackupsToKeep;
                _zoomIndex = FindNearestZoomIndex(settings.UiScale);
                NotifyZoomProperties();
            }
        }

        LoadBackups();
        LoadUsers();
        LoadAuditLogs();
        UpdateCacheStatusText();
        RefreshLicenseStatus();
    }

    private void RefreshLicenseStatus()
    {
        var status = _licenseService.GetLicenseStatus();
        HardwareId = status.HardwareId;
        LicenseStatusText = status.SummaryText;
    }

    private void CopyHardwareId()
    {
        try
        {
            Clipboard.SetText(HardwareId);
            _setStatus($"تم نسخ كود الجهاز: {HardwareId}");
        }
        catch { }
    }

    private void OpenActivation()
    {
        var status = _licenseService.GetLicenseStatus();
        var dlg = new Views.LicenseActivationDialog(_licenseService, status)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        if (dlg.ShowDialog() == true)
            RefreshLicenseStatus();
    }

    public void ApplyUpdateCheckResult(UpdateCheckResult result)
    {
        _latestUpdateResult = result;
        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            IsUpdateAvailable = false;
            UpdateStatusText = result.ErrorMessage;
            return;
        }

        if (result.IsUpdateAvailable)
        {
            IsUpdateAvailable = true;
            string sizeLabel = result.AssetSizeBytes.HasValue && result.AssetSizeBytes.Value > 0
                ? $" — {result.AssetSizeBytes.Value / (1024.0 * 1024.0):N1} MB"
                : string.Empty;
            string modeLabel = result.IsDeltaUpdate ? "تحديث تفاضلي سريع" : "جاهز للتحميل والتثبيت";
            UpdateStatusText = $"يتوفر إصدار جديد: v{result.LatestVersion} ({modeLabel}{sizeLabel})";
        }
        else
        {
            IsUpdateAvailable = false;
            UpdateStatusText = $"أنت تستخدم أحدث إصدار ({result.CurrentVersion})";
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        IsCheckingUpdate = true;
        UpdateStatusText = "جارٍ التحقق من وجود تحديثات...";
        CommandManager.InvalidateRequerySuggested();

        try
        {
            var result = await _updateService.CheckForUpdatesAsync();
            ApplyUpdateCheckResult(result);
            _setStatus(UpdateStatusText);

            if (result.IsUpdateAvailable)
            {
                var dlg = new Views.UpdateAvailableDialog(result, _updateService)
                {
                    Owner = System.Windows.Application.Current.MainWindow
                };
                dlg.ShowDialog();
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                AppDialog.ShowWarning(result.ErrorMessage, "التحقق من التحديثات");
            }
            else
            {
                AppDialog.ShowInfo($"أنت تستخدم أحدث إصدار من البرنامج ({result.CurrentVersion}).", "لا توجد تحديثات جديدة");
            }
        }
        finally
        {
            IsCheckingUpdate = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_latestUpdateResult == null || !_latestUpdateResult.IsUpdateAvailable)
            return;

        IsCheckingUpdate = true;
        UpdateStatusText = $"جارٍ تحميل التحديث v{_latestUpdateResult.LatestVersion}...";
        CommandManager.InvalidateRequerySuggested();

        try
        {
            bool launched = await _updateService.DownloadAndInstallAsync(_latestUpdateResult);
            if (launched)
            {
                if (_latestUpdateResult.VelopackUpdateInfo == null)
                    System.Windows.Application.Current.Shutdown();
            }
            else
            {
                UpdateStatusText = "تم فتح صفحة التحميل في المتصفح.";
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = "تعذر تحميل التحديث.";
            AppDialog.ShowError($"تعذر تحميل التحديث:\n{ex.Message}", "خطأ في التحديث");
        }
        finally
        {
            IsCheckingUpdate = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private static int FindNearestZoomIndex(double scale)
    {
        int bestIdx = 3;
        double bestDiff = double.MaxValue;
        for (int i = 0; i < ZoomLevels.Length; i++)
        {
            var diff = Math.Abs(ZoomLevels[i] - scale);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private void SetZoomIndex(int newIndex)
    {
        int clamped = Math.Clamp(newIndex, 0, ZoomLevels.Length - 1);
        if (clamped == _zoomIndex) return;

        _zoomIndex = clamped;
        double scale = ZoomLevels[_zoomIndex];
        _onUiScaleChanged?.Invoke(scale);
        NotifyZoomProperties();

        try
        {
            using var db = _dbFactory.CreateDbContext();
            var settings = db.CompanySettings.FirstOrDefault();
            if (settings != null)
            {
                settings.UiScale = scale;
                db.SaveChanges();
            }
        }
        catch { }

        _setStatus($"تم ضبط حجم عرض البرنامج على {UiScaleDisplay}");
    }

    private void NotifyZoomProperties()
    {
        OnPropertyChanged(nameof(CanZoomIn));
        OnPropertyChanged(nameof(CanZoomOut));
        OnPropertyChanged(nameof(IsNotDefaultZoom));
        OnPropertyChanged(nameof(UiScaleDisplay));
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateCacheStatusText()
    {
        var last = _cacheService.GetLastCleanupDate();
        LastCacheCleanupText = last.HasValue
            ? $"آخر تنظيف للكاش: {last.Value:yyyy-MM-dd HH:mm} (التنظيف اليومي التلقائي مفعّل)"
            : "التنظيف اليومي التلقائي للكاش مفعّل";
    }

    private void LoadBackups()
    {
        AvailableBackups.Clear();
        var folder = string.IsNullOrWhiteSpace(BackupFolderPath) ? AppPaths.BackupsFolder : BackupFolderPath;
        if (!Directory.Exists(folder)) return;

        var files = new DirectoryInfo(folder)
            .GetFiles("*.db")
            .OrderByDescending(f => f.CreationTime);

        foreach (var f in files)
        {
            AvailableBackups.Add(new BackupFileInfo
            {
                FileName = f.Name,
                FullPath = f.FullName,
                CreatedAt = f.CreationTime,
                SizeFormatted = $"{f.Length / 1024.0:N1} KB"
            });
        }
    }

    private void LoadUsers()
    {
        var selectedId = SelectedAppUser?.Id;
        AppUsers.Clear();
        using var db = _dbFactory.CreateDbContext();
        foreach (var u in db.AppUsers.AsNoTracking().OrderBy(x => x.Id).ToList())
            AppUsers.Add(u);

        if (selectedId.HasValue)
            SelectedAppUser = AppUsers.FirstOrDefault(u => u.Id == selectedId.Value);
        if (SelectedAppUser == null && AppUsers.Count > 0)
            SelectedAppUser = AppUsers[0];
    }

    private void LoadAuditLogs()
    {
        RecentAuditLogs.Clear();
        using var db = _dbFactory.CreateDbContext();
        foreach (var log in db.AuditLogs.AsNoTracking().OrderByDescending(l => l.CreatedAt).Take(30).ToList())
            RecentAuditLogs.Add(log);
    }

    private void BrowseLogo()
    {
        var dlg = new OpenFileDialog
        {
            Title = "اختر شعار الشركة",
            Filter = "ملفات الصور (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (dlg.ShowDialog() == true)
            LogoPath = dlg.FileName;
    }

    private void BrowseBackupFolder()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تغيير مجلد النسخ الاحتياطي متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var dlg = new OpenFolderDialog { Title = "اختر المجلد الرئيسي لحفظ النسخ الاحتياطية" };
        if (dlg.ShowDialog() == true)
        {
            BackupFolderPath = dlg.FolderName;

            using var db = _dbFactory.CreateDbContext();
            var settings = db.CompanySettings.FirstOrDefault();
            if (settings == null)
            {
                settings = new CompanySettings();
                db.CompanySettings.Add(settings);
            }
            settings.BackupFolderPath = BackupFolderPath;
            db.SaveChanges();
            _setStatus($"تم تحديث وحفظ المجلد الرئيسي للنسخ الاحتياطية: {BackupFolderPath}");
            LoadBackups();
        }
    }

    private void SaveSettings()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعديل الإعدادات متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.FirstOrDefault();
        if (settings == null)
        {
            settings = new CompanySettings();
            db.CompanySettings.Add(settings);
        }

        settings.CompanyName = string.IsNullOrWhiteSpace(CompanyName) ? "شركتي" : CompanyName.Trim();
        settings.LogoPath = string.IsNullOrWhiteSpace(LogoPath) ? null : LogoPath.Trim();
        settings.EnableWeeklyPayrollReminder = EnableWeeklyPayrollReminder;

        db.SaveChanges();
        _onWeeklyReminderChanged?.Invoke();
        _setStatus("تم حفظ إعدادات الشركة بنجاح.");
    }

    private void SaveBackupSettings()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعديل إعدادات النسخ الاحتياطي متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        using var db = _dbFactory.CreateDbContext();
        var settings = db.CompanySettings.FirstOrDefault();
        if (settings == null)
        {
            settings = new CompanySettings();
            db.CompanySettings.Add(settings);
        }

        settings.BackupFolderPath = string.IsNullOrWhiteSpace(BackupFolderPath) ? AppPaths.BackupsFolder : BackupFolderPath.Trim();
        settings.AutoBackupOnExit = AutoBackupOnExit;
        settings.MaxBackupsToKeep = Math.Max(1, MaxBackupsToKeep);
        MaxBackupsToKeep = settings.MaxBackupsToKeep;

        db.SaveChanges();
        _setStatus("تم حفظ إعدادات النسخ الاحتياطي بنجاح.");
        LoadBackups();
    }

    private void CreateBackupNow()
    {
        try
        {
            var path = _backupService.CreateBackup(BackupFolderPath);
            _setStatus($"تم إنشاء نسخة احتياطية: {path}");
            AppDialog.ShowSuccess($"تم إنشاء نسخة احتياطية بنجاح:\n{path}");
            LoadBackups();
        }
        catch (Exception ex)
        {
            AppDialog.ShowError($"تعذر إنشاء النسخة الاحتياطية:\n{ex.Message}", "خطأ في النسخ الاحتياطي");
        }
    }

    private void SaveBackupToCustomPath()
    {
        var dlg = new SaveFileDialog
        {
            Title = "حفظ نسخة احتياطية في مسار محدد",
            FileName = $"BasmagyPro_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db",
            Filter = "SQLite Database (*.db)|*.db",
            DefaultExt = ".db",
            AddExtension = true
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            _backupService.CreateBackupToFile(dlg.FileName);
            _setStatus($"تم حفظ النسخة الاحتياطية في: {dlg.FileName}");
            AppDialog.ShowSuccess($"تم حفظ النسخة الاحتياطية بنجاح في:\n{dlg.FileName}");
            LoadBackups();
        }
        catch (Exception ex)
        {
            AppDialog.ShowError($"تعذر حفظ النسخة الاحتياطية في المسار المحدد:\n{ex.Message}", "خطأ في الحفظ");
        }
    }

    private void CleanCacheNow()
    {
        var result = _cacheService.CleanCache();
        UpdateCacheStatusText();
        double kb = result.FreedBytes / 1024.0;
        _setStatus($"تم تنظيف الكاش وضغط قاعدة البيانات ({result.DeletedFilesCount} ملف مؤقت، {kb:N1} KB).");
        AppDialog.ShowSuccess($"تم تنظيف الكاش وضغط قاعدة البيانات بنجاح.\nالملفات المؤقتة المحذوفة: {result.DeletedFilesCount}", "تنظيف الكاش");
    }

    private void RestoreSelectedBackup()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("استعادة النسخة الاحتياطية متاحة لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (SelectedBackup == null) return;

        if (!AppDialog.Confirm(
            $"سيتم استبدال قاعدة البيانات الحالية بالنسخة:\n{SelectedBackup.FileName}\n\nسيتم أخذ نسخة أمان تلقائية قبل الاستعادة. هل تريد المتابعة؟",
            "تأكيد الاستعادة الآمنة"))
            return;

        try
        {
            _backupService.RestoreBackup(SelectedBackup.FullPath);

            using (var db = _dbFactory.CreateDbContext())
            {
                // ترقية بنية الجداول في حال كانت النسخة المستعادة من إصدار أقدم
                App.EnsureSchemaUpToDate(db);
                db.AuditLogs.Add(new AuditLog
                {
                    Username = _auth.CurrentUsername,
                    Action = "استعادة نسخة احتياطية",
                    Details = SelectedBackup.FileName
                });
                db.SaveChanges();
            }

            _onDatabaseRestored?.Invoke();
            AppDialog.ShowSuccess("تمت استعادة قاعدة البيانات وتحديث جميع الشاشات بنجاح.");
            _setStatus($"تمت استعادة النسخة: {SelectedBackup.FileName}");
            LoadData();
        }
        catch (Exception ex)
        {
            AppDialog.ShowError($"تعذر استعادة النسخة الاحتياطية:\n{ex.Message}", "خطأ في الاستعادة");
        }
    }

    private void DeleteSelectedBackups()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف النسخ الاحتياطية متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var targets = AvailableBackups.Where(b => b.IsSelected).ToList();
        if (targets.Count == 0 && SelectedBackup != null)
            targets.Add(SelectedBackup);

        if (targets.Count == 0)
        {
            AppDialog.ShowInfo("يرجى تحديد نسخة احتياطية واحدة على الأقل للحذف.");
            return;
        }

        var msg = targets.Count == 1
            ? $"هل أنت متأكد من حذف النسخة الاحتياطية:\n{targets[0].FileName}؟\nلا يمكن التراجع عن الحذف."
            : $"هل أنت متأكد من حذف عدد ({targets.Count}) نسخ احتياطية محددة؟\nلا يمكن التراجع عن الحذف.";

        if (!AppDialog.Confirm(msg, "تأكيد الحذف", isDanger: true))
            return;

        int deleted = 0;
        foreach (var b in targets)
        {
            if (File.Exists(b.FullPath))
            {
                File.Delete(b.FullPath);
                deleted++;
            }
        }

        using (var db = _dbFactory.CreateDbContext())
        {
            db.AuditLogs.Add(new AuditLog
            {
                Username = _auth.CurrentUsername,
                Action = "حذف نسخ احتياطية",
                Details = $"تم حذف {deleted} نسخة احتياطية"
            });
            db.SaveChanges();
        }

        _setStatus($"تم حذف {deleted} نسخة احتياطية بنجاح.");
        LoadBackups();
        LoadAuditLogs();
    }

    private void DeleteOldestCount()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("حذف النسخ الاحتياطية متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (BackupsToDeleteCount <= 0)
        {
            AppDialog.ShowWarning("يرجى إدخال عدد صحيح أكبر من الصفر.");
            return;
        }
        if (AvailableBackups.Count == 0)
        {
            AppDialog.ShowInfo("لا توجد نسخ احتياطية متاحة للحذف.");
            return;
        }

        var targets = AvailableBackups
            .OrderBy(b => b.CreatedAt)
            .Take(BackupsToDeleteCount)
            .ToList();

        if (!AppDialog.Confirm(
            $"هل أنت متأكد من حذف أقدم ({targets.Count}) نسخ احتياطية من إجمالي ({AvailableBackups.Count})؟\nلا يمكن التراجع عن الحذف.",
            "تأكيد حذف النسخ الأقدم",
            isDanger: true))
            return;

        int deleted = 0;
        foreach (var b in targets)
        {
            if (File.Exists(b.FullPath))
            {
                File.Delete(b.FullPath);
                deleted++;
            }
        }

        using (var db = _dbFactory.CreateDbContext())
        {
            db.AuditLogs.Add(new AuditLog
            {
                Username = _auth.CurrentUsername,
                Action = "حذف أقدم النسخ الاحتياطية",
                Details = $"تم حذف أقدم {deleted} نسخ احتياطية"
            });
            db.SaveChanges();
        }

        _setStatus($"تم حذف أقدم {deleted} نسخ احتياطية بنجاح.");
        LoadBackups();
        LoadAuditLogs();
    }

    private void SaveUserChanges()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("تعديل المستخدمين متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }
        if (SelectedAppUser == null) return;

        var newName = EditUsername.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم المستخدم.");
            return;
        }

        AppUser? entity;
        using (var db = _dbFactory.CreateDbContext())
        {
            var duplicate = db.AppUsers.Any(u => u.Username.ToLower() == newName.ToLower() && u.Id != SelectedAppUser.Id);
            if (duplicate)
            {
                AppDialog.ShowWarning($"اسم المستخدم ({newName}) مستخدم بالفعل.", "تكرار");
                return;
            }

            entity = db.AppUsers.FirstOrDefault(u => u.Id == SelectedAppUser.Id);
            if (entity == null) return;

            if (entity.Role == UserRole.Admin && EditUserRole != UserRole.Admin)
            {
                int adminCount = db.AppUsers.Count(u => u.Role == UserRole.Admin);
                if (adminCount <= 1)
                {
                    AppDialog.ShowWarning("لا يمكن تغيير صلاحية المدير الوحيد في النظام.");
                    return;
                }
            }

            var oldName = entity.Username;
            entity.Username = newName;
            entity.Role = EditUserRole;
            bool passChanged = !string.IsNullOrWhiteSpace(EditNewPassword);
            if (passChanged)
                entity.PasswordHash = AuthService.HashPassword(EditNewPassword);

            db.AuditLogs.Add(new AuditLog
            {
                Username = _auth.CurrentUsername,
                Action = "تعديل بيانات مستخدم",
                Details = $"المستخدم: {oldName} -> {entity.Username} | الصلاحية: {entity.Role}" + (passChanged ? " | تم تغيير كلمة المرور" : "")
            });
            db.SaveChanges();
        }

        _auth.RefreshCurrentUser(entity);
        EditNewPassword = string.Empty;
        _setStatus($"تم تحديث بيانات المستخدم: {entity.Username}");
        LoadUsers();
        LoadAuditLogs();
    }

    private void AddNewUser()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("إضافة مستخدمين متاحة لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        var newName = EditUsername.Trim();
        if (string.IsNullOrWhiteSpace(newName) || string.IsNullOrWhiteSpace(EditNewPassword))
        {
            AppDialog.ShowWarning("يرجى إدخال اسم المستخدم وكلمة المرور الجديدة لإضافة مستخدم.");
            return;
        }

        using (var db = _dbFactory.CreateDbContext())
        {
            if (db.AppUsers.Any(u => u.Username.ToLower() == newName.ToLower()))
            {
                AppDialog.ShowWarning($"اسم المستخدم ({newName}) مسجل بالفعل.", "تكرار");
                return;
            }

            var user = new AppUser
            {
                Username = newName,
                PasswordHash = AuthService.HashPassword(EditNewPassword),
                Role = EditUserRole
            };
            db.AppUsers.Add(user);
            db.AuditLogs.Add(new AuditLog
            {
                Username = _auth.CurrentUsername,
                Action = "إضافة مستخدم جديد",
                Details = $"{user.Username} ({user.Role})"
            });
            db.SaveChanges();
        }

        EditNewPassword = string.Empty;
        _setStatus($"تم إضافة المستخدم الجديد: {newName}");
        LoadUsers();
        LoadAuditLogs();
    }

    private void FactoryReset()
    {
        if (!_auth.IsAdmin)
        {
            AppDialog.ShowWarning("ضبط المصنع متاح لمدير النظام فقط.", "صلاحية غير كافية");
            return;
        }

        if (!AppDialog.Confirm(
            "تحذير: سيؤدي ضبط المصنع إلى حذف جميع الموظفين وسجلات البصمة والحضور والإجازات وإرجاع الإعدادات والورديات والمستخدمين إلى الوضع الافتراضي.\n\nسيتم أخذ نسخة احتياطية أمان تلقائياً قبل التنفيذ. هل أنت متأكد؟",
            "تأكيد ضبط المصنع",
            isDanger: true))
            return;

        try
        {
            var folder = string.IsNullOrWhiteSpace(BackupFolderPath) ? AppPaths.BackupsFolder : BackupFolderPath;
            _backupService.CreateBackup(folder);
        }
        catch { }

        using (var db = _dbFactory.CreateDbContext())
        {
            db.DailyAttendances.RemoveRange(db.DailyAttendances);
            db.RawPunchLogs.RemoveRange(db.RawPunchLogs);
            db.LeaveRecords.RemoveRange(db.LeaveRecords);
            db.SalaryAdjustments.RemoveRange(db.SalaryAdjustments);
            db.OfficialHolidays.RemoveRange(db.OfficialHolidays);
            db.ImportBatches.RemoveRange(db.ImportBatches);
            db.Employees.RemoveRange(db.Employees);
            db.AuditLogs.RemoveRange(db.AuditLogs);
            db.Shifts.RemoveRange(db.Shifts);
            db.PayrollPolicies.RemoveRange(db.PayrollPolicies);
            db.CompanySettings.RemoveRange(db.CompanySettings);
            db.AppUsers.RemoveRange(db.AppUsers);
            db.SaveChanges();

            db.Shifts.Add(new Shift { Name = "الوردية الرئيسية (12 ظهراً - 10 مساءً)" });
            db.PayrollPolicies.Add(new PayrollPolicy { Name = "اللائحة الافتراضية" });
            db.CompanySettings.Add(new CompanySettings { CompanyName = "شركتي" });
            var adminUser = new AppUser
            {
                Username = "admin",
                PasswordHash = AuthService.HashPassword("admin123"),
                Role = UserRole.Admin
            };
            db.AppUsers.AddRange(
                adminUser,
                new AppUser
                {
                    Username = "user",
                    PasswordHash = AuthService.HashPassword("1234"),
                    Role = UserRole.User
                });
            db.SaveChanges();
        }

        _auth.Login("admin", "admin123");
        _onFactoryReset?.Invoke();
        LoadData();
        AppDialog.ShowSuccess("تم تنفيذ ضبط المصنع بنجاح وإعادة البيانات للوضع الافتراضي (حساب المدير: admin / admin123).", "تم ضبط المصنع");
        _setStatus("تم تنفيذ ضبط المصنع بنجاح.");
    }
}
