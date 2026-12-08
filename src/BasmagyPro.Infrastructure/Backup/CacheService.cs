using BasmagyPro.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace BasmagyPro.Infrastructure.Backup;

public class CacheCleanupResult
{
    public int DeletedFilesCount { get; set; }
    public long FreedBytes { get; set; }
    public DateTime CleanedAt { get; set; } = DateTime.Now;
}

public class CacheService
{
    private static string LastCleanupMarkerPath => Path.Combine(AppPaths.RootFolder, "last_cache_cleanup.txt");
    private static string CacheFolder => Path.Combine(AppPaths.RootFolder, "Cache");

    public DateTime? GetLastCleanupDate()
    {
        if (!File.Exists(LastCleanupMarkerPath))
            return null;
        var text = File.ReadAllText(LastCleanupMarkerPath).Trim();
        return DateTime.TryParse(text, out var dt) ? dt : null;
    }

    public CacheCleanupResult? RunDailyCleanupIfNeeded()
    {
        var last = GetLastCleanupDate();
        if (last.HasValue && last.Value.Date >= DateTime.Today)
            return null;

        return CleanCache();
    }

    public CacheCleanupResult CleanCache()
    {
        int deleted = 0;
        long freed = 0;

        Directory.CreateDirectory(CacheFolder);
        foreach (var dir in new[] { CacheFolder, AppPaths.LogsFolder })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories))
            {
                try
                {
                    long len = file.Length;
                    file.Delete();
                    deleted++;
                    freed += len;
                }
                catch { }
            }
        }

        // تنظيف وضغط قاعدة البيانات وتفريغ الاتصالات المؤقتة
        try
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(AppPaths.DatabasePath))
            {
                using var conn = new SqliteConnection($"Data Source={AppPaths.DatabasePath}");
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "VACUUM;";
                cmd.ExecuteNonQuery();
            }
        }
        catch { }

        GC.Collect();
        GC.WaitForPendingFinalizers();

        File.WriteAllText(LastCleanupMarkerPath, DateTime.Now.ToString("O"));
        return new CacheCleanupResult
        {
            DeletedFilesCount = deleted,
            FreedBytes = freed,
            CleanedAt = DateTime.Now
        };
    }
}
