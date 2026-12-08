using Microsoft.Data.Sqlite;
using BasmagyPro.Infrastructure.Persistence;

namespace BasmagyPro.Infrastructure.Backup;

public class SqliteBackupService
{
    public string CreateBackup(string? targetFolder = null)
    {
        var folder = string.IsNullOrWhiteSpace(targetFolder) ? AppPaths.BackupsFolder : targetFolder;
        Directory.CreateDirectory(folder);

        string fileName = $"BasmagyPro_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.db";
        string destPath = Path.Combine(folder, fileName);
        return CreateBackupToFile(destPath);
    }

    public string CreateBackupToFile(string destFilePath)
    {
        if (string.IsNullOrWhiteSpace(destFilePath))
            throw new ArgumentException("مسار ملف النسخة الاحتياطية غير صالح.", nameof(destFilePath));

        var folder = Path.GetDirectoryName(destFilePath);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        using (var source = new SqliteConnection($"Data Source={AppPaths.DatabasePath}"))
        using (var destination = new SqliteConnection($"Data Source={destFilePath}"))
        {
            source.Open();
            destination.Open();
            source.BackupDatabase(destination);
            SqliteConnection.ClearPool(destination);
            SqliteConnection.ClearPool(source);
        }

        return destFilePath;
    }

    public void RestoreBackup(string backupFilePath)
    {
        if (!File.Exists(backupFilePath))
            throw new FileNotFoundException("ملف النسخة الاحتياطية غير موجود.", backupFilePath);

        // أخذ نسخة أمان قبل الاستعادة
        if (File.Exists(AppPaths.DatabasePath))
            CreateBackup(Path.Combine(AppPaths.BackupsFolder, "PreRestore"));

        SqliteConnection.ClearAllPools();

        // إزالة ملفات WAL/SHM القديمة حتى لا تُطبّق على النسخة المستعادة
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var sidecar = AppPaths.DatabasePath + suffix;
            if (File.Exists(sidecar))
                File.Delete(sidecar);
        }

        File.Copy(backupFilePath, AppPaths.DatabasePath, overwrite: true);
    }
}
