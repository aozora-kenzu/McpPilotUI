using System.Text.Json;

namespace McpPilotUI.Services;

/// <summary>
/// Portable settings. Everything lives next to the exe (settings.json),
/// never in AppData, so the app stays portable.
/// </summary>
public sealed class AppSettings
{
    /// <summary>
    /// New installs default to the portable repo (data\mcp-server next to the
    /// exe) so the app works from a flash disk or external drive. An existing
    /// settings.json keeps whatever path it already has — see LocationMode.
    /// </summary>
    public string RepoPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "data", "mcp-server");
    // v0.3.1 (bug 3): no personal defaults are shipped anymore. A fresh
    // install starts with an empty domain / tunnel name — the user types
    // their own (the UI shows generic placeholders instead, e.g.
    // "your-domain.example"). An existing settings.json keeps its values.
    public string TunnelName { get; set; } = string.Empty;
    public bool UseNamedTunnel { get; set; } = true;
    public string PublicUrl { get; set; } = string.Empty;
    public int McpPort { get; set; } = 8787;

    /// <summary>
    /// "Portable" = everything under data\ next to the exe (new installs).
    /// "Legacy" = the old absolute paths (C:\mcp\... and %USERPROFILE%\.cloudflared).
    /// Switching to Portable in Settings copies the repo + cloudflared config
    /// into data\ (the legacy folders are kept, not deleted).
    /// </summary>
    public string LocationMode { get; set; } = "Portable";

    /// <summary>Which cloudflared config to use: "Auto" (portable if present, else legacy), "Portable", "Legacy".</summary>
    public string CloudflaredMode { get; set; } = "Auto";

    /// <summary>Optional extra tools the user checked on the Tools page.</summary>
    public List<string> OptionalTools { get; set; } = new();

    /// <summary>
    /// Optional Cloudflare API token for the "Delete Cloudflare settings"
    /// button (v0.3.5): with a token + Account ID + Zone ID the app can
    /// also delete the tunnel in Zero Trust and the DNS record via
    /// api.cloudflare.com. Without a token the delete only removes local
    /// files. The token is stored ONLY in settings.json next to the exe,
    /// is never written to logs, and is only sent to api.cloudflare.com
    /// when the user presses Delete Cloudflare settings.
    /// </summary>
    public string CloudflareApiToken { get; set; } = string.Empty;

    /// <summary>Cloudflare Account ID (Dashboard, right sidebar) - needed for tunnel delete via API.</summary>
    public string CloudflareAccountId { get; set; } = string.Empty;

    /// <summary>Cloudflare Zone ID (domain overview page, right sidebar) - needed for DNS delete via API.</summary>
    public string CloudflareZoneId { get; set; } = string.Empty;

    /// <summary>
    /// System tray (v0.3.5): closing the window hides the app to the tray
    /// instead of exiting, so MCP and Tunnel keep running.
    /// </summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Show the system tray icon (v0.3.5). Off = no tray at all.</summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>
    /// Run on Windows startup (v0.3.5): a Run registry entry pointing at
    /// this exe. The checkbox in Settings reflects the registry on startup,
    /// not just this value — see StartupService.SyncOnStartup.
    /// </summary>
    public bool RunOnStartup { get; set; } = false;

    // --- Saved window placement (restored on next launch) ---
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public bool WindowMaximized { get; set; }
}

public static class SettingsService
{
    public static string SettingsPath =>
        Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // Corrupt settings file: fall back to defaults.
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true,
        });
        File.WriteAllText(SettingsPath, json);
    }
}

/// <summary>
/// Minimal .env reader/writer. Only the keys the UI edits are touched;
/// every other line (comments included) is preserved in place.
/// </summary>
public static class EnvFile
{
    public static string Get(string envPath, string key, string fallback)
    {
        if (!File.Exists(envPath))
        {
            return fallback;
        }

        foreach (var rawLine in File.ReadLines(envPath))
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#') || !line.Contains('='))
            {
                continue;
            }

            var parts = line.Split('=', 2);
            if (parts[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return parts[1].Trim().Trim('"');
            }
        }

        return fallback;
    }

    public static void Set(string envPath, string key, string value)
    {
        var lines = File.Exists(envPath)
            ? File.ReadAllLines(envPath).ToList()
            : new List<string>();

        var found = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith('#') || !trimmed.Contains('='))
            {
                continue;
            }

            var parts = trimmed.Split('=', 2);
            if (parts[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{key}={value}";
                found = true;
                break;
            }
        }

        if (!found)
        {
            lines.Add($"{key}={value}");
        }

        File.WriteAllLines(envPath, lines);
    }
}



