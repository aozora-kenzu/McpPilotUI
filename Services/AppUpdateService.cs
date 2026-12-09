using System.Diagnostics;
using System.Text.Json;

namespace McpPilotUI.Services;

public sealed record AppUpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? ReleaseUrl,
    string Message);

/// <summary>
/// Checks GitHub Releases for newer versions of McpPilotUI and performs a
/// portable self-update + restart (downloads the new exe, swaps the running
/// exe once this process exits, and relaunches the updated exe).
/// </summary>
public static class AppUpdateService
{
    public const string RepoOwner = "aozora-kenzu";
    public const string RepoName = "McpPilotUI";

    private const string HttpsScheme = "https:";
    public static string RepoUrl => HttpsScheme + "//github.com/" + RepoOwner + "/" + RepoName;
    public static string LatestReleaseApiUrl => HttpsScheme + "//api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
    public static string LatestReleasePageUrl => RepoUrl + "/releases/latest";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(10),
    };

    static AppUpdateService()
    {
        var ver = GetCurrentVersion();
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"McpPilotUI/{ver.Major}.{ver.Minor}.{ver.Build}");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static Version GetCurrentVersion()
    {
        var v = typeof(AppUpdateService).Assembly.GetName().Version;
        return v is not null
            ? new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build))
            : new Version(0, 3, 3);
    }

    public static string GetCurrentVersionTag()
    {
        var v = GetCurrentVersion();
        return $"v{v.Major}.{v.Minor}.{v.Build}";
    }

    public static async Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var currentVer = GetCurrentVersion();
        var currentTag = $"v{currentVer.Major}.{currentVer.Minor}.{currentVer.Build}";
        try
        {
            using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            reqCts.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await Http.GetStringAsync(LatestReleaseApiUrl, reqCts.Token);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() : LatestReleasePageUrl;

            string? exeUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                    if (name.Equals("McpPilotUI.exe", StringComparison.OrdinalIgnoreCase) ||
                        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeUrl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() : null;
                        if (name.Equals("McpPilotUI.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }
                    }
                }
            }

            if (!TryParseTagVersion(tagName, out var latestVer))
            {
                return new AppUpdateCheckResult(false, false, currentTag, tagName, exeUrl, htmlUrl,
                    $"Could not parse release tag '{tagName}'.");
            }

            var normalizedLatestTag = $"v{latestVer.Major}.{latestVer.Minor}.{latestVer.Build}";
            if (latestVer > currentVer)
            {
                var msg = exeUrl is not null
                    ? $"New version {normalizedLatestTag} available — click \"Update & Restart\" to replace and relaunch."
                    : $"New version {normalizedLatestTag} available on GitHub Releases (no portable .exe asset found).";
                return new AppUpdateCheckResult(true, true, currentTag, normalizedLatestTag, exeUrl, htmlUrl, msg);
            }

            return new AppUpdateCheckResult(true, false, currentTag, normalizedLatestTag, exeUrl, htmlUrl,
                $"You are up to date ({currentTag}).");
        }
        catch (Exception ex)
        {
            return new AppUpdateCheckResult(false, false, currentTag, currentTag, null, LatestReleasePageUrl,
                $"Update check failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Downloads the updated portable exe next to the running exe and launches a
    /// detached updater script that waits for this process to exit, swaps the
    /// exe with rollback safety, and launches the new version.
    /// </summary>
    public static async Task<(bool Ok, string Message)> DownloadAndScheduleRestartAsync(
        string downloadUrl,
        string latestTag,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            return (false, "Could not locate the running executable path.");
        }

        var exeName = Path.GetFileName(currentExe);
        if (exeName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Self-update only runs from the published portable McpPilotUI.exe (not dotnet run).");
        }

        var appDir = Path.GetDirectoryName(currentExe)!;
        var stagedExe = Path.Combine(appDir, exeName + ".new");
        var tempPart = Path.Combine(appDir, exeName + ".downloading");

        try
        {
            using var response = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            await using (var stream = await response.Content.ReadAsStreamAsync(ct))
            await using (var file = File.Create(tempPart))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int n;
                var lastReport = DateTime.MinValue;

                while ((n = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, n), ct);
                    downloaded += n;

                    var now = DateTime.UtcNow;
                    if (total > 0 && (now - lastReport).TotalMilliseconds >= 150)
                    {
                        lastReport = now;
                        progress?.Report((double)downloaded / total * 100.0);
                    }
                }
            }

            var info = new FileInfo(tempPart);
            if (!info.Exists || info.Length < 1024 * 100)
            {
                TryDelete(tempPart);
                return (false, "Downloaded update file looks incomplete or corrupted.");
            }

            progress?.Report(100.0);
            File.Move(tempPart, stagedExe, overwrite: true);

            var pid = Environment.ProcessId;
            var backupExe = currentExe + ".old";
            var scriptPath = Path.Combine(Path.GetTempPath(), $"mcppilotui-update-{pid}.cmd");
            var script = $"""
                @echo off
                setlocal
                set "PID={pid}"
                set "TARGET={currentExe}"
                set "STAGED={stagedExe}"
                set "BACKUP={backupExe}"

                :wait_exit
                tasklist /FI "PID eq %PID%" 2>NUL | find /I "%PID%" >NUL
                if not errorlevel 1 (
                  ping -n 2 127.0.0.1 >NUL
                  goto wait_exit
                )

                set /a TRIES=0
                :swap_exe
                set /a TRIES+=1
                if exist "%BACKUP%" del /F /Q "%BACKUP%" >NUL 2>&1
                move /Y "%TARGET%" "%BACKUP%" >NUL 2>&1
                move /Y "%STAGED%" "%TARGET%" >NUL 2>&1
                if errorlevel 1 (
                  if %TRIES% LSS 20 (
                    ping -n 2 127.0.0.1 >NUL
                    goto swap_exe
                  )
                  if exist "%BACKUP%" move /Y "%BACKUP%" "%TARGET%" >NUL 2>&1
                  goto cleanup
                )

                if exist "%BACKUP%" del /F /Q "%BACKUP%" >NUL 2>&1
                start "" "%TARGET%"

                :cleanup
                del /F /Q "%~f0" >NUL 2>&1
                """;

            await File.WriteAllTextAsync(scriptPath, script, ct);

            var startInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                WorkingDirectory = appDir,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            Process.Start(startInfo);
            return (true, $"Update {latestTag} ready. Restarting McpPilotUI...");
        }
        catch (OperationCanceledException)
        {
            TryDelete(tempPart);
            TryDelete(stagedExe);
            return (false, "Update download cancelled.");
        }
        catch (Exception ex)
        {
            TryDelete(tempPart);
            TryDelete(stagedExe);
            return (false, $"Update failed: {ex.Message}");
        }
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var cleaned = tag.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx >= 0)
        {
            cleaned = cleaned[..dashIdx];
        }

        if (!Version.TryParse(cleaned, out var parsed) || parsed is null)
        {
            return false;
        }

        version = new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build));
        return true;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }
}
