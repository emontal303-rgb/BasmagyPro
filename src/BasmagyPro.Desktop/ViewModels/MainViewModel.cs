using System.IO;
using System.Reflection;
using System.Windows.Input;
using System.Windows.Threading;
using BasmagyPro.Application.Services;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.Views;
using BasmagyPro.DeviceIntegration.Exporters;
using BasmagyPro.DeviceIntegration.Models;
using BasmagyPro.DeviceIntegration.Parsers;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Backup;
using BasmagyPro.Infrastructure.Export;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.Win32;

namespace BasmagyPro.Desktop.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly BasmagyDbContext _db;
    private readonly ZkAttLogParser _parser;
    private readonly ZkUserDatExporter _exporter;
    private readonly SqliteBackupService _backup;
    private readonly AuthService _auth;
    private readonly GitHubUpdateService _updateService = new();

    private readonly DashboardViewModel _dashboardVm;
    private readonly EmployeesViewModel _employeesVm;
    private readonly ShiftsAndPoliciesViewModel _shiftsVm;
    private readonly AttendanceViewModel _attendanceVm;
    private readonly PayrollViewModel _payrollVm;
    private readonly SettingsAndBackupViewModel _settingsVm;

    private ViewModelBase _currentView;
    public ViewModelBase CurrentView
    {
        get => _currentView;
        set => SetProperty(ref _currentView, value);
    }

    private string _activeSection = "Dashboard";
    public string ActiveSection
    {
        get => _activeSection;
        set => SetProperty(ref _activeSection, value);
    }

    private string _statusMessage = "مرحباً بك في Basmagy Pro — جاهز للعمل";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private double _uiScale = 1.0;
    public double UiScale
    {
        get => _uiScale;
        set => SetProperty(ref _uiScale, value);
    }

    public string CurrentUserText => $"{_auth.CurrentUsername} ({_auth.CurrentRoleDisplay})";
    public string AppVersionText
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? $"الإصدار {v.Major}.{v.Minor}.{v.Build}" : "الإصدار 1.0.0";
        }
    }

    public ICommand NavigateDashboardCommand { get; }
    public ICommand NavigateEmployeesCommand { get; }
    public ICommand NavigateShiftsCommand { get; }
    public ICommand NavigateAttendanceCommand { get; }
    public ICommand NavigatePayrollCommand { get; }
    public ICommand NavigateSettingsCommand { get; }
    public ICommand SwitchUserCommand { get; }

    private readonly DispatcherTimer _usbTimer;

    private bool _isUsbReady;
    public bool IsUsbReady
    {
        get => _isUsbReady;
        set
        {
            if (SetProperty(ref _isUsbReady, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public ICommand ImportUsbCommand { get; }
    public ICommand AutoImportUsbCommand { get; }
    public ICommand ExportUsersUsbCommand { get; }
    public ICommand BackupNowCommand { get; }

    public MainViewModel(
        BasmagyDbContext db,
        ZkAttLogParser parser,
        ZkUserDatExporter exporter,
        SqliteBackupService backup,
        AttendanceEngine attendanceEngine,
        PayrollEngine payrollEngine,
        ExcelReportService excelService,
        PdfReportService pdfService,
        CacheService cacheService,
        AuthService auth)
    {
        _db = db;
        _parser = parser;
        _exporter = exporter;
        _backup = backup;
        _auth = auth;

        _auth.AuthStateChanged += () => OnPropertyChanged(nameof(CurrentUserText));

        ImportUsbCommand = new RelayCommand(async _ => await ImportUsbAsync());
        AutoImportUsbCommand = new RelayCommand(async _ => await AutoImportUsbAsync(), _ => IsUsbReady);
        ExportUsersUsbCommand = new RelayCommand(async _ => await ExportUserDatAsync());
        BackupNowCommand = new RelayCommand(_ => CreateBackupNow());
        SwitchUserCommand = new RelayCommand(_ => OpenSwitchUserDialog());

        Action<string> setStatus = msg => StatusMessage = msg;

        NavigateDashboardCommand = new RelayCommand(_ => { CurrentView = _dashboardVm!; ActiveSection = "Dashboard"; _dashboardVm!.RefreshCounts(); });
        NavigateEmployeesCommand = new RelayCommand(_ => { CurrentView = _employeesVm!; ActiveSection = "Employees"; _employeesVm!.LoadData(); });
        NavigateShiftsCommand = new RelayCommand(_ => { CurrentView = _shiftsVm!; ActiveSection = "Shifts"; _shiftsVm!.LoadData(); });
        NavigateAttendanceCommand = new RelayCommand(_ => { CurrentView = _attendanceVm!; ActiveSection = "Attendance"; _attendanceVm!.EnsureLoaded(); });
        NavigatePayrollCommand = new RelayCommand(_ => { CurrentView = _payrollVm!; ActiveSection = "Payroll"; _payrollVm!.LoadData(); });
        NavigateSettingsCommand = new RelayCommand(_ => { CurrentView = _settingsVm!; ActiveSection = "Settings"; _settingsVm!.LoadData(); });

        _dashboardVm = new DashboardViewModel(_db, ImportUsbCommand, AutoImportUsbCommand, NavigateEmployeesCommand, NavigateAttendanceCommand, OpenEmployeeSettings);
        _employeesVm = new EmployeesViewModel(_db, setStatus, SyncAttendanceFromRawPunches);
        _shiftsVm = new ShiftsAndPoliciesViewModel(_db, _auth, setStatus);
        _attendanceVm = new AttendanceViewModel(_db, attendanceEngine, excelService, _auth, setStatus);
        _payrollVm = new PayrollViewModel(_db, payrollEngine, excelService, pdfService, _auth, setStatus);
        _settingsVm = new SettingsAndBackupViewModel(_db, _backup, cacheService, _auth, setStatus, OpenSwitchUserDialog, OnFactoryReset, scale => UiScale = scale);
        var savedScale = _db.CompanySettings.Select(s => s.UiScale).FirstOrDefault();
        if (savedScale >= 0.8 && savedScale <= 1.25)
            UiScale = savedScale;

        _currentView = _dashboardVm;

        _usbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _usbTimer.Tick += (_, _) => CheckUsbDrives();
        _usbTimer.Start();
        CheckUsbDrives();

        _ = CheckForUpdatesOnStartupAsync();
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            await Task.Delay(2500);
            var result = await _updateService.CheckForUpdatesAsync();
            if (!result.IsUpdateAvailable)
                return;

            await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                _settingsVm.ApplyUpdateCheckResult(result);
                StatusMessage = $"يتوفر تحديث جديد: v{result.LatestVersion}";

                if (AppDialog.Confirm(
                    $"يتوفر تحديث جديد للبرنامج على GitHub!\n\nالإصدار الحالي: {result.CurrentVersion}\nالإصدار الجديد: v{result.LatestVersion}\n\nهل تريد تحميل التحديث وتثبيته الآن؟",
                    "تحديث جديد متاح"))
                {
                    try
                    {
                        StatusMessage = $"جارٍ تحميل التحديث v{result.LatestVersion}...";
                        bool launched = await _updateService.DownloadAndInstallAsync(result);
                        if (launched)
                            System.Windows.Application.Current.Shutdown();
                    }
                    catch (Exception ex)
                    {
                        AppDialog.ShowError($"تعذر تحميل التحديث:\n{ex.Message}", "خطأ في التحديث");
                    }
                }
            });
        }
        catch { }
    }

    private void CheckUsbDrives()
    {
        try
        {
            var found = FindLatestUsbDatFiles().Count > 0;
            IsUsbReady = found;
            _dashboardVm.IsUsbReady = found;
        }
        catch
        {
            IsUsbReady = false;
            _dashboardVm.IsUsbReady = false;
        }
    }

    private static List<string> FindLatestUsbDatFiles()
    {
        var files = new List<string>();
        var removableDrives = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .ToList();

        foreach (var drive in removableDrives)
        {
            var root = drive.RootDirectory;
            var datFiles = root.GetFiles("*.dat", SearchOption.TopDirectoryOnly);
            if (datFiles.Length == 0) continue;

            var userDat = datFiles
                .Where(f => string.Equals(f.Name, "user.dat", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (userDat != null)
                files.Add(userDat.FullName);

            var latestAttLog = datFiles
                .Where(f => !string.Equals(f.Name, "user.dat", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (latestAttLog != null)
                files.Add(latestAttLog.FullName);
        }

        return files;
    }

    private void OpenEmployeeSettings(int employeeId)
    {
        _employeesVm.SelectEmployeeById(employeeId);
        CurrentView = _employeesVm;
        ActiveSection = "Employees";
    }

    private void OnFactoryReset()
    {
        _dashboardVm.ClearView();
        _employeesVm.LoadData();
        _shiftsVm.LoadData();
        _attendanceVm.MarkDirty();
        _attendanceVm.LoadData();
    }

    private void OpenSwitchUserDialog()
    {
        var login = new LoginWindow(_auth)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        if (login.ShowDialog() == true)
        {
            StatusMessage = $"تم تسجيل الدخول بحساب: {CurrentUserText}";
        }
    }

    private async Task AutoImportUsbAsync()
    {
        var files = FindLatestUsbDatFiles();
        if (files.Count == 0)
        {
            AppDialog.ShowWarning("لم يتم العثور على فلاشة متصلة تحتوي على ملفات بصمة (.dat).");
            CheckUsbDrives();
            return;
        }

        await ImportFilesAsync(files);
    }

    private async Task ImportUsbAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "اختر ملف البصمة (attlog.dat) أو ملف الموظفين (user.dat) من الفلاشة",
            Filter = "ملفات البصمة (*.dat)|*.dat|كل الملفات (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() != true) return;

        await ImportFilesAsync(dlg.FileNames);
    }

    private async Task ImportFilesAsync(IEnumerable<string> filePaths)
    {
        var defaultShift = _db.Shifts.First();
        var defaultPolicy = _db.PayrollPolicies.First();

        var userFiles = new List<string>();
        var attLogFiles = new List<string>();

        foreach (var file in filePaths)
        {
            var bytes = await File.ReadAllBytesAsync(file);
            if (ZkUserDatExporter.IsUserDatFormat(bytes))
                userFiles.Add(file);
            else
                attLogFiles.Add(file);
        }

        int usersAdded = 0, usersUpdated = 0;
        foreach (var uf in userFiles)
        {
            var zkUsers = await _exporter.ImportFromFileAsync(uf);
            foreach (var u in zkUsers)
            {
                if (u.DeviceUserId <= 0) continue;
                var name = string.IsNullOrWhiteSpace(u.Name) ? $"موظف {u.DeviceUserId}" : u.Name.Trim();
                var existing = _db.Employees.FirstOrDefault(e => e.DeviceUserId == u.DeviceUserId);
                if (existing == null)
                {
                    _db.Employees.Add(new Employee
                    {
                        DeviceUserId = u.DeviceUserId,
                        ArabicName = name,
                        EnglishDeviceName = name,
                        Department = "عام",
                        JobTitle = "موظف",
                        IsActive = true,
                        SalaryPeriod = SalaryPeriod.Monthly,
                        WorkingDaysPerPeriod = 26,
                        CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
                        ShiftId = defaultShift.Id,
                        PayrollPolicyId = defaultPolicy.Id
                    });
                    usersAdded++;
                }
                else
                {
                    bool changed = false;
                    if (existing.ArabicName.StartsWith("موظف "))
                    {
                        existing.ArabicName = name;
                        changed = true;
                    }
                    if (existing.EnglishDeviceName.StartsWith("Emp "))
                    {
                        existing.EnglishDeviceName = name;
                        changed = true;
                    }
                    if (changed) usersUpdated++;
                }
            }
        }
        if (userFiles.Count > 0)
            await _db.SaveChangesAsync();

        int inserted = 0, duplicates = 0, invalid = 0, autoRegistered = 0;
        DateTime? batchMin = null, batchMax = null;
        var batchDeviceUserIds = new HashSet<int>();

        if (attLogFiles.Count > 0)
        {
            var existingKeys = _db.RawPunchLogs
                .Select(p => new { p.DeviceUserId, p.Timestamp })
                .AsEnumerable()
                .Select(x => (x.DeviceUserId, x.Timestamp))
                .ToHashSet();

            var knownEmpIds = _db.Employees.Select(e => e.DeviceUserId).ToHashSet();

            foreach (var af in attLogFiles)
            {
                var (records, inv) = await _parser.ParseFileAsync(af);
                invalid += inv;
                int fileInserted = 0, fileDup = 0;

                foreach (var r in records)
                {
                    batchDeviceUserIds.Add(r.DeviceUserId);
                    if (batchMin == null || r.Timestamp < batchMin) batchMin = r.Timestamp;
                    if (batchMax == null || r.Timestamp > batchMax) batchMax = r.Timestamp;

                    if (!knownEmpIds.Contains(r.DeviceUserId))
                    {
                        _db.Employees.Add(new Employee
                        {
                            DeviceUserId = r.DeviceUserId,
                            ArabicName = $"موظف {r.DeviceUserId}",
                            EnglishDeviceName = $"Emp {r.DeviceUserId}",
                            Department = "عام",
                            JobTitle = "موظف",
                            IsActive = true,
                            SalaryPeriod = SalaryPeriod.Monthly,
                            WorkingDaysPerPeriod = 26,
                            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
                            ShiftId = defaultShift.Id,
                            PayrollPolicyId = defaultPolicy.Id
                        });
                        knownEmpIds.Add(r.DeviceUserId);
                        autoRegistered++;
                    }

                    if (existingKeys.Contains((r.DeviceUserId, r.Timestamp)))
                    {
                        duplicates++;
                        fileDup++;
                        continue;
                    }

                    _db.RawPunchLogs.Add(new RawPunchLog
                    {
                        DeviceUserId = r.DeviceUserId,
                        Timestamp = r.Timestamp,
                        VerifyMode = r.VerifyMode,
                        PunchState = r.PunchState,
                        WorkCode = r.WorkCode
                    });
                    existingKeys.Add((r.DeviceUserId, r.Timestamp));
                    inserted++;
                    fileInserted++;
                }

                _db.ImportBatches.Add(new ImportBatch
                {
                    SourceFileName = Path.GetFileName(af),
                    TotalRecords = records.Count,
                    InsertedRecords = fileInserted,
                    DuplicateRecords = fileDup
                });
            }

            await _db.SaveChangesAsync();

            if (batchMin.HasValue && batchMax.HasValue)
            {
                _attendanceVm.FromDate = batchMin.Value.Date;
                _attendanceVm.ToDate = batchMax.Value.Date;
                _attendanceVm.CalculateAttendance();

                _dashboardVm.ShowBatchAttendance(
                    DateOnly.FromDateTime(batchMin.Value),
                    DateOnly.FromDateTime(batchMax.Value),
                    batchDeviceUserIds);
            }
        }
        else if (userFiles.Count > 0)
        {
            SyncAttendanceFromRawPunches();
        }

        _dashboardVm.RefreshCounts();
        _employeesVm.LoadData();

        if (attLogFiles.Count > 0 && userFiles.Count > 0)
            StatusMessage = $"تم سحب الموظفين ({usersAdded} جديد، {usersUpdated} محدث) وسحب البصمات ({inserted} جديدة، {duplicates} مكررة).";
        else if (attLogFiles.Count > 0)
            StatusMessage = $"تم سحب ملف البصمة بنجاح: {inserted} حركة جديدة، {duplicates} مكررة، وتم تعريف {autoRegistered} موظف جديد.";
        else
            StatusMessage = $"تم سحب ملف الموظفين (user.dat): {usersAdded} موظف جديد، {usersUpdated} تم تحديث أسمائهم.";
    }

    private void SyncAttendanceFromRawPunches()
    {
        if (!_db.RawPunchLogs.Any() || !_db.Employees.Any(e => e.IsActive))
            return;

        var minD = _db.RawPunchLogs.Min(p => p.Timestamp).Date;
        var maxD = _db.RawPunchLogs.Max(p => p.Timestamp).Date;
        _attendanceVm.FromDate = minD;
        _attendanceVm.ToDate = maxD;
        _attendanceVm.CalculateAttendance();

        var ids = _db.Employees.Where(e => e.IsActive).Select(e => e.DeviceUserId).ToList();
        _dashboardVm.ShowBatchAttendance(DateOnly.FromDateTime(minD), DateOnly.FromDateTime(maxD), ids);
    }

    private async Task ExportUserDatAsync()
    {
        var dlg = new SaveFileDialog
        {
            Title = "حفظ ملف الموظفين للفلاشة",
            FileName = "user.dat",
            Filter = "ZKTeco User File (*.dat)|*.dat"
        };
        if (dlg.ShowDialog() != true) return;

        var zkUsers = _db.Employees
            .Where(e => e.IsActive)
            .Select(e => new ZkUserRecord(e.DeviceUserId, e.EnglishDeviceName, 0, "", 0))
            .ToList();

        await _exporter.ExportToFileAsync(dlg.FileName, zkUsers);
        StatusMessage = $"تم تصدير {zkUsers.Count} موظف إلى ملف user.dat بنجاح.";
    }

    private void CreateBackupNow()
    {
        var folder = _db.CompanySettings.FirstOrDefault()?.BackupFolderPath;
        var path = _backup.CreateBackup(folder);
        StatusMessage = $"تم إنشاء نسخة احتياطية بنجاح في: {path}";
    }
}
