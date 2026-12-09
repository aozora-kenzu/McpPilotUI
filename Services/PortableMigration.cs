namespace McpPilotUI.Services;

/// <summary>
/// Moves an existing "legacy" install (absolute paths on C:\) to the
/// portable layout (everything under data\ next to the exe), so the app
/// can live on a flash disk or an external drive.
///
/// Legacy locations (existing installs):
///   MCP repo:  C:\mcp\antigravity-gemini-mcp
///   Cloudflare config: %USERPROFILE%\.cloudflared
/// Portable locations (new installs):
///   MCP repo:  &lt;exe&gt;\data\mcp-server
///   Cloudflare config: &lt;exe&gt;\data\cloudflared
///
/// Migration only COPIES — the legacy folders are never deleted, so the
/// user can go back by switching LocationMode back to "Legacy" in Settings.
/// </summary>
public static class PortableMigration
{
    /// <summary>Default repo folder for a new install: data\mcp-server next to the exe.</summary>
    public static string PortableRepoPath => Path.Combine(PortableTools.DataRoot, "mcp-server");

    /// <summary>True when the settings still point at the old absolute repo path.</summary>
    public static bool IsLegacyRepo(string repoPath) =>
        repoPath.StartsWith(@"C:\mcp\", StringComparison.OrdinalIgnoreCase) ||
        repoPath.Equals(@"C:\mcp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Copies the legacy repo + legacy .cloudflared into data\ and updates the settings.</summary>
    public static (bool Ok, string Detail) MigrateToPortable(AppSettings settings, Action<string> log)
    {
        var notes = new List<string>();
        try
        {
            // 1. Repo folder.
            var legacyRepo = settings.RepoPath;
            if (Directory.Exists(legacyRepo) &&
                !Path.GetFullPath(legacyRepo).TrimEnd(Path.DirectorySeparatorChar)
                    .Equals(Path.GetFullPath(PortableRepoPath).TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
            {
                log("Copying MCP repo to " + PortableRepoPath + " (this can take a minute)...");
                CopyDirectory(legacyRepo, PortableRepoPath);
                notes.Add("repo copied to data\\mcp-server");
            }
            else if (!Directory.Exists(PortableRepoPath))
            {
                notes.Add("no legacy repo folder found to copy — a fresh clone will go to data\\mcp-server");
            }

            // 2. Cloudflare config (cert.pem, config.yml, tunnel credentials).
            var (copied, copyDetail) = CloudflareAuth.CopyLegacyFilesToPortable();
            notes.Add(copyDetail);
            if (copied > 0)
            {
                log(copyDetail);
            }

            // 3. Point the portable config.yml at the portable credentials file.
            var creds = CloudflareAuth.FindCredentialsFile(settings.TunnelName);
            if (creds is not null && creds.StartsWith(PortableTools.CloudflaredDir, StringComparison.OrdinalIgnoreCase))
            {
                var domain = settings.PublicUrl.Replace("https://", string.Empty).TrimEnd('/');
                CloudflareAuth.WriteTunnelConfig(settings.TunnelName, domain, settings.McpPort, creds, "Portable");
                notes.Add("config.yml rewritten to point at the portable credentials file");
            }

            settings.RepoPath = PortableRepoPath;
            settings.LocationMode = "Portable";
            settings.CloudflaredMode = "Auto";
            SettingsService.Save(settings);
            return (true, "Moved to portable mode: " + string.Join("; ", notes) + ". Legacy folders were kept, not deleted.");
        }
        catch (Exception ex)
        {
            return (false, "Migration failed: " + ex.Message);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }
}

