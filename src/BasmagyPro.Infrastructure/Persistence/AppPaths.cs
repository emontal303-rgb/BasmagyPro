namespace BasmagyPro.Infrastructure.Persistence;

public static class AppPaths
{
    private static string LegacyRootFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BasmagyPro");

    // مسار مستقل تماماً عن مجلد تثبيت Velopack (%LocalAppData%\BasmagyPro) حتى لا تُمس البيانات عند أي تحديث أو إصلاح
    public static string RootFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BasmagyProData");

    public static string DatabaseFolder => Path.Combine(RootFolder, "Database");
    public static string DatabasePath => Path.Combine(DatabaseFolder, "BasmagyPro.db");
    public static string BackupsFolder => Path.Combine(RootFolder, "Backups");
    public static string ImportedFilesFolder => Path.Combine(RootFolder, "ImportedFiles");
    public static string ExportedFilesFolder => Path.Combine(RootFolder, "ExportedFiles");
    public static string ReportsFolder => Path.Combine(RootFolder, "Reports");
    public static string LogsFolder => Path.Combine(RootFolder, "Logs");

    public static void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(DatabaseFolder);
        Directory.CreateDirectory(BackupsFolder);
        Directory.CreateDirectory(ImportedFilesFolder);
        Directory.CreateDirectory(ExportedFilesFolder);
        Directory.CreateDirectory(ReportsFolder);
        Directory.CreateDirectory(LogsFolder);

        MigrateLegacyDataIfNeeded();
    }

    private static void MigrateLegacyDataIfNeeded()
    {
        try
        {
            if (!Directory.Exists(LegacyRootFolder))
                return;

            // نقل قاعدة البيانات القديمة إذا لم تكن موجودة في المسار الجديد بعد
            var legacyDb = Path.Combine(LegacyRootFolder, "Database", "BasmagyPro.db");
            if (File.Exists(legacyDb) && !File.Exists(DatabasePath))
            {
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                {
                    var src = legacyDb + suffix;
                    var dst = DatabasePath + suffix;
                    if (File.Exists(src))
                        File.Copy(src, dst, overwrite: true);
                }
            }

            // نقل المجلدات والملفات المساعدة (النسخ الاحتياطية، التقارير، إلخ) دون استبدال الموجود
            foreach (var sub in new[] { "Backups", "ImportedFiles", "ExportedFiles", "Reports", "Logs" })
            {
                var srcDir = Path.Combine(LegacyRootFolder, sub);
                var dstDir = Path.Combine(RootFolder, sub);
                if (Directory.Exists(srcDir))
                    CopyMissingFilesRecursive(srcDir, dstDir);
            }

            foreach (var fileName in new[] { "license.dat", "login_prefs.dat" })
            {
                var srcFile = Path.Combine(LegacyRootFolder, fileName);
                var dstFile = Path.Combine(RootFolder, fileName);
                if (File.Exists(srcFile) && !File.Exists(dstFile))
                    File.Copy(srcFile, dstFile, overwrite: false);
            }
        }
        catch
        {
            // لا نوقف تشغيل التطبيق إذا تعذر نقل ملف مؤقت
        }
    }

    private static void CopyMissingFilesRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            if (!File.Exists(destFile))
                File.Copy(file, destFile, overwrite: false);
        }
        foreach (var subDir in Directory.GetDirectories(sourceDir))
        {
            CopyMissingFilesRecursive(subDir, Path.Combine(destDir, Path.GetFileName(subDir)));
        }
    }
}
