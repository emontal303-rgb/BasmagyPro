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
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace BasmagyPro.Desktop.ViewModels;

public class MainViewModel : ViewModelBase, IDisposable
{
    private readonly IDbContextFactory<BasmagyDbContext> _dbFactory;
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

    private bool _isImporting;
    private int _isCheckingUsb;
    private bool _disposed;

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
        set
        {
            SetProperty(ref _statusMessage, value);
            if (!string.IsNullOrWhiteSpace(value))
                TriggerStatusHighlight();
        }
    }

    private bool _isStatusHighlighted;
    public bool IsStatusHighlighted
    {
        get => _isStatusHighlighted;
        set => SetProperty(ref _isStatusHighlighted, value);
    }

    private DispatcherTimer? _statusHighlightTimer;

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
    private readonly DispatcherTimer _dailyBackupTimer;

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
        IDbContextFactory<BasmagyDbContext> dbFactory,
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
        _dbFactory = dbFactory;
        _parser = parser;
        _exporter = exporter;
        _backup = backup;
        _auth = auth;

        _auth.AuthStateChanged += OnAuthStateChanged;

        ImportUsbCommand = new RelayCommand(_ => _ = RunSafeImportAsync(ImportUsbAsync), _ => !_isImporting);
        AutoImportUsbCommand = new RelayCommand(_ => _ = RunSafeImportAsync(AutoImportUsbAsync), _ => IsUsbReady && !_isImporting);
        ExportUsersUsbCommand = new RelayCommand(_ => _ = RunSafeImportAsync(ExportUserDatAsync), _ => !_isImporting);
        BackupNowCommand = new RelayCommand(_ => CreateBackupNow());
        SwitchUserCommand = new RelayCommand(_ => OpenSwitchUserDialog());

        Action<string> setStatus = msg => StatusMessage = msg;

        NavigateDashboardCommand = new RelayCommand(_ => { CurrentView = _dashboardVm!; ActiveSection = "Dashboard"; _dashboardVm!.RefreshCounts(); });
        NavigateEmployeesCommand = new RelayCommand(_ => { CurrentView = _employeesVm!; ActiveSection = "Employees"; _employeesVm!.LoadData(); });
        NavigateShiftsCommand = new RelayCommand(_ => { CurrentView = _shiftsVm!; ActiveSection = "Shifts"; _shiftsVm!.LoadData(); });
        NavigateAttendanceCommand = new RelayCommand(_ => { CurrentView = _attendanceVm!; ActiveSection = "Attendance"; _attendanceVm!.EnsureLoaded(); });
        NavigatePayrollCommand = new RelayCommand(_ => { CurrentView = _payrollVm!; ActiveSection = "Payroll"; _payrollVm!.LoadData(); });
        NavigateSettingsCommand = new RelayCommand(_ => { CurrentView = _settingsVm!; ActiveSection = "Settings"; _settingsVm!.LoadData(); });

        _dashboardVm = new DashboardViewModel(_dbFactory, ImportUsbCommand, AutoImportUsbCommand, NavigateEmployeesCommand, NavigateAttendanceCommand, OpenEmployeeSettings);
        _employeesVm = new EmployeesViewModel(_dbFactory, _auth, setStatus, SyncAttendanceFromRawPunches, OnEmployeeChanged);
        _shiftsVm = new ShiftsAndPoliciesViewModel(_dbFactory, _auth, setStatus, OnShiftChanged, OnPolicyChanged);
        _attendanceVm = new AttendanceViewModel(_dbFactory, attendanceEngine, excelService, pdfService, _auth, setStatus);
        _payrollVm = new PayrollViewModel(_dbFactory, payrollEngine, excelService, pdfService, _auth, setStatus, CalculateAttendanceForRange, () => _attendanceVm.LoadData());
        _settingsVm = new SettingsAndBackupViewModel(_dbFactory, _backup, cacheService, _auth, setStatus, OpenSwitchUserDialog, OnFactoryReset, OnDatabaseRestored, scale => UiScale = scale, () => _payrollVm.RefreshThursdayReminder());

        using (var db = _dbFactory.CreateDbContext())
        {
            var savedScale = db.CompanySettings.AsNoTracking().Select(s => s.UiScale).FirstOrDefault();
            if (savedScale >= 0.8 && savedScale <= 1.25)
                UiScale = savedScale;
        }

        _currentView = _dashboardVm;

        _usbTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _usbTimer.Tick += OnUsbTimerTick;
        _usbTimer.Start();
        _ = CheckUsbDrivesAsync();

        _statusHighlightTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _statusHighlightTimer.Tick += OnStatusHighlightTimerTick;

        // فحص كل ساعة لأخذ النسخة الاحتياطية اليومية تلقائياً إذا بقي البرنامج مفتوحاً عبر منتصف الليل
        _dailyBackupTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _dailyBackupTimer.Tick += OnDailyBackupTimerTick;
        _dailyBackupTimer.Start();

        _ = CheckForUpdatesOnStartupAsync();
    }

    private void OnAuthStateChanged() => OnPropertyChanged(nameof(CurrentUserText));

    private void OnUsbTimerTick(object? sender, EventArgs e) => _ = CheckUsbDrivesAsync();

    public (bool ShouldRemind, int PendingCount, DateOnly WeekFrom, DateOnly WeekTo) CheckPendingWeeklyPayroll()
    {
        using var db = _dbFactory.CreateDbContext();
        return PayrollViewModel.CheckPendingWeeklyPayroll(db);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _usbTimer.Stop();
        _usbTimer.Tick -= OnUsbTimerTick;
        _dailyBackupTimer.Stop();
        _dailyBackupTimer.Tick -= OnDailyBackupTimerTick;
        if (_statusHighlightTimer != null)
        {
            _statusHighlightTimer.Stop();
            _statusHighlightTimer.Tick -= OnStatusHighlightTimerTick;
        }
        _auth.AuthStateChanged -= OnAuthStateChanged;

        _employeesVm.Dispose();
        _shiftsVm.Dispose();
        _attendanceVm.Dispose();
        _payrollVm.Dispose();
        _settingsVm.Dispose();
    }

    private async Task RunSafeImportAsync(Func<Task> action)
    {
        if (_isImporting) return;
        _isImporting = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppDialog.ShowError($"حدث خطأ أثناء العملية:\n{ex.Message}");
        }
        finally
        {
            _isImporting = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            await Task.Delay(2500);
            if (_disposed) return;
            var result = await _updateService.CheckForUpdatesAsync();
            if (!result.IsUpdateAvailable || _disposed)
                return;

            var app = System.Windows.Application.Current;
            if (app == null) return;

            await app.Dispatcher.InvokeAsync(() =>
            {
                if (_disposed) return;
                _settingsVm.ApplyUpdateCheckResult(result);
                StatusMessage = $"يتوفر تحديث جديد للبرنامج: v{result.LatestVersion}";

                var dlg = new UpdateAvailableDialog(result, _updateService)
                {
                    Owner = app.MainWindow
                };
                dlg.ShowDialog();
            });
        }
        catch { }
    }

    private async Task CheckUsbDrivesAsync()
    {
        if (_disposed || Interlocked.CompareExchange(ref _isCheckingUsb, 1, 0) != 0)
            return;

        try
        {
            bool found = await Task.Run(() =>
            {
                try { return FindLatestUsbDatFiles().Count > 0; }
                catch { return false; }
            });

            if (_disposed) return;
            IsUsbReady = found;
            _dashboardVm.IsUsbReady = found;
        }
        catch
        {
            if (!_disposed)
            {
                IsUsbReady = false;
                _dashboardVm.IsUsbReady = false;
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isCheckingUsb, 0);
        }
    }

    private static List<string> FindLatestUsbDatFiles()
    {
        var userCandidates = new List<FileInfo>();
        var attLogCandidates = new List<FileInfo>();

        var removableDrives = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .ToList();

        foreach (var drive in removableDrives)
        {
            var root = drive.RootDirectory;
            var datFiles = root.GetFiles("*.dat", SearchOption.TopDirectoryOnly)
                .Where(IsNonEmptyDatFile)
                .ToArray();
            if (datFiles.Length == 0) continue;

            userCandidates.AddRange(datFiles.Where(f => string.Equals(f.Name, "user.dat", StringComparison.OrdinalIgnoreCase)));
            attLogCandidates.AddRange(datFiles.Where(f => !string.Equals(f.Name, "user.dat", StringComparison.OrdinalIgnoreCase)));
        }

        var files = new List<string>();
        var latestUser = userCandidates
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Length)
            .FirstOrDefault();
        if (latestUser != null)
            files.Add(latestUser.FullName);

        var latestAttLog = attLogCandidates
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Length)
            .FirstOrDefault();
        if (latestAttLog != null)
            files.Add(latestAttLog.FullName);

        return files;
    }

    private static bool IsNonEmptyDatFile(FileInfo file)
    {
        try
        {
            if (!file.Exists || file.Length <= 0)
                return false;

            // فحص الملفات الصغيرة للتأكد أنها ليست مجرد مسافات فارغة أو بايتات صفرية
            if (file.Length <= 4096)
            {
                var bytes = File.ReadAllBytes(file.FullName);
                return HasMeaningfulContent(bytes);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool HasMeaningfulContent(byte[] bytes)
    {
        if (bytes.Length == 0)
            return false;

        int start = 0;
        // تجاهل UTF-8 BOM إن وُجد
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            start = 3;

        for (int i = start; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            if (b != 0 && b != (byte)' ' && b != (byte)'\t' && b != (byte)'\r' && b != (byte)'\n')
                return true;
        }

        return false;
    }

    private void OpenEmployeeSettings(int employeeId)
    {
        _employeesVm.SelectEmployeeById(employeeId);
        CurrentView = _employeesVm;
        ActiveSection = "Employees";
    }

    private void CalculateAttendanceForRange(DateTime from, DateTime to)
    {
        _attendanceVm.FromDate = from;
        _attendanceVm.ToDate = to;
        _attendanceVm.CalculateAttendance();
    }

    private void OnShiftChanged(int shiftId)
    {
        int updated = _attendanceVm.RecalculateExistingRecords(shiftId: shiftId);
        _payrollVm.RefreshIfLoaded();
        _dashboardVm.RefreshCounts();
        if (updated > 0)
            StatusMessage = $"تم تحديث الوردية وإعادة حساب ({updated}) سجل حضور وتحديث الرواتب تلقائياً.";
    }

    private void OnPolicyChanged(int policyId)
    {
        int updated = _attendanceVm.RecalculateExistingRecords(policyId: policyId);
        _payrollVm.RefreshIfLoaded();
        _dashboardVm.RefreshCounts();
        if (updated > 0)
            StatusMessage = $"تم تحديث السياسة وإعادة حساب ({updated}) سجل حضور وتحديث الرواتب تلقائياً.";
    }

    private void OnEmployeeChanged(int employeeId)
    {
        int updated = _attendanceVm.RecalculateExistingRecords(employeeId: employeeId);
        _payrollVm.RefreshIfLoaded();
        _dashboardVm.RefreshCounts();
        if (updated > 0)
            StatusMessage = $"تم تحديث بيانات الموظف وإعادة حساب ({updated}) سجل حضور وتحديث الرواتب تلقائياً.";
    }

    private void OnFactoryReset()
    {
        _dashboardVm.ClearView();
        _payrollVm.ClearView();
        _employeesVm.LoadData();
        _shiftsVm.LoadData();
        _attendanceVm.MarkDirty();
        _attendanceVm.LoadData();
    }

    private void OnDatabaseRestored()
    {
        _dashboardVm.ClearView();
        _payrollVm.ClearView();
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
        var files = await Task.Run(FindLatestUsbDatFiles);
        if (files.Count == 0)
        {
            AppDialog.ShowWarning("لم يتم العثور على فلاشة متصلة تحتوي على ملفات بصمة (.dat).");
            _ = CheckUsbDrivesAsync();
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
        using var db = _dbFactory.CreateDbContext();
        var defaultShift = db.Shifts.AsNoTracking().FirstOrDefault();
        var defaultPolicy = db.PayrollPolicies.AsNoTracking().FirstOrDefault();
        if (defaultShift == null || defaultPolicy == null)
        {
            AppDialog.ShowWarning("يرجى تعريف وردية وسياسة راتب افتراضية أولاً قبل الاستيراد.");
            return;
        }

        var userFiles = new List<string>();
        var attLogFiles = new List<string>();
        int skippedEmpty = 0;

        foreach (var file in filePaths)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
                continue;

            var info = new FileInfo(file);
            if (info.Length <= 0)
            {
                skippedEmpty++;
                continue;
            }

            var bytes = await File.ReadAllBytesAsync(file);
            if (!HasMeaningfulContent(bytes))
            {
                skippedEmpty++;
                continue;
            }

            if (ZkUserDatExporter.IsUserDatFormat(bytes))
                userFiles.Add(file);
            else
                attLogFiles.Add(file);
        }

        if (userFiles.Count == 0 && attLogFiles.Count == 0)
        {
            StatusMessage = skippedEmpty > 0
                ? $"تم تجاهل ({skippedEmpty}) ملف فارغ (مساحته صفر أو بلا بيانات)."
                : "لم يتم العثور على ملفات صالحة للاستيراد.";
            return;
        }

        int usersAdded = 0, usersUpdated = 0;
        foreach (var uf in userFiles)
        {
            var zkUsers = await _exporter.ImportFromFileAsync(uf);
            foreach (var u in zkUsers)
            {
                if (u.DeviceUserId <= 0) continue;
                var name = string.IsNullOrWhiteSpace(u.Name) ? $"موظف {u.DeviceUserId}" : u.Name.Trim();
                var existing = db.Employees.FirstOrDefault(e => e.DeviceUserId == u.DeviceUserId);
                if (existing == null)
                {
                    db.Employees.Add(new Employee
                    {
                        DeviceUserId = u.DeviceUserId,
                        ArabicName = name,
                        EnglishDeviceName = name,
                        Department = "عام",
                        JobTitle = "موظف",
                        IsActive = true,
                        SalaryPeriod = defaultPolicy.SalaryPeriod,
                        WorkingDaysPerPeriod = Math.Max(1, defaultPolicy.WorkingDaysPerPeriod),
                        CalculationMethod = defaultPolicy.CalculationMethod,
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
            await db.SaveChangesAsync();

        int inserted = 0, duplicates = 0, invalid = 0, autoRegistered = 0;
        DateTime? batchMin = null, batchMax = null;
        DateTime? newMin = null, newMax = null;
        var newDeviceUserIds = new HashSet<int>();

        if (attLogFiles.Count > 0)
        {
            // قراءة الملفات أولاً لتحديد النطاق الزمني بدلاً من تحميل كامل تاريخ قاعدة البيانات إلى الذاكرة
            var parsedFiles = new List<(string FilePath, List<ZkPunchRecord> Records)>();
            foreach (var af in attLogFiles)
            {
                var (records, inv) = await _parser.ParseFileAsync(af);
                invalid += inv;
                parsedFiles.Add((af, records));
                foreach (var r in records)
                {
                    if (batchMin == null || r.Timestamp < batchMin) batchMin = r.Timestamp;
                    if (batchMax == null || r.Timestamp > batchMax) batchMax = r.Timestamp;
                }
            }

            HashSet<(int DeviceUserId, DateTime Timestamp)> existingKeys;
            if (batchMin.HasValue && batchMax.HasValue)
            {
                var minFilter = batchMin.Value;
                var maxFilter = batchMax.Value;
                existingKeys = db.RawPunchLogs
                    .AsNoTracking()
                    .Where(p => p.Timestamp >= minFilter && p.Timestamp <= maxFilter)
                    .Select(p => new { p.DeviceUserId, p.Timestamp })
                    .AsEnumerable()
                    .Select(x => (x.DeviceUserId, x.Timestamp))
                    .ToHashSet();
            }
            else
            {
                existingKeys = new HashSet<(int, DateTime)>();
            }

            var knownEmpIds = db.Employees.AsNoTracking().Select(e => e.DeviceUserId).ToHashSet();

            foreach (var (af, records) in parsedFiles)
            {
                int fileInserted = 0, fileDup = 0;

                foreach (var r in records)
                {

                    if (!knownEmpIds.Contains(r.DeviceUserId))
                    {
                        db.Employees.Add(new Employee
                        {
                            DeviceUserId = r.DeviceUserId,
                            ArabicName = $"موظف {r.DeviceUserId}",
                            EnglishDeviceName = $"Emp {r.DeviceUserId}",
                            Department = "عام",
                            JobTitle = "موظف",
                            IsActive = true,
                            SalaryPeriod = defaultPolicy.SalaryPeriod,
                            WorkingDaysPerPeriod = Math.Max(1, defaultPolicy.WorkingDaysPerPeriod),
                            CalculationMethod = defaultPolicy.CalculationMethod,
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

                    db.RawPunchLogs.Add(new RawPunchLog
                    {
                        DeviceUserId = r.DeviceUserId,
                        Timestamp = r.Timestamp,
                        VerifyMode = r.VerifyMode,
                        PunchState = r.PunchState,
                        WorkCode = r.WorkCode
                    });
                    existingKeys.Add((r.DeviceUserId, r.Timestamp));
                    if (newMin == null || r.Timestamp < newMin) newMin = r.Timestamp;
                    if (newMax == null || r.Timestamp > newMax) newMax = r.Timestamp;
                    newDeviceUserIds.Add(r.DeviceUserId);
                    inserted++;
                    fileInserted++;
                }

                db.ImportBatches.Add(new ImportBatch
                {
                    SourceFileName = Path.GetFileName(af),
                    TotalRecords = records.Count,
                    InsertedRecords = fileInserted,
                    DuplicateRecords = fileDup
                });
            }

            await db.SaveChangesAsync();

            if (inserted > 0 && newMin.HasValue && newMax.HasValue)
            {
                // حساب وتحديث الأيام التي دخلت فيها بصمات جديدة فقط (الفرق فقط) مع مراعاة بصمات ما بعد منتصف الليل
                var maxCutoff = db.Shifts.AsNoTracking().Select(s => s.DayCutoffTime).AsEnumerable().DefaultIfEmpty(new TimeSpan(6, 0, 0)).Max();
                var calcFrom = newMin.Value.TimeOfDay < maxCutoff
                    ? newMin.Value.Date.AddDays(-1)
                    : newMin.Value.Date;
                var calcTo = newMax.Value.Date;

                _attendanceVm.FromDate = calcFrom;
                _attendanceVm.ToDate = calcTo;
                _attendanceVm.CalculateAttendance();

                _dashboardVm.ShowBatchAttendance(
                    DateOnly.FromDateTime(calcFrom),
                    DateOnly.FromDateTime(calcTo),
                    newDeviceUserIds);

                _payrollVm.RefreshIfLoaded();
            }
            else if (usersAdded > 0)
            {
                SyncAttendanceFromRawPunches();
                _payrollVm.RefreshIfLoaded();
            }
        }
        else if (userFiles.Count > 0)
        {
            SyncAttendanceFromRawPunches();
            _payrollVm.RefreshIfLoaded();
        }

        _dashboardVm.RefreshCounts();
        _employeesVm.LoadData();

        string emptyNote = skippedEmpty > 0 ? $" (تم تجاهل {skippedEmpty} ملف فارغ)" : string.Empty;

        if (attLogFiles.Count > 0 && userFiles.Count > 0)
        {
            StatusMessage = inserted > 0
                ? $"تم سحب الموظفين ({usersAdded} جديد، {usersUpdated} محدث) وتخزين الفرق فقط ({inserted} حركة جديدة، {duplicates} مكررة){emptyNote}."
                : $"تم سحب الموظفين ({usersAdded} جديد، {usersUpdated} محدث) — جميع البصمات مسجلة مسبقاً (0 جديدة، {duplicates} مكررة){emptyNote}.";
        }
        else if (attLogFiles.Count > 0)
        {
            StatusMessage = inserted > 0
                ? $"تم سحب الفرق بنجاح وتحديث جدول الحضور: {inserted} حركة جديدة، {duplicates} مكررة، وتم تعريف {autoRegistered} موظف جديد{emptyNote}."
                : $"جميع البصمات في الملف مسجلة مسبقاً — لم يُضف أي تكرار (0 حركة جديدة، {duplicates} مكررة){emptyNote}.";
        }
        else
        {
            StatusMessage = $"تم سحب ملف الموظفين (user.dat): {usersAdded} موظف جديد، {usersUpdated} تم تحديث أسمائهم{emptyNote}.";
        }
    }

    private void SyncAttendanceFromRawPunches()
    {
        using var db = _dbFactory.CreateDbContext();
        if (!db.RawPunchLogs.AsNoTracking().Any() || !db.Employees.AsNoTracking().Any(e => e.IsActive))
            return;

        var minTs = db.RawPunchLogs.AsNoTracking().Min(p => p.Timestamp);
        var maxTs = db.RawPunchLogs.AsNoTracking().Max(p => p.Timestamp);
        var maxCutoff = db.Shifts.AsNoTracking().Select(s => s.DayCutoffTime).AsEnumerable().DefaultIfEmpty(new TimeSpan(6, 0, 0)).Max();
        var minD = minTs.TimeOfDay < maxCutoff ? minTs.Date.AddDays(-1) : minTs.Date;
        var maxD = maxTs.Date;

        _attendanceVm.FromDate = minD;
        _attendanceVm.ToDate = maxD;
        _attendanceVm.CalculateAttendance();

        var ids = db.Employees.AsNoTracking().Where(e => e.IsActive).Select(e => e.DeviceUserId).ToList();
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

        List<ZkUserRecord> zkUsers;
        using (var db = _dbFactory.CreateDbContext())
        {
            zkUsers = db.Employees
                .AsNoTracking()
                .Where(e => e.IsActive)
                .Select(e => new ZkUserRecord(e.DeviceUserId, e.EnglishDeviceName, 0, "", 0))
                .ToList();
        }

        await _exporter.ExportToFileAsync(dlg.FileName, zkUsers);
        StatusMessage = $"تم تصدير {zkUsers.Count} موظف إلى ملف user.dat بنجاح.";
    }

    private void OnDailyBackupTimerTick(object? sender, EventArgs e)
    {
        try
        {
            using var db = _dbFactory.CreateDbContext();
            var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
            var folder = string.IsNullOrWhiteSpace(settings?.BackupFolderPath) ? AppPaths.BackupsFolder : settings.BackupFolderPath;
            int maxKeep = Math.Max(1, settings?.MaxBackupsToKeep ?? 10);
            var created = _backup.EnsureDailyBackup(folder, maxKeep);
            if (created != null)
                StatusMessage = $"تم أخذ النسخة الاحتياطية اليومية تلقائياً.";
        }
        catch { }
    }

    private void TriggerStatusHighlight()
    {
        IsStatusHighlighted = false;
        IsStatusHighlighted = true;
        if (_statusHighlightTimer != null)
        {
            _statusHighlightTimer.Stop();
            _statusHighlightTimer.Start();
        }
    }

    private void OnStatusHighlightTimerTick(object? sender, EventArgs e)
    {
        _statusHighlightTimer?.Stop();
        IsStatusHighlighted = false;
    }

    private void CreateBackupNow()
    {
        using var db = _dbFactory.CreateDbContext();
        var folder = db.CompanySettings.AsNoTracking().FirstOrDefault()?.BackupFolderPath;
        var path = _backup.CreateBackup(folder);
        StatusMessage = $"تم إنشاء نسخة احتياطية بنجاح في: {path}";
    }
}
