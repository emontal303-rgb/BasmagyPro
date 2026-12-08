using BasmagyPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BasmagyPro.Infrastructure.Persistence;

public class BasmagyDbContext : DbContext
{
    public BasmagyDbContext(DbContextOptions<BasmagyDbContext> options) : base(options) { }

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<PayrollPolicy> PayrollPolicies => Set<PayrollPolicy>();
    public DbSet<RawPunchLog> RawPunchLogs => Set<RawPunchLog>();
    public DbSet<DailyAttendance> DailyAttendances => Set<DailyAttendance>();
    public DbSet<LeaveRecord> LeaveRecords => Set<LeaveRecord>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<OfficialHoliday> OfficialHolidays => Set<OfficialHoliday>();
    public DbSet<SalaryAdjustment> SalaryAdjustments => Set<SalaryAdjustment>();
    public DbSet<PayrollArchiveBatch> PayrollArchiveBatches => Set<PayrollArchiveBatch>();
    public DbSet<PayrollArchiveItem> PayrollArchiveItems => Set<PayrollArchiveItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // منع تكرار كود الموظف على جهاز البصمة
        modelBuilder.Entity<Employee>()
            .HasIndex(e => e.DeviceUserId)
            .IsUnique();

        // منع تكرار نفس البصمة عند إعادة استيراد الفلاشة
        modelBuilder.Entity<RawPunchLog>()
            .HasIndex(p => new { p.DeviceUserId, p.Timestamp })
            .IsUnique();

        modelBuilder.Entity<RawPunchLog>()
            .HasIndex(p => p.Timestamp);

        modelBuilder.Entity<DailyAttendance>()
            .HasIndex(a => new { a.EmployeeId, a.WorkDate })
            .IsUnique();

        modelBuilder.Entity<DailyAttendance>()
            .HasIndex(a => a.WorkDate);

        modelBuilder.Entity<OfficialHoliday>()
            .HasIndex(h => h.Date)
            .IsUnique();

        modelBuilder.Entity<PayrollArchiveBatch>()
            .HasMany(b => b.Items)
            .WithOne(i => i.Batch)
            .HasForeignKey(i => i.BatchId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
