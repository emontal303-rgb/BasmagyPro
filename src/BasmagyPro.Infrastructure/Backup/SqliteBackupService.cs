using System.Text;
using Microsoft.Data.Sqlite;
using BasmagyPro.Infrastructure.Persistence;

namespace BasmagyPro.Infrastructure.Backup;

public class SqliteBackupService
{
    private static readonly byte[] SqliteHeaderMagic = Encoding.ASCII.GetBytes("SQLite format 3\0");

    public string CreateBackup(string? targetFolder = null)
    {
        var folder = string.IsNullOrWhiteSpace(targetFolder) ? AppPaths.BackupsFolder : targetFolder;
        Directory.CreateDirectory(folder);

        string fileName = $"BasmagyPro_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db";
        string destPath = Path.Combine(folder, fileName);
        return CreateBackupToFile(destPath);
    }

    public string? EnsureDailyBackup(string? targetFolder = null, int maxBackupsToKeep = 10)
    {
        var folder = string.IsNullOrWhiteSpace(targetFolder) ? AppPaths.BackupsFolder : targetFolder;
        Directory.CreateDirectory(folder);

        string todayPattern = $"BasmagyPro_*_{DateTime.Today:yyyyMMdd}_*.db";
        if (Directory.GetFiles(folder, todayPattern).Length > 0)
            return null;

        var created = CreateBackup(folder);
        PruneOldBackups(folder, maxBackupsToKeep);
        return created;
    }

    public static void PruneOldBackups(string? targetFolder, int maxBackupsToKeep)
    {
        var folder = string.IsNullOrWhiteSpace(targetFolder) ? AppPaths.BackupsFolder : targetFolder;
        if (!Directory.Exists(folder)) return;

        int maxKeep = Math.Max(1, maxBackupsToKeep);
        var oldFiles = new DirectoryInfo(folder)
            .GetFiles("BasmagyPro_Backup_*.db")
            .OrderByDescending(f => f.CreationTime)
            .Skip(maxKeep);
        foreach (var f in oldFiles)
        {
            try { f.Delete(); } catch { }
        }
    }

    public string CreateBackupToFile(string destFilePath, string? sourceDbPath = null)
    {
        if (string.IsNullOrWhiteSpace(destFilePath))
            throw new ArgumentException("مسار ملف النسخة الاحتياطية غير صالح.", nameof(destFilePath));

        var sourcePath = string.IsNullOrWhiteSpace(sourceDbPath) ? AppPaths.DatabasePath : sourceDbPath;

        var folder = Path.GetDirectoryName(destFilePath);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        // حذف أي ملف هدف قديم أو ملفات جانبية لضمان نسخة مستقلة كاملة في ملف واحد
        SqliteConnection.ClearAllPools();
        DeleteIfExists(destFilePath);
        DeleteIfExists(destFilePath + "-wal");
        DeleteIfExists(destFilePath + "-shm");

        using (var source = new SqliteConnection($"Data Source={sourcePath}"))
        using (var destination = new SqliteConnection($"Data Source={destFilePath}"))
        {
            source.Open();
            using (var cmd = source.CreateCommand())
            {
                cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                cmd.ExecuteNonQuery();
            }

            destination.Open();
            source.BackupDatabase(destination);
            SqliteConnection.ClearPool(destination);
            SqliteConnection.ClearPool(source);
        }

        DeleteIfExists(destFilePath + "-wal");
        DeleteIfExists(destFilePath + "-shm");

        return destFilePath;
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    public void RestoreBackup(string backupFilePath)
    {
        if (!File.Exists(backupFilePath))
            throw new FileNotFoundException("ملف النسخة الاحتياطية غير موجود.", backupFilePath);

        if (!IsValidSqliteFile(backupFilePath))
            throw new InvalidDataException("الملف المحدد ليس قاعدة بيانات SQLite صالحة.");

        // أخذ نسخة أمان قبل الاستعادة
        if (File.Exists(AppPaths.DatabasePath))
            CreateBackup(Path.Combine(AppPaths.BackupsFolder, "PreRestore"));

        // تحرير جميع الاتصالات المفتوحة قبل استبدال ملف القاعدة
        SqliteConnection.ClearAllPools();
        GC.Collect();
        GC.WaitForPendingFinalizers();

        // إزالة ملفات WAL/SHM القديمة حتى لا تُطبّق على النسخة المستعادة
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var sidecar = AppPaths.DatabasePath + suffix;
            if (File.Exists(sidecar))
                File.Delete(sidecar);
        }

        File.Copy(backupFilePath, AppPaths.DatabasePath, overwrite: true);
    }

    private static bool IsValidSqliteFile(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < SqliteHeaderMagic.Length)
                return false;
            var header = new byte[SqliteHeaderMagic.Length];
            int read = fs.Read(header, 0, header.Length);
            return read == SqliteHeaderMagic.Length && header.SequenceEqual(SqliteHeaderMagic);
        }
        catch
        {
            return false;
        }
    }
}
