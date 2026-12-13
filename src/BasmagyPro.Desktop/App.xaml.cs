using System.IO;
using System.Windows;
using BasmagyPro.Application.Services;
using BasmagyPro.Desktop.Services;
using BasmagyPro.Desktop.ViewModels;
using BasmagyPro.Desktop.Views;
using BasmagyPro.DeviceIntegration.Exporters;
using BasmagyPro.DeviceIntegration.Parsers;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using BasmagyPro.Infrastructure.Backup;
using BasmagyPro.Infrastructure.Export;
using BasmagyPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BasmagyPro.Desktop;

public partial class App : System.Windows.Application
{
    public IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        GitHubUpdateService.CleanupLegacyDesktopDuplicates();

        DispatcherUnhandledException += (_, args) =>
        {
            AppDialog.ShowError($"حدث خطأ غير متوقع:\n{args.Exception.Message}");
            args.Handled = true;
        };
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        AppPaths.EnsureDirectoriesExist();

        var services = new ServiceCollection();
        services.AddDbContextFactory<BasmagyDbContext>(opt =>
            opt.UseSqlite($"Data Source={AppPaths.DatabasePath}"));

        services.AddSingleton<ZkAttLogParser>();
        services.AddSingleton<ZkUserDatExporter>();
        services.AddSingleton<AttendanceEngine>();
        services.AddSingleton<PayrollEngine>();
        services.AddSingleton<SqliteBackupService>();
        services.AddSingleton<CacheService>();
        services.AddSingleton<ExcelReportService>();
        services.AddSingleton<PdfReportService>();
        services.AddSingleton<AuthService>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<MainWindow>();

        Services = services.BuildServiceProvider();

        var dbFactory = Services.GetRequiredService<IDbContextFactory<BasmagyDbContext>>();
        using (var db = dbFactory.CreateDbContext())
        {
            db.Database.EnsureCreated();
            EnsureSchemaUpToDate(db);
            SeedDefaults(db);
        }

        // تنظيف الكاش تلقائياً مرة واحدة يومياً + أخذ نسخة احتياطية يومية تلقائية
        Services.GetRequiredService<CacheService>().RunDailyCleanupIfNeeded();
        try
        {
            using var db = dbFactory.CreateDbContext();
            var settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
            var folder = string.IsNullOrWhiteSpace(settings?.BackupFolderPath) ? AppPaths.BackupsFolder : settings.BackupFolderPath;
            int maxKeep = Math.Max(1, settings?.MaxBackupsToKeep ?? 10);
            Services.GetRequiredService<SqliteBackupService>().EnsureDailyBackup(folder, maxKeep);
        }
        catch { }

        var licenseService = new LicenseService();
        var licenseStatus = licenseService.GetLicenseStatus();
        if (!licenseStatus.IsAppAllowed)
        {
            var activationDlg = new LicenseActivationDialog(licenseService, licenseStatus);
            if (activationDlg.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
        }

        var auth = Services.GetRequiredService<AuthService>();
        var login = new LoginWindow(auth);
        if (login.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        var mainWindow = Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (Services != null)
            {
                var dbFactory = Services.GetRequiredService<IDbContextFactory<BasmagyDbContext>>();
                CompanySettings? settings;
                using (var db = dbFactory.CreateDbContext())
                {
                    settings = db.CompanySettings.AsNoTracking().FirstOrDefault();
                }

                if (settings is { AutoBackupOnExit: true })
                {
                    var backupService = Services.GetRequiredService<SqliteBackupService>();
                    var folder = string.IsNullOrWhiteSpace(settings.BackupFolderPath)
                        ? AppPaths.BackupsFolder
                        : settings.BackupFolderPath;
                    backupService.CreateBackup(folder);
                    SqliteBackupService.PruneOldBackups(folder, settings.MaxBackupsToKeep);
                }
            }
        }
        catch
        {
            // تجاهل أخطاء النسخ الاحتياطي عند الإغلاق حتى لا تمنع إغلاق التطبيق
        }
        finally
        {
            (Services as IDisposable)?.Dispose();
        }

        base.OnExit(e);
    }

    public static void EnsureSchemaUpToDate(BasmagyDbContext db)
    {
        db.Database.ExecuteSqlRaw(@"
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA temp_store=MEMORY;
            PRAGMA cache_size=-20000;
            CREATE INDEX IF NOT EXISTS IX_RawPunchLogs_Timestamp ON RawPunchLogs(Timestamp);
            CREATE INDEX IF NOT EXISTS IX_DailyAttendances_WorkDate ON DailyAttendances(WorkDate);
            CREATE TABLE IF NOT EXISTS OfficialHolidays (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Date TEXT NOT NULL UNIQUE,
                Name TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS SalaryAdjustments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                EmployeeId INTEGER NOT NULL,
                Date TEXT NOT NULL,
                Type INTEGER NOT NULL,
                Amount TEXT NOT NULL,
                Notes TEXT NOT NULL
            );");

        TryAddColumn(db, "Shifts", "EarlyLeaveGracePeriodMinutes", "INTEGER NOT NULL DEFAULT 0");
        TryAddColumn(db, "PayrollPolicies", "SalaryPeriod", "INTEGER NOT NULL DEFAULT 2");
        TryAddColumn(db, "PayrollPolicies", "CalculationMethod", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "PayrollPolicies", "WorkingDaysPerPeriod", "INTEGER NOT NULL DEFAULT 26");
        TryAddColumn(db, "PayrollPolicies", "LateSlabsJson", "TEXT NULL");
        TryAddColumn(db, "PayrollPolicies", "EarlyLeaveDeductionMode", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "PayrollPolicies", "EarlyLeaveSlabsJson", "TEXT NULL");
        TryAddColumn(db, "PayrollPolicies", "OvertimeUnit", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "Employees", "SalaryPeriod", "INTEGER NOT NULL DEFAULT 2");
        TryAddColumn(db, "Employees", "CalculationMethod", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "Employees", "WorkingDaysPerPeriod", "INTEGER NOT NULL DEFAULT 26");
        TryAddColumn(db, "CompanySettings", "UiScale", "REAL NOT NULL DEFAULT 1.0");
        TryAddColumn(db, "CompanySettings", "EnableWeeklyPayrollReminder", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "SalaryAdjustments", "RepaymentMode", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "SalaryAdjustments", "InstallmentPeriod", "INTEGER NOT NULL DEFAULT 2");
        TryAddColumn(db, "SalaryAdjustments", "InstallmentsCount", "INTEGER NOT NULL DEFAULT 1");
        TryAddColumn(db, "SalaryAdjustments", "PaidAmount", "TEXT NOT NULL DEFAULT '0'");
        TryAddColumn(db, "SalaryAdjustments", "IsSettled", "INTEGER NOT NULL DEFAULT 0");

        db.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS PayrollArchiveBatches (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                PeriodTitle TEXT NOT NULL,
                FromDate TEXT NOT NULL,
                ToDate TEXT NOT NULL,
                SalaryPeriodFilter INTEGER NULL,
                ClosedAt TEXT NOT NULL,
                ClosedBy TEXT NOT NULL,
                EmployeesCount INTEGER NOT NULL,
                TotalNetPayroll TEXT NOT NULL,
                TotalDeductions TEXT NOT NULL,
                TotalOvertime TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS PayrollArchiveItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BatchId INTEGER NOT NULL,
                EmployeeId INTEGER NOT NULL,
                DeviceUserId INTEGER NOT NULL,
                ArabicName TEXT NOT NULL,
                Department TEXT NOT NULL,
                BaseSalary TEXT NOT NULL,
                PresentDays INTEGER NOT NULL,
                AbsentDays INTEGER NOT NULL,
                LeaveDays INTEGER NOT NULL,
                MissingPunchDays INTEGER NOT NULL,
                TotalWorkedMinutes INTEGER NOT NULL,
                TotalLateMinutes INTEGER NOT NULL,
                TotalEarlyLeaveMinutes INTEGER NOT NULL,
                TotalOvertimeMinutes INTEGER NOT NULL,
                OvertimeAmount TEXT NOT NULL,
                BonusAmount TEXT NOT NULL,
                AdvancesAmount TEXT NOT NULL,
                PenaltiesAmount TEXT NOT NULL,
                AdjustmentsDeduction TEXT NOT NULL,
                TotalDeductions TEXT NOT NULL,
                NetSalary TEXT NOT NULL,
                FOREIGN KEY(BatchId) REFERENCES PayrollArchiveBatches(Id) ON DELETE CASCADE
            );
        ");
    }

    private static void TryAddColumn(BasmagyDbContext db, string table, string column, string definition)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) conn.Open();
        try
        {
            using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = $"PRAGMA table_info({table});";
            using var reader = checkCmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
                    return;
            }
        }
        finally
        {
            if (shouldClose) conn.Close();
        }

        db.Database.ExecuteSqlRaw($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
    }

    private static void SeedDefaults(BasmagyDbContext db)
    {
        if (!db.Shifts.Any())
        {
            db.Shifts.Add(new Shift { Name = "الوردية الرئيسية (12 ظهراً - 10 مساءً)" });
            db.SaveChanges();
        }
        if (!db.PayrollPolicies.Any())
        {
            db.PayrollPolicies.Add(new PayrollPolicy { Name = "اللائحة الافتراضية" });
            db.SaveChanges();
        }
        if (!db.CompanySettings.Any())
        {
            db.CompanySettings.Add(new CompanySettings { CompanyName = "شركتي" });
            db.SaveChanges();
        }
        if (!db.AppUsers.Any())
        {
            db.AppUsers.AddRange(
                new AppUser
                {
                    Username = "admin",
                    PasswordHash = AuthService.HashPassword("admin123"),
                    Role = UserRole.Admin
                },
                new AppUser
                {
                    Username = "user",
                    PasswordHash = AuthService.HashPassword("1234"),
                    Role = UserRole.User
                });
            db.SaveChanges();
        }
    }
}
