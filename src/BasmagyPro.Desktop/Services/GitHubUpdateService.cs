using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Velopack;
using Velopack.Sources;

namespace BasmagyPro.Desktop.Services;

public class UpdateCheckResult
{
    public bool IsUpdateAvailable { get; set; }
    public bool IsDeltaUpdate { get; set; }
    public string CurrentVersion { get; set; } = string.Empty;
    public string LatestVersion { get; set; } = string.Empty;
    public string? DownloadUrl { get; set; }
    public string? AssetFileName { get; set; }
    public long? AssetSizeBytes { get; set; }
    public string? ReleasePageUrl { get; set; }
    public string? ReleaseNotes { get; set; }
    public string? ErrorMessage { get; set; }
    internal UpdateInfo? VelopackUpdateInfo { get; set; }
    internal bool UsedSimpleWebFallback { get; set; }
}

public class GitHubUpdateService
{
    private const string RepoUrl = "https://github.com/emontal303-rgb/BasmagyPro";
    private const string LatestDownloadBaseUrl = "https://github.com/emontal303-rgb/BasmagyPro/releases/latest/download";
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/emontal303-rgb/BasmagyPro/releases/latest";

    private static readonly HttpClient ApiHttp = CreateHttpClient(TimeSpan.FromSeconds(15));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(Timeout.InfiniteTimeSpan);

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BasmagyPro-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static UpdateManager CreateGithubVelopackManager()
    {
        return new UpdateManager(new GithubSource(RepoUrl, null, false));
    }

    private static UpdateManager CreateSimpleWebVelopackManager()
    {
        return new UpdateManager(new SimpleWebSource(LatestDownloadBaseUrl));
    }

    public static string GetCurrentVersionString()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v != null ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";
    }

    /// <summary>
    /// يمنع ظهور أيقونتين مكررتين على سطح المكتب عند الترقية من المثبّت القديم (Inno Setup في Public Desktop) إلى Velopack (في User Desktop).
    /// </summary>
    public static void CleanupLegacyDesktopDuplicates()
    {
        try
        {
            var mgr = CreateSimpleWebVelopackManager();
            if (!mgr.IsInstalled)
                return;

            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            if (string.IsNullOrWhiteSpace(userDesktop) || string.IsNullOrWhiteSpace(publicDesktop))
                return;

            string userShortcut = Path.Combine(userDesktop, "Basmagy Pro.lnk");
            string publicShortcut = Path.Combine(publicDesktop, "Basmagy Pro.lnk");

            // إذا وُجد اختصار Velopack الشخصي واختصار Inno Setup العام معاً، نحذف العام لمنع التكرار
            if (File.Exists(userShortcut) && File.Exists(publicShortcut))
            {
                try { File.Delete(publicShortcut); } catch { }
            }
        }
        catch
        {
            // تجاهل أي خطأ صلاحيات في مجلد Public Desktop
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        string currentStr = GetCurrentVersionString();
        var currentVer = ParseVersion(currentStr) ?? new Version(1, 0, 0);

        // 1) المسار الأساسي: التحديثات التفاضلية عبر Velopack (يحمّل فرق التحديثات المتسلسلة فقط عبر GithubSource، مع بديل SimpleWebSource)
        var githubMgr = CreateGithubVelopackManager();
        if (githubMgr.IsInstalled)
        {
            UpdateInfo? vpInfo = null;
            bool usedFallback = false;
            Exception? lastError = null;

            try
            {
                vpInfo = await githubMgr.CheckForUpdatesAsync();
            }
            catch (Exception ex)
            {
                lastError = ex;
                try
                {
                    var webMgr = CreateSimpleWebVelopackManager();
                    vpInfo = await webMgr.CheckForUpdatesAsync();
                    usedFallback = true;
                    lastError = null;
                }
                catch (Exception ex2)
                {
                    lastError = ex2;
                }
            }

            if (lastError != null)
            {
                return new UpdateCheckResult
                {
                    CurrentVersion = currentStr,
                    ErrorMessage = $"تعذر التحقق من التحديثات التفاضلية: {lastError.Message}"
                };
            }

            if (vpInfo != null)
            {
                var targetVer = vpInfo.TargetFullRelease.Version;
                long deltaSize = vpInfo.DeltasToTarget?.Sum(d => d.Size) ?? 0;
                bool hasDelta = deltaSize > 0 && vpInfo.DeltasToTarget?.Length > 0;

                return new UpdateCheckResult
                {
                    IsUpdateAvailable = true,
                    IsDeltaUpdate = hasDelta,
                    CurrentVersion = currentStr,
                    LatestVersion = $"{targetVer.Major}.{targetVer.Minor}.{targetVer.Patch}",
                    AssetSizeBytes = hasDelta ? deltaSize : vpInfo.TargetFullRelease.Size,
                    VelopackUpdateInfo = vpInfo,
                    UsedSimpleWebFallback = usedFallback
                };
            }

            return new UpdateCheckResult
            {
                IsUpdateAvailable = false,
                CurrentVersion = currentStr,
                LatestVersion = currentStr
            };
        }

        // 2) المسار الاحتياطي للنسخ المحمولة أو المثبتة بالطريقة القديمة
        try
        {
            using var response = await ApiHttp.GetAsync(LatestReleaseApiUrl);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    CurrentVersion = currentStr,
                    ErrorMessage = response.StatusCode == System.Net.HttpStatusCode.NotFound
                        ? "لا توجد تحديثات منشورة بعد."
                        : $"تعذر الاتصال بخادم التحديثات (رمز {(int)response.StatusCode})."
                };
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? "" : "";
            string body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";

            var latestVer = ParseVersion(tagName);
            string latestStr = latestVer != null ? $"{latestVer.Major}.{latestVer.Minor}.{latestVer.Build}" : tagName.TrimStart('v', 'V');

            string? downloadUrl = null;
            string? assetName = null;
            long? assetSize = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    long? sz = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                        continue;

                    if (name.Equals("BasmagyPro-win-Setup.exe", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("BasmagyPro_Setup.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetName = name;
                        assetSize = sz;
                        break;
                    }
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && downloadUrl == null)
                    {
                        downloadUrl = dl;
                        assetName = name;
                        assetSize = sz;
                    }
                }
            }

            bool isNewer = latestVer != null && latestVer > currentVer;
            return new UpdateCheckResult
            {
                IsUpdateAvailable = isNewer,
                CurrentVersion = currentStr,
                LatestVersion = latestStr,
                DownloadUrl = downloadUrl,
                AssetFileName = assetName,
                AssetSizeBytes = assetSize,
                ReleasePageUrl = htmlUrl,
                ReleaseNotes = body
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                CurrentVersion = currentStr,
                ErrorMessage = $"تعذر التحقق من التحديثات: {ex.Message}"
            };
        }
    }

    public async Task<bool> DownloadAndInstallAsync(
        UpdateCheckResult update,
        IProgress<(int Percent, long DownloadedBytes, long? TotalBytes)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // 1) تطبيق التحديث التفاضلي (Delta) وإعادة التشغيل تلقائياً بدون إنشاء نسخة ثانية
        if (update.VelopackUpdateInfo != null)
        {
            var mgr = update.UsedSimpleWebFallback
                ? CreateSimpleWebVelopackManager()
                : CreateGithubVelopackManager();

            long? total = update.AssetSizeBytes;
            await mgr.DownloadUpdatesAsync(update.VelopackUpdateInfo, pct =>
            {
                long estBytes = total.HasValue ? (total.Value * pct / 100) : 0;
                progress?.Report((pct, estBytes, total));
            }, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report((100, total ?? 0, total));
            mgr.ApplyUpdatesAndRestart(update.VelopackUpdateInfo);
            return true;
        }

        // 2) المسار الاحتياطي للانتقال إلى مثبّت Velopack
        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            if (!string.IsNullOrWhiteSpace(update.ReleasePageUrl))
                Process.Start(new ProcessStartInfo(update.ReleasePageUrl) { UseShellExecute = true });
            return false;
        }

        string fileName = string.IsNullOrWhiteSpace(update.AssetFileName)
            ? "BasmagyPro_Setup.exe"
            : update.AssetFileName;
        string uniqueDir = Path.Combine(Path.GetTempPath(), "BasmagyProUpdates", $"{update.LatestVersion}_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..32]);
        Directory.CreateDirectory(uniqueDir);
        string tempPath = Path.Combine(uniqueDir, fileName);

        try
        {
            using var response = await DownloadHttp.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            long? totalBytes = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

            var buffer = new byte[81920];
            long totalRead = 0;
            long lastReportedBytes = 0;
            int read;
            int lastPercent = -1;

            while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                totalRead += read;

                int pct = totalBytes.HasValue && totalBytes.Value > 0
                    ? (int)Math.Clamp(totalRead * 100 / totalBytes.Value, 0, 100)
                    : 0;
                if (pct != lastPercent || totalRead - lastReportedBytes >= 262144 || read < buffer.Length)
                {
                    lastPercent = pct;
                    lastReportedBytes = totalRead;
                    progress?.Report((pct, totalRead, totalBytes));
                }
            }

            progress?.Report((totalBytes.HasValue ? 100 : 0, totalRead, totalBytes));
            await fs.FlushAsync(cancellationToken);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }

        Process.Start(new ProcessStartInfo(tempPath) { UseShellExecute = true });
        return true;
    }

    private static Version? ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Trim().TrimStart('v', 'V');
        var parts = clean.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 &&
            int.TryParse(parts[0], out int maj) &&
            int.TryParse(parts[1], out int min) &&
            int.TryParse(parts[2], out int pat))
        {
            return new Version(maj, min, pat);
        }
        return Version.TryParse(clean, out var parsed) ? parsed : null;
    }
}
