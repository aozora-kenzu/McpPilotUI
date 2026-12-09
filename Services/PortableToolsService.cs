using System.IO.Compression;
using McpPilotUI.Models;
using System.Text.Json;

namespace McpPilotUI.Services;

/// <summary>
/// Downloads the portable tools into data\ (never installs system-wide):
/// Node.js portable zip, cloudflared exe, PortableGit SFX. Only the tools
/// that are missing are downloaded. Versions are resolved dynamically
/// (Node index.json / GitHub releases API) with pinned fallbacks.
/// </summary>
public sealed class PortableToolsService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(10),
    };

    static PortableToolsService()
    {
        var ver = typeof(PortableToolsService).Assembly.GetName().Version;
        var verStr = ver is not null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "0.3.2";
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"McpPilotUI/{verStr}");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public const string FallbackNodeVersion = "22.20.0";
    public const string FallbackGitVersion = "2.53.0.2";
    public const string FallbackGitTag = "v2.53.0.windows.2";

    /// <summary>Checks data\ (portable first) and falls back to PATH for display only.</summary>
    public async Task<List<PrereqItem>> CheckAsync()
    {
        var result = new List<PrereqItem>();

        var node = PortableTools.HasPortableNode
            ? await PortableTools.GetVersionAsync(PortableTools.NodeExe)
            : null;
        if (node is not null)
        {
            result.Add(new PrereqItem("Node.js", node + " (portable, data\\node)", true));
        }
        else
        {
            var sys = await PortableTools.GetVersionAsync("node");
            result.Add(new PrereqItem("Node.js",
                sys is not null ? sys + " (system PATH, will still download portable)" : "missing - will download portable",
                sys is not null));
        }

        var cf = PortableTools.HasPortableCloudflared
            ? await PortableTools.GetVersionAsync(PortableTools.CloudflaredExe)
            : null;
        if (cf is not null)
        {
            result.Add(new PrereqItem("cloudflared", cf + " (portable, data\\cloudflared)", true));
        }
        else
        {
            var sys = await PortableTools.GetVersionAsync("cloudflared");
            result.Add(new PrereqItem("cloudflared",
                sys is not null ? sys + " (system PATH, will still download portable)" : "missing - will download portable",
                sys is not null));
        }

        var git = PortableTools.GitExe is not null
            ? await PortableTools.GetVersionAsync(PortableTools.GitExe)
            : null;
        if (git is not null)
        {
            result.Add(new PrereqItem("Git", git + " (portable, data\\git)", true));
        }
        else
        {
            var sys = await PortableTools.GetVersionAsync("git");
            result.Add(new PrereqItem("Git",
                sys is not null ? sys + " (system PATH, will still download portable)" : "missing - will download portable",
                sys is not null));
        }

        return result;
    }

    /// <summary>
    /// One download progress report (bug 2): file name, total/downloaded
    /// bytes, percent, current speed and ETA — not just a bare percent.
    /// </summary>
    public sealed record DownloadProgress(
        string FileName, long TotalBytes, long DownloadedBytes, double Percent,
        double SpeedBytesPerSec, double EtaSeconds);

    /// <summary>
    /// Downloads a file with detailed progress (file name, bytes, %, speed,
    /// ETA). Reports at most every ~250 ms so the UI is not flooded.
    /// </summary>
    public async Task DownloadFileAsync(string url, string destination, string fileName, IProgress<DownloadProgress>? progress, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        await using var file = File.Create(destination);
        var buffer = new byte[81920];
        long read = 0;
        var started = DateTime.UtcNow;
        var lastReport = DateTime.MinValue;
        void Report(bool force = false)
        {
            var now = DateTime.UtcNow;
            if (!force && (now - lastReport).TotalMilliseconds < 250)
            {
                return;
            }

            lastReport = now;
            var elapsed = Math.Max((now - started).TotalSeconds, 0.01);
            var speed = read / elapsed;
            var percent = total > 0 ? (double)read / total : -1;
            var eta = total > 0 && speed > 0 ? (total - read) / speed : -1;
            progress?.Report(new DownloadProgress(fileName, total, read, percent, speed, eta));
        }

        Report(force: true);
        int n;
        while ((n = await stream.ReadAsync(buffer, token)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, n), token);
            read += n;
            Report();
        }

        Report(force: true);
    }

    /// <summary>Legacy percent-only overload, kept for compatibility.</summary>
    public Task DownloadFileAsync(string url, string destination, IProgress<double>? progress, CancellationToken token)
    {
        var fileName = url.Split('/').Last();
        var adapter = progress is null
            ? null
            : new Progress<DownloadProgress>(p => progress.Report(p.Percent));
        return DownloadFileAsync(url, destination, fileName, adapter, token);
    }

    /// <summary>Latest Node 22.x from the Node dist index; fallback 22.20.0.</summary>
    public async Task<string> ResolveNodeVersionAsync()
    {
        try
        {
            var json = await Http.GetStringAsync(NodeIndexUrl);
            using var doc = JsonDocument.Parse(json);
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var version = item.GetProperty("version").GetString() ?? string.Empty;
                if (version.StartsWith("v22.", StringComparison.Ordinal))
                {
                    return version.TrimStart('v');
                }
            }
        }
        catch
        {
            // Fall through to the pinned version.
        }

        return FallbackNodeVersion;
    }

    /// <summary>Finds a GitHub release asset download URL; returns null on any failure.</summary>
    public async Task<string?> ResolveGitHubAssetAsync(string owner, string repo, string assetNameContains)
    {
        try
        {
            var json = await Http.GetStringAsync(GitHubApiBase + owner + "/" + repo + "/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean())
            {
                return null;
            }

            if (!root.TryGetProperty("assets", out var assets))
            {
                return null;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? string.Empty;
                if (name.Contains(assetNameContains, StringComparison.OrdinalIgnoreCase))
                {
                    return asset.GetProperty("browser_download_url").GetString();
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    // Download sources, kept as separate parts so the version can change
    // without touching the download code below.
    private const string Https = "https:";
    private const string NodeHost = "//nodejs.org/dist";
    private const string GitHubHost = "//github.com";
    private const string GitHubApiBase = "https://api.github.com/repos/";
    private static string NodeIndexUrl => Https + NodeHost + "/index.json";
    private static string NodeZipUrl(string v) => Https + NodeHost + "/v" + v + "/node-v" + v + "-win-x64.zip";
    private static string CloudflaredLatestUrl => Https + GitHubHost + "/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe";
    private static string GitFallbackUrl(string file) => Https + GitHubHost + "/git-for-windows/git/releases/download/" + FallbackGitTag + "/" + file;

    /// <summary>Ensures portable Node in data\node. Returns (ok, detail).</summary>
    public async Task<(bool Ok, string Detail)> EnsureNodeAsync(IProgress<DownloadProgress>? progress, Action<string> log, CancellationToken token)
    {
        if (PortableTools.HasPortableNode)
        {
            var existingVersion = await PortableTools.GetVersionAsync(PortableTools.NodeExe);
            return (existingVersion is not null, "Node.js already present: " + (existingVersion ?? "?"));
        }

        var versionToGet = await ResolveNodeVersionAsync();
        var url = NodeZipUrl(versionToGet);
        log("Downloading Node.js v" + versionToGet + " portable (~36 MB)...");
        var zipPath = Path.Combine(PortableTools.DownloadsDir, "node-v" + versionToGet + "-win-x64.zip");
        try
        {
            await DownloadFileAsync(url, zipPath, "node-v" + versionToGet + "-win-x64.zip", progress, token);
        }
        catch (Exception ex)
        {
            return (false, "Node.js download failed: " + ex.Message);
        }

        try
        {
            var extractTo = Path.Combine(PortableTools.DownloadsDir, "node-extract");
            if (Directory.Exists(extractTo))
            {
                Directory.Delete(extractTo, recursive: true);
            }

            ZipFile.ExtractToDirectory(zipPath, extractTo);
            var inner = Path.Combine(extractTo, "node-v" + versionToGet + "-win-x64");
            if (!Directory.Exists(inner))
            {
                return (false, "Node.js zip extracted but folder node-v" + versionToGet + "-win-x64 not found.");
            }

            CopyDirectoryRecursive(inner, PortableTools.NodeDir);

            File.Delete(zipPath);
            Directory.Delete(extractTo, recursive: true);
        }
        catch (Exception ex)
        {
            return (false, "Node.js extract failed: " + ex.Message);
        }

        var checkedVersion = await PortableTools.GetVersionAsync(PortableTools.NodeExe);
        return checkedVersion is not null
            ? (true, "Node.js portable ready: " + checkedVersion)
            : (false, "Node.js extracted but node.exe did not run.");
    }

    private static void CopyDirectoryRecursive(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            CopyDirectoryRecursive(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }

    /// <summary>Ensures portable cloudflared in data\cloudflared.</summary>
    public async Task<(bool Ok, string Detail)> EnsureCloudflaredAsync(IProgress<DownloadProgress>? progress, Action<string> log, CancellationToken token)
    {
        if (PortableTools.HasPortableCloudflared)
        {
            var existingVersion = await PortableTools.GetVersionAsync(PortableTools.CloudflaredExe);
            return (existingVersion is not null, "cloudflared already present: " + (existingVersion ?? "?"));
        }

        var url = await ResolveGitHubAssetAsync("cloudflare", "cloudflared", "cloudflared-windows-amd64.exe")
            ?? CloudflaredLatestUrl;
        log("Downloading cloudflared portable (~50 MB)...");
        Directory.CreateDirectory(PortableTools.CloudflaredDir);
        try
        {
            await DownloadFileAsync(url, PortableTools.CloudflaredExe, "cloudflared-windows-amd64.exe", progress, token);
        }
        catch (Exception ex)
        {
            return (false, "cloudflared download failed: " + ex.Message);
        }

        var checkedVersion = await PortableTools.GetVersionAsync(PortableTools.CloudflaredExe);
        return checkedVersion is not null
            ? (true, "cloudflared portable ready: " + checkedVersion)
            : (false, "cloudflared downloaded but did not run.");
    }

    /// <summary>Ensures PortableGit in data\git (SFX extract). Returns (ok, detail).</summary>
    public async Task<(bool Ok, string Detail)> EnsureGitAsync(IProgress<DownloadProgress>? progress, Action<string> log, CancellationToken token)
    {
        if (PortableTools.HasPortableGit)
        {
            var existingVersion = await PortableTools.GetVersionAsync(PortableTools.GitExe!);
            return (existingVersion is not null, "Git already present: " + (existingVersion ?? "?"));
        }

        var fileName = "PortableGit-" + FallbackGitVersion + "-64-bit.7z.exe";
        var url = await ResolveGitHubAssetAsync("git-for-windows", "git", "PortableGit-")
            ?? GitFallbackUrl(fileName);
        if (url.Contains("PortableGit-", StringComparison.Ordinal))
        {
            fileName = url.Split('/').Last();
        }

        log("Downloading PortableGit (~70 MB)...");
        var sfxPath = Path.Combine(PortableTools.DownloadsDir, fileName);
        try
        {
            await DownloadFileAsync(url, sfxPath, fileName, progress, token);
        }
        catch (Exception ex)
        {
            return (false, "PortableGit download failed: " + ex.Message);
        }

        log("Extracting PortableGit (this can take a minute)...");
        Directory.CreateDirectory(PortableTools.GitDir);
        var (exit, output) = await PortableTools.RunCommandAsync(
            sfxPath, "-y -o\"" + PortableTools.GitDir + "\"", PortableTools.DataRoot,
            line => log(line), timeoutSeconds: 600);
        try
        {
            File.Delete(sfxPath);
        }
        catch
        {
            // Best effort cleanup.
        }

        if (exit != 0)
        {
            return (false, "PortableGit extract failed (exit " + exit + "). Output: " + output.Trim());
        }

        var checkedVersion = PortableTools.GitExe is not null
            ? await PortableTools.GetVersionAsync(PortableTools.GitExe)
            : null;
        return checkedVersion is not null
            ? (true, "Git portable ready: " + checkedVersion)
            : (false, "PortableGit extracted but git.exe was not found in data\\git\\bin or data\\git\\cmd.");
    }
}

