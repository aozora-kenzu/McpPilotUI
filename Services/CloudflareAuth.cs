namespace McpPilotUI.Services;

/// <summary>
/// Cloudflare login + tunnel config, kept portable when possible.
///
/// Portable locations (used for new installs, live next to the exe):
///   data\cloudflared\config.yml   - tunnel config (credentials-file points here too)
///   data\cloudflared\cert.pem     - login certificate from `cloudflared tunnel login`
///   data\cloudflared\&lt;uuid&gt;.json - tunnel credentials
/// Legacy locations (kept as a fallback for existing installs):
///   %USERPROFILE%\.cloudflared\config.yml, cert.pem, &lt;uuid&gt;.json
///
/// The app never stores Cloudflare credentials: login happens in the
/// user's browser, the app only waits for cert.pem to appear.
/// </summary>
public static class CloudflareAuth
{
    public static string PortableDir => PortableTools.CloudflaredDir;

    public static string PortableConfigPath => Path.Combine(PortableDir, "config.yml");

    public static string PortableCertPath => Path.Combine(PortableDir, "cert.pem");

    public static string LegacyDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cloudflared");

    public static string LegacyConfigPath => Path.Combine(LegacyDir, "config.yml");

    public static string LegacyCertPath => Path.Combine(LegacyDir, "cert.pem");

    /// <summary>True when a login certificate exists anywhere (portable first, legacy second).</summary>
    public static bool HasCert => File.Exists(PortableCertPath) || File.Exists(LegacyCertPath);

    /// <summary>Human-readable location of the certificate, or "not logged in".</summary>
    public static string CertLocation
    {
        get
        {
            if (File.Exists(PortableCertPath))
            {
                return "portable (data\\cloudflared\\cert.pem)";
            }

            if (File.Exists(LegacyCertPath))
            {
                return "legacy (%USERPROFILE%\\.cloudflared\\cert.pem)";
            }

            return "not logged in";
        }
    }

    /// <summary>
    /// The config.yml the app should use.
    /// Mode "Portable" forces data\cloudflared, "Legacy" forces %USERPROFILE%,
    /// "Auto" (default) prefers the portable one when it exists, else legacy.
    /// </summary>
    public static string EffectiveConfigPath(string mode)
    {
        if (mode == "Portable")
        {
            return PortableConfigPath;
        }

        if (mode == "Legacy")
        {
            return LegacyConfigPath;
        }

        return File.Exists(PortableConfigPath) ? PortableConfigPath : LegacyConfigPath;
    }

    /// <summary>Global --config argument for cloudflared, or empty when no config exists yet.</summary>
    public static string ConfigArgs(string mode)
    {
        var config = EffectiveConfigPath(mode);
        return File.Exists(config) ? "--config \"" + config + "\" " : string.Empty;
    }

    /// <summary>
    /// Finds a tunnel credentials file (&lt;uuid&gt;.json) for a tunnel name.
    /// Searches the portable folder first, then the legacy folder.
    ///
    /// v0.3.1 fix (bug 8): the old code matched on a "TunnelName" field in
    /// the JSON — but a cloudflared credentials file only contains
    /// AccountTag / TunnelSecret / TunnelID, no TunnelName, so the lookup
    /// ALWAYS failed and config.yml was never written. The file is named
    /// &lt;TunnelID&gt;.json, so we resolve the tunnel ID first (from the
    /// create/route output, or `cloudflared tunnel list --output json`)
    /// and match the file by that ID.
    /// </summary>
    public static string? FindCredentialsFile(string tunnelName, string? tunnelId = null)
    {
        // 1. Exact match: the credentials file is named <TunnelID>.json.
        if (!string.IsNullOrWhiteSpace(tunnelId))
        {
            var byId = FindCredentialsFileById(tunnelId);
            if (byId is not null)
            {
                return byId;
            }
        }

        // 2. Fall back to the newest *.json whose TunnelID field is known —
        // only when there is exactly one candidate, so we never attach the
        // wrong tunnel's credentials.
        string? single = null;
        var count = 0;
        foreach (var dir in new[] { PortableDir, LegacyDir })
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    if (json.Contains("\"TunnelID\"", StringComparison.Ordinal))
                    {
                        single = file;
                        count++;
                    }
                }
                catch
                {
                    // Unreadable file: ignore it.
                }
            }
        }

        return count == 1 ? single : null;
    }

    /// <summary>Finds &lt;tunnelId&gt;.json in the portable folder first, then the legacy folder.</summary>
    public static string? FindCredentialsFileById(string tunnelId)
    {
        var fileName = tunnelId.Trim() + ".json";
        foreach (var dir in new[] { PortableDir, LegacyDir })
        {
            var path = Path.Combine(dir, fileName);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    /// Newest *.json credentials file created after <paramref name="since"/>
    /// (used right after `tunnel create`, when the create output did not
    /// contain a usable tunnel ID). Returns null when nothing new appeared.
    /// </summary>
    public static string? FindNewestCredentialsFile(DateTime since)
    {
        string? newest = null;
        var newestTime = since;
        foreach (var dir in new[] { PortableDir, LegacyDir })
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                var written = File.GetLastWriteTimeUtc(file);
                if (written > newestTime)
                {
                    newestTime = written;
                    newest = file;
                }
            }
        }

        return newest;
    }

    /// <summary>
    /// Extracts a tunnel UUID from cloudflared output, e.g.
    /// "Added CNAME local.example.com ... tunnelID=87d42efb-...".
    /// </summary>
    public static string? ParseTunnelId(string output)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            output ?? string.Empty,
            @"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Value : null;
    }

    /// <summary>
    /// Resolves a tunnel name to its ID via `cloudflared tunnel list
    /// --output json` (needed when the tunnel already exists, because
    /// `tunnel create` then writes no credentials file). Returns null
    /// when the tunnel is not listed.
    /// </summary>
    public static async Task<string?> GetTunnelIdFromListAsync(string tunnelName)
    {
        try
        {
            var cloudflared = PortableTools.ResolveCloudflaredExe();
            var (exit, output) = await PortableTools.RunCommandAsync(
                cloudflared, "tunnel list --output json", PortableTools.DataRoot,
                null, timeoutSeconds: 120);
            if (exit != 0)
            {
                return null;
            }

            using var doc = System.Text.Json.JsonDocument.Parse(output);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return null;
            }

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (string.Equals(name, tunnelName, StringComparison.OrdinalIgnoreCase) &&
                    item.TryGetProperty("id", out var id))
                {
                    return id.GetString();
                }
            }
        }
        catch
        {
            // `tunnel list` not available: the caller falls back to the
            // newest-file heuristic instead.
        }

        return null;
    }

    /// <summary>
    /// Validates a tunnel config: config.yml must exist AND the
    /// credentials-file it points at must exist AND a tunnel + ingress
    /// hostname must be present. A missing config or a config pointing at
    /// a missing credentials file is NOT valid — the Dashboard shows it red
    /// (bug 8: the old check only looked at config.yml itself).
    /// Returns (ok, detail).
    /// </summary>
    public static (bool Ok, string Detail) ValidateConfig(string mode)
    {
        var configPath = EffectiveConfigPath(mode);
        if (!File.Exists(configPath))
        {
            return (false, "missing: " + configPath);
        }

        string? tunnel = null;
        string? creds = null;
        string? hostname = null;
        foreach (var rawLine in File.ReadLines(configPath))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("tunnel:", StringComparison.OrdinalIgnoreCase))
            {
                tunnel = line["tunnel:".Length..].Trim();
            }
            else if (line.StartsWith("credentials-file:", StringComparison.OrdinalIgnoreCase))
            {
                creds = line["credentials-file:".Length..].Trim().Trim('"');
            }
            else if (line.StartsWith("- hostname:", StringComparison.OrdinalIgnoreCase))
            {
                hostname = line["- hostname:".Length..].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(tunnel))
        {
            return (false, "config.yml has no tunnel name: " + configPath);
        }

        if (string.IsNullOrWhiteSpace(creds))
        {
            return (false, "config.yml has no credentials-file: " + configPath);
        }

        if (!File.Exists(creds))
        {
            return (false, "credentials file not found: " + creds + " (referenced by " + configPath + ")");
        }

        if (string.IsNullOrWhiteSpace(hostname))
        {
            return (false, "config.yml has no ingress hostname: " + configPath);
        }

        return (true, configPath + " (tunnel " + tunnel + ", " + hostname + ")");
    }

    /// <summary>Reads the ingress hostname (domain) from a config.yml, or null.</summary>
    public static string? ReadConfigDomain(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return null;
        }

        foreach (var rawLine in File.ReadLines(configPath))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("- hostname:", StringComparison.OrdinalIgnoreCase))
            {
                return line["- hostname:".Length..].Trim();
            }
        }

        return null;
    }

    /// <summary>Reads the tunnel name from a config.yml, or null.</summary>
    public static string? ReadConfigTunnelName(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return null;
        }

        foreach (var rawLine in File.ReadLines(configPath))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("tunnel:", StringComparison.OrdinalIgnoreCase))
            {
                return line["tunnel:".Length..].Trim();
            }
        }

        return null;
    }

    /// <summary>
    /// Writes data\cloudflared\config.yml (or the legacy one) for a Named Tunnel.
    /// The credentials-file always points at the credentials file that was found.
    /// </summary>
    public static string WriteTunnelConfig(string tunnelName, string domain, int port, string credentialsFile, string mode)
    {
        var configPath = mode == "Legacy" ? LegacyConfigPath : PortableConfigPath;
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var lines = new[]
        {
            "tunnel: " + tunnelName,
            "credentials-file: " + credentialsFile,
            "ingress:",
            "  - hostname: " + domain,
            "    service: http://127.0.0.1:" + port,
            "  - service: http_status:404",
        };
        File.WriteAllLines(configPath, lines);
        return configPath;
    }

    /// <summary>
    /// Runs `cloudflared tunnel login` (opens the browser for a manual login),
    /// then looks for cert.pem. cloudflared may write the certificate next to
    /// the --config file or into the legacy folder; if it landed in the legacy
    /// folder it is copied into data\cloudflared so the install stays portable.
    /// </summary>
    public static async Task<(bool Ok, string Detail)> LoginAsync(Action<string> log)
    {
        var cloudflared = PortableTools.ResolveCloudflaredExe();
        Directory.CreateDirectory(PortableDir);
        log("Opening the browser to log in to Cloudflare (manual step)...");
        log("Certificate will be saved to data\\cloudflared\\cert.pem.");
        var (exit, output) = await PortableTools.RunCommandAsync(
            cloudflared, ConfigArgs("Portable") + "tunnel login", PortableDir, log, timeoutSeconds: 600);
        if (File.Exists(LegacyCertPath) && !File.Exists(PortableCertPath))
        {
            try
            {
                File.Copy(LegacyCertPath, PortableCertPath);
                log("cert.pem was created in the legacy folder; copied to data\\cloudflared\\cert.pem.");
            }
            catch (Exception ex)
            {
                log("Could not copy cert.pem to data\\cloudflared: " + ex.Message);
            }
        }

        if (HasCert)
        {
            return (true, "Cloudflare login done (cert.pem found: " + CertLocation + ").");
        }

        return (false, "Login did not finish (exit " + exit + "). cert.pem was not created. Output: " + output.Trim());
    }

    /// <summary>Copies legacy cert.pem / credentials into data\cloudflared (best effort).</summary>
    public static (int Copied, string Detail) CopyLegacyFilesToPortable()
    {
        var copied = 0;
        if (!Directory.Exists(LegacyDir))
        {
            return (0, "Legacy folder not found: " + LegacyDir);
        }

        Directory.CreateDirectory(PortableDir);
        foreach (var file in Directory.GetFiles(LegacyDir))
        {
            var name = Path.GetFileName(file);
            var dest = Path.Combine(PortableDir, name);
            if (File.Exists(dest))
            {
                continue;
            }

            try
            {
                File.Copy(file, dest);
                copied++;
            }
            catch
            {
                // Skip files that cannot be copied.
            }
        }

        return (copied, copied + " file(s) copied from " + LegacyDir + " to data\\cloudflared.");
    }
}

