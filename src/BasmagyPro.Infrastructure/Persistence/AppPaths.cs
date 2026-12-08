namespace BasmagyPro.Infrastructure.Persistence;

public static class AppPaths
{
    public static string RootFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BasmagyPro");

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
    }
}
