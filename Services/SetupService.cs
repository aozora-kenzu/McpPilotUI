namespace McpPilotUI.Services;

/// <summary>
/// The from-zero setup steps after the portable tools are ready:
/// clone the MCP repo, write .env, help with the Named Tunnel (login is
/// manual in the browser — Cloudflare credentials are never stored here),
/// and test the MCP server. All paths come from the user / settings.
/// </summary>
public sealed class SetupService
{
    // Repo source, kept in parts (see PortableToolsService).
    private const string RepoUrl = "https:" + "//github.com/tamekuniz/antigravity-gemini-mcp.git";

    /// <summary>Certificate location (portable data\cloudflared first, legacy second).</summary>
    public string CloudflaredCertPath =>
        File.Exists(CloudflareAuth.PortableCertPath) ? CloudflareAuth.PortableCertPath : CloudflareAuth.LegacyCertPath;

    public bool HasCloudflaredCert => CloudflareAuth.HasCert;

    /// <summary>Clones the MCP repo with portable git. Returns (ok, detail).</summary>
    public async Task<(bool Ok, string Detail)> CloneRepoAsync(string repoPath, Action<string> log)
    {
        var git = PortableTools.ResolveGitExe();
        if (Directory.Exists(Path.Combine(repoPath, ".git")))
        {
            // Already cloned: still make sure the 15-tool patch is applied
            // (default). The patch is idempotent, so this changes nothing
            // when the tools are already there.
            var (patchOk, patchDetail) = await ToolPatchService.ApplyPatchAsync(repoPath, log);
            return (patchOk, "Repo already cloned at " + repoPath + " (.git found). " + patchDetail);
        }

        if (Directory.Exists(repoPath) && Directory.EnumerateFileSystemEntries(repoPath).Any())
        {
            return (false, "Folder " + repoPath + " already exists and is not empty. Pick an empty folder or use the existing repo.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(repoPath) ?? repoPath);
        var parent = Path.GetDirectoryName(repoPath) ?? repoPath;
        var folder = Path.GetFileName(repoPath);
        log("Cloning the MCP repo (this can take a minute)...");
        var (exit, output) = await PortableTools.RunCommandAsync(
            git, "clone " + RepoUrl + " \"" + folder + "\"", parent, log, timeoutSeconds: 600);
        if (exit != 0)
        {
            return (false, "git clone failed (exit " + exit + "). " + output.Trim());
        }

        if (!File.Exists(Path.Combine(repoPath, "src", "server.mjs")))
        {
            return (false, "Clone finished but src/server.mjs was not found in " + repoPath);
        }

        // Default step: apply the bundled 15-tool patch (idempotent).
        var (freshPatchOk, freshPatchDetail) = await ToolPatchService.ApplyPatchAsync(repoPath, log);
        return (freshPatchOk, "Repo cloned to " + repoPath + ". " + freshPatchDetail);
    }

    /// <summary>Writes ALLOWED_ROOTS / PUBLIC_BASE_URL / PORT into repo .env (other lines kept).</summary>
    public (bool Ok, string Detail) WriteEnv(string repoPath, string allowedRoots, string publicUrl, string port)
    {
        try
        {
            if (!Directory.Exists(repoPath))
            {
                return (false, "Repo folder not found: " + repoPath);
            }

            var envPath = Path.Combine(repoPath, ".env");
            EnvFile.Set(envPath, "ALLOWED_ROOTS", allowedRoots.Trim());
            EnvFile.Set(envPath, "PUBLIC_BASE_URL", publicUrl.Trim());
            EnvFile.Set(envPath, "PORT", port.Trim());
            EnvFile.Set(envPath, "HOST", "127.0.0.1");
            return (true, ".env written at " + envPath);
        }
        catch (Exception ex)
        {
            return (false, ".env write failed: " + ex.Message);
        }
    }

    /// <summary>
    /// The 15-tool patch is bundled in the app (Tools/apply-15-tool-patch.mjs,
    /// embedded in the exe) — no external patch file is needed anymore.
    /// This helper is kept for the Tools page: it reports whether the patch
    /// is already applied to a repo.
    /// </summary>
    public bool IsPatchApplied(string repoPath) => ToolPatchService.IsPatched(repoPath);

    /// <summary>Starts "cloudflared tunnel login" — it opens the browser for the user to log in.</summary>
    public Task<(bool Ok, string Detail)> CloudflareLoginAsync(Action<string> log) =>
        CloudflareAuth.LoginAsync(log);

    /// <summary>
    /// Creates a Named Tunnel and routes DNS to the domain, using the portable
    /// config in data\cloudflared. After `tunnel create`, the credentials
    /// file is located (portable first, legacy second) and config.yml is
    /// written so it points at the portable copy.
    ///
    /// v0.3.1 fix (bug 8): the old code returned SUCCESS even when the
    /// credentials file was not found ("created and routed... Credentials
    /// file not found"), so config.yml was never written and `tunnel run`
    /// could never work — /health through the tunnel then 503s. Now the
    /// credentials file AND the written config.yml are verified; when
    /// either is missing the step FAILS with a clear error + the
    /// cloudflared output, and the user can press Retry. Nothing is
    /// claimed as "created" until config.yml + credentials both exist.
    ///
    /// v0.3.4 fix: DNS is routed by tunnel ID, not by name (see above),
    /// and the routed ID is verified against the created/reused ID — a
    /// mismatch now FAILS loudly instead of silently routing the domain
    /// to an old duplicate tunnel (Error 1033).
    /// </summary>
    public async Task<(bool Ok, string Detail)> CreateTunnelAsync(string tunnelName, string domain, Action<string> log, int mcpPort = 8787)
    {
        var cloudflared = PortableTools.ResolveCloudflaredExe();
        if (!HasCloudflaredCert)
        {
            return (false, "Not logged in to Cloudflare yet. Run the login step first.");
        }

        if (string.IsNullOrWhiteSpace(tunnelName) || string.IsNullOrWhiteSpace(domain))
        {
            return (false, "Tunnel name and domain are required for a Named Tunnel.");
        }

        var startedAt = DateTime.UtcNow;
        log("Creating tunnel '" + tunnelName + "'...");
        var (exit, output) = await PortableTools.RunCommandAsync(
            cloudflared, CloudflareAuth.ConfigArgs("Portable") + "tunnel create \"" + tunnelName + "\"",
            PortableTools.DataRoot, log, timeoutSeconds: 300);
        var combined = output ?? string.Empty;
        var tunnelId = CloudflareAuth.ParseTunnelId(combined);
        var reused = false;
        if (exit != 0 && !combined.Contains("already exists", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "tunnel create failed (exit " + exit + "). Output: " + combined.Trim());
        }

        if (exit != 0)
        {
            reused = true;
            log("Tunnel '" + tunnelName + "' already exists, reusing it.");
            // `tunnel create` writes no credentials file for an existing
            // tunnel — resolve its ID from the tunnel list instead.
            tunnelId = await CloudflareAuth.GetTunnelIdFromListAsync(tunnelName, m => log(m));
            if (tunnelId is null)
            {
                return (false,
                    "Tunnel '" + tunnelName + "' already exists, but its ID could not be resolved — " +
                    "there may be several tunnels with that name in the Cloudflare account. " +
                    "Delete the duplicate tunnels in Cloudflare Zero Trust > Networks > Tunnels " +
                    "(keep only the newest one), then press Retry — or create the tunnel with a new, unique name.");
            }
        }

        if (string.IsNullOrWhiteSpace(tunnelId))
        {
            return (false,
                "tunnel create finished but no tunnel ID was found in its output, so DNS cannot be routed safely. " +
                "Press Retry, or delete the tunnel in the Cloudflare dashboard and create it again.");
        }

        // v0.3.4 fix: route DNS by tunnel ID, not by name. The old code
        // routed by name even though the new tunnel's ID was already
        // parsed above — with a duplicate name in the account, cloudflared
        // resolved the name to the OLDEST tunnel, so local.myzone.id was
        // routed to a dead tunnel and /health answered Cloudflare Error
        // 1033 while the new tunnel was actually connected.
        log("Routing DNS " + domain + " to tunnel '" + tunnelName + "' (" + tunnelId + ")...");
        var (exit2, output2) = await PortableTools.RunCommandAsync(
            cloudflared, CloudflareAuth.ConfigArgs("Portable") + "tunnel route dns \"" + tunnelId + "\" \"" + domain + "\"",
            PortableTools.DataRoot, log, timeoutSeconds: 300);
        if (exit2 != 0)
        {
            return (false, "tunnel route dns failed (exit " + exit2 + "). Output: " + (output2 ?? string.Empty).Trim());
        }

        // Verify the route actually landed on the tunnel we just created /
        // reused — cloudflared reports the routed tunnel ID in its output.
        var routedId = CloudflareAuth.ParseTunnelId(output2 ?? string.Empty);
        if (routedId is not null && !string.Equals(routedId, tunnelId, StringComparison.OrdinalIgnoreCase))
        {
            return (false,
                "DNS for " + domain + " was routed to a DIFFERENT tunnel (" + routedId + ") than the one just " +
                (reused ? "reused" : "created") + " (" + tunnelId + "). There are duplicate tunnels named '" + tunnelName +
                "' in the Cloudflare account. Delete the old duplicates in Cloudflare Zero Trust > Networks > Tunnels, " +
                "delete the DNS record for " + domain + ", then press Retry.");
        }

        // Locate the credentials file: by tunnel ID first, then the newest
        // *.json created during this step, then the single-candidate fallback.
        var creds = CloudflareAuth.FindCredentialsFile(tunnelName, tunnelId)
            ?? CloudflareAuth.FindNewestCredentialsFile(startedAt)
            ?? CloudflareAuth.FindCredentialsFile(tunnelName);
        if (creds is null)
        {
            return (false,
                "Tunnel '" + tunnelName + "' was " + (reused ? "reused" : "created") + " and DNS was routed to " + domain +
                ", BUT the tunnel credentials file (<tunnel-id>.json) was not found in data\\cloudflared or %USERPROFILE%\\.cloudflared, " +
                "so config.yml was NOT written and `tunnel run` cannot start. " +
                "Check the cloudflared output above, then press Retry — or delete the tunnel in the Cloudflare dashboard and create it again, " +
                "or copy the <tunnel-id>.json file into data\\cloudflared and press Retry.");
        }

        if (creds.StartsWith(CloudflareAuth.LegacyDir, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var dest = Path.Combine(CloudflareAuth.PortableDir, Path.GetFileName(creds));
                File.Copy(creds, dest, overwrite: true);
                creds = dest;
                log("Tunnel credentials copied to data\\cloudflared.");
            }
            catch (Exception ex)
            {
                log("Could not copy tunnel credentials to data\\cloudflared: " + ex.Message);
            }
        }

        var configPath = CloudflareAuth.WriteTunnelConfig(tunnelName, domain, mcpPort, creds, "Portable", tunnelId);
        var (valid, validDetail) = CloudflareAuth.ValidateConfig("Portable", domain, tunnelId, mcpPort);
        if (!valid)
        {
            return (false, "Tunnel created and routed, but the written config is not valid: " + validDetail + ". Press Retry.");
        }

        return (true, "Tunnel '" + tunnelName + "' (" + tunnelId + ") " + (reused ? "reused" : "created") + " and routed to " + domain +
            ". Config verified: " + configPath + " (ingress " + domain + " -> http://127.0.0.1:" + mcpPort + ").");
    }

    /// <summary>Checks /health on the local MCP port.</summary>
    public async Task<(bool Ok, string Detail)> TestHealthAsync(int port)
    {
        var health = await ProcessService.CheckHealthAsync(port);
        if (health is null)
        {
            return (false, "No /health response on port " + port + ". Is the MCP server running?");
        }

        return (true, "MCP healthy: " + health.Status + " — " + health.ToolCount + " tools. Roots: " + string.Join(", ", health.AllowedRoots));
    }
}


