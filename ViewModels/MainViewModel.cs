using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using McpPilotUI.Models;
using McpPilotUI.Services;
using McpPilotUI.Views;

namespace McpPilotUI.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly ManagedProcess _mcp = new();
    private readonly ManagedProcess _tunnel = new();
    private readonly DispatcherTimer _healthTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private AppSettings _settings = SettingsService.Load();

    private static readonly IBrush RedBrush = new SolidColorBrush(Color.Parse("#e06c75"));
    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#98c379"));
    private static readonly IBrush YellowBrush = new SolidColorBrush(Color.Parse("#e5c07b"));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#61afef"));

    // --- Status ---
    [ObservableProperty] private string _mcpStatusText = "Stopped";
    [ObservableProperty] private IBrush _mcpStatusBrush = RedBrush;
    [ObservableProperty] private string _tunnelStatusText = "Stopped";
    [ObservableProperty] private IBrush _tunnelStatusBrush = RedBrush;
    // v0.3.1 (bug 3 + bug 7): no personal URL is hard-coded anymore. The
    // URL is always derived from the saved settings (RefreshTunnelUrl) —
    // a fresh install shows a placeholder until the user enters a domain.
    [ObservableProperty] private string _tunnelUrl = string.Empty;
    [ObservableProperty] private string _healthText = "Health: unknown";
    [ObservableProperty] private string _allowedRootsText = "Allowed roots: unknown";
    [ObservableProperty] private bool _isMcpRunning;
    [ObservableProperty] private bool _isTunnelRunning;
    [ObservableProperty] private bool _isBusy;

    /// <summary>
    /// Plain-words warning shown on the Dashboard (bug 8): when the tunnel
    /// runs but MCP is stopped, the tunnel answers 503 — say so here
    /// instead of letting the user discover a raw 503 in the browser.
    /// </summary>
    [ObservableProperty] private string _tunnelWarningText = string.Empty;

    /// <summary>True when TunnelWarningText has something to show.</summary>
    public bool HasTunnelWarning => !string.IsNullOrWhiteSpace(TunnelWarningText);

    // --- Cloudflare login (visible on the Dashboard, not hidden in the wizard) ---
    [ObservableProperty] private bool _isCloudflareLoggedIn;
    [ObservableProperty] private string _cloudflareLoginText = "Not logged in yet";

    // --- MCP AUTH (Dashboard, v0.3.5): always censored on screen. ---
    [ObservableProperty] private string _authSecretMasked = "Not available — start MCP first.";
    [ObservableProperty] private bool _authSecretAvailable;

    // --- Cloudflare API token (Settings, v0.3.5): stored only in settings.json. ---
    [ObservableProperty] private string _cloudflareApiToken = string.Empty;
    [ObservableProperty] private string _cloudflareAccountId = string.Empty;
    [ObservableProperty] private string _cloudflareZoneId = string.Empty;

    // --- Pages ---
    [ObservableProperty] private bool _isDashboardPage = true;
    [ObservableProperty] private bool _isSettingsPage;
    [ObservableProperty] private bool _isLogPage;
    [ObservableProperty] private bool _isAboutPage;
    [ObservableProperty] private bool _isSetupPage;
    [ObservableProperty] private bool _isToolsPage;

    /// <summary>Setup Wizard (portable tools in data\, clone, .env, tunnel, test).</summary>
    public SetupViewModel Setup { get; private set; } = null!;

    // --- Settings (portable, saved to settings.json next to the exe) ---
    [ObservableProperty] private string _repoPath = PortableTools.DefaultRepoPath;
    [ObservableProperty] private string _tunnelName = string.Empty;
    [ObservableProperty] private bool _useNamedTunnel = true;
    [ObservableProperty] private string _publicUrl = string.Empty;
    [ObservableProperty] private int _mcpPort = 8787;
    [ObservableProperty] private string _mcpPortText = "8787";
    [ObservableProperty] private string _locationMode = "Portable";
    [ObservableProperty] private string _cloudflaredMode = "Auto";

    // --- System tray & Windows startup (v0.3.5) ---
    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private bool _showTrayIcon = true;
    [ObservableProperty] private bool _runOnStartup;

    /// <summary>Application title and version read from the assembly metadata.</summary>
    public string AppVersionText => $"McpPilotUI {AppVersionTag}";

    /// <summary>Short version tag, e.g. "v0.3.3".</summary>
    public string AppVersionTag => AppUpdateService.GetCurrentVersionTag();

    /// <summary>Portable app directory (next to McpPilotUI.exe).</summary>
    public string AppFolderPath => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>Portable data directory (data\ next to McpPilotUI.exe).</summary>
    public string DataFolderPath => PortableTools.DataRoot;

    // --- App self-update (About page + startup badge/banner) ---
    [ObservableProperty] private string _updateStatusText = $"Current version {AppUpdateService.GetCurrentVersionTag()} · Check GitHub Releases for updates";
    [ObservableProperty] private bool _isCheckingUpdate;
    [ObservableProperty] private bool _isDownloadingUpdate;
    [ObservableProperty] private double _updateProgress;
    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private bool _isUpdateBannerDismissed;
    [ObservableProperty] private string _latestVersionTag = string.Empty;
    [ObservableProperty] private string? _latestDownloadUrl;
    [ObservableProperty] private string _latestReleaseUrl = AppUpdateService.LatestReleasePageUrl;

    public bool CanUpdateAndRestart => IsUpdateAvailable && !string.IsNullOrWhiteSpace(LatestDownloadUrl) && !IsDownloadingUpdate;

    public bool IsUpdateBannerVisible => IsUpdateAvailable && !IsUpdateBannerDismissed;

    public string UpdateBannerText => string.IsNullOrWhiteSpace(LatestVersionTag)
        ? "A new version of McpPilotUI is available."
        : $"McpPilotUI {LatestVersionTag} is available (current {AppVersionTag}).";

    partial void OnIsUpdateAvailableChanged(bool value)
    {
        OnPropertyChanged(nameof(CanUpdateAndRestart));
        OnPropertyChanged(nameof(IsUpdateBannerVisible));
    }

    partial void OnIsUpdateBannerDismissedChanged(bool value) => OnPropertyChanged(nameof(IsUpdateBannerVisible));
    partial void OnLatestVersionTagChanged(string value) => OnPropertyChanged(nameof(UpdateBannerText));
    partial void OnLatestDownloadUrlChanged(string? value) => OnPropertyChanged(nameof(CanUpdateAndRestart));
    partial void OnIsDownloadingUpdateChanged(bool value) => OnPropertyChanged(nameof(CanUpdateAndRestart));

    /// <summary>Human-readable location mode for the Settings page.</summary>
    public string LocationModeText => LocationMode == "Legacy"
        ? "Legacy — absolute paths on C:\\ (repo C:\\mcp\\..., cloudflared %USERPROFILE%\\.cloudflared)"
        : "Portable — everything under data\\ next to the exe (works from a flash disk / external drive)";

    // --- .env editor (bug 3: no personal folder/URL as the default) ---
    [ObservableProperty] private string _envAllowedRoots = string.Empty;
    [ObservableProperty] private string _envPublicUrl = string.Empty;
    [ObservableProperty] private string _envPort = "8787";

    // --- Lists ---
    [ObservableProperty] private ObservableCollection<PrereqItem> _prereqs = new();
    [ObservableProperty] private ObservableCollection<LogEntry> _logEntries = new();
    [ObservableProperty] private ObservableCollection<ToolItem> _defaultToolItems = new();
    [ObservableProperty] private ObservableCollection<ToolItem> _optionalToolItems = new();

    // --- Toast ---
    [ObservableProperty] private string _toastText = string.Empty;
    [ObservableProperty] private bool _isToastVisible;

    public MainViewModel()
    {
        RepoPath = _settings.RepoPath;
        TunnelName = _settings.TunnelName;
        UseNamedTunnel = _settings.UseNamedTunnel;
        PublicUrl = _settings.PublicUrl;
        McpPort = _settings.McpPort;
        McpPortText = _settings.McpPort.ToString();
        LocationMode = _settings.LocationMode;
        CloudflaredMode = _settings.CloudflaredMode;
        CloudflareApiToken = _settings.CloudflareApiToken;
        CloudflareAccountId = _settings.CloudflareAccountId;
        CloudflareZoneId = _settings.CloudflareZoneId;
        MinimizeToTray = _settings.MinimizeToTray;
        ShowTrayIcon = _settings.ShowTrayIcon;
        // The startup checkbox reflects the registry (reality), not just
        // settings.json — and a moved portable folder gets its Run entry
        // updated to the current exe path (StartupService).
        RunOnStartup = StartupService.SyncOnStartup(_settings.RunOnStartup);

        Setup = new SetupViewModel(this);
        RefreshTunnelUrl();
        UpdateTunnelWarning();

        _healthTimer.Tick += async (_, _) => await RefreshHealthAsync();
        _healthTimer.Start();

        _toastTimer.Tick += (_, _) => IsToastVisible = false;

        _mcp.Exited += _ => Dispatcher.UIThread.Post(() =>
        {
            IsMcpRunning = false;
            McpStatusText = "Stopped";
            McpStatusBrush = RedBrush;
            UpdateTunnelWarning();
            AppendLog("MCP", "MCP server process exited.");
        });
        _tunnel.Exited += _ => Dispatcher.UIThread.Post(() =>
        {
            IsTunnelRunning = false;
            TunnelStatusText = "Stopped";
            TunnelStatusBrush = RedBrush;
            RefreshTunnelUrl();
            AppendLog("Tunnel", "Cloudflare Tunnel process exited.");
        });

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        LoadEnv();
        await RefreshCloudflareLoginAsync();
        RefreshAuthSecret();
        RefreshTools();
        await CheckPrereqsAsync();
        await RefreshHealthAsync();
        AppendLog("App", "McpPilotUI started. Config is portable (settings.json next to the exe).");
        _ = CheckAppUpdateSilentAsync();
    }

    /// <summary>
    /// Derives the Dashboard URL from the saved settings (bug 7): the
    /// tunnel always follows the domain the user entered in the Setup
    /// Wizard / Settings, never a hard-coded default. Called after loading
    /// settings, after every save, and when the tunnel mode changes.
    /// </summary>
    public void RefreshTunnelUrl()
    {
        if (IsTunnelRunning && !UseNamedTunnel)
        {
            return; // Quick Tunnel URL comes from the tunnel log, keep it.
        }

        TunnelUrl = UseNamedTunnel
            ? string.IsNullOrWhiteSpace(PublicUrl)
                ? "Set a domain in Setup / Settings first, then start the tunnel."
                : $"{PublicUrl.TrimEnd('/')}/mcp"
            : "Quick Tunnel — start the tunnel to get a trycloudflare.com URL.";
        UpdateTunnelWarning();
    }

    partial void OnUseNamedTunnelChanged(bool value) => RefreshTunnelUrl();

    /// <summary>Plain-words 503 explainer for the Dashboard (bug 8).</summary>
    private void UpdateTunnelWarning()
    {
        TunnelWarningText = IsTunnelRunning && !IsMcpRunning
            ? "Tunnel is running but MCP is stopped — the tunnel will answer 503 until MCP starts. Start MCP first."
            : !IsMcpRunning && !IsTunnelRunning
                ? "MCP and Tunnel are stopped — start MCP first, then the Tunnel."
                : string.Empty;
        OnPropertyChanged(nameof(HasTunnelWarning));
    }

    // --- Navigation ---

    [RelayCommand]
    private void Navigate(string page)
    {
        IsDashboardPage = page == "Dashboard";
        IsSettingsPage = page == "Settings";
        IsLogPage = page == "Log";
        IsAboutPage = page == "About";
        IsSetupPage = page == "Setup";
        IsToolsPage = page == "Tools";
        if (IsSettingsPage)
        {
            LoadEnv();
        }

        if (IsToolsPage)
        {
            RefreshTools();
        }
    }

    // --- Cloudflare login (Dashboard + Setup Wizard) ---

    /// <summary>
    /// v0.3.5: actually verifies the login instead of only checking that
    /// cert.pem exists. The old version said "logged in" whenever the file
    /// was there, even with a stale/expired certificate — the button looked
    /// like it did nothing because the text never changed.
    /// </summary>
    [RelayCommand]
    private async Task RefreshCloudflareLoginAsync()
    {
        if (IsBusy)
        {
            return;
        }

        CloudflareLoginText = "Checking login status…";
        var (ok, detail) = await CloudflareAuth.CheckLoginAsync(m => AppendLog("Cloudflare", m));
        IsCloudflareLoggedIn = ok;
        CloudflareLoginText = detail;
        AppendLog("Cloudflare", detail);
        ShowToast(ok ? "Cloudflare login verified." : "Cloudflare login check: " + detail);
    }

    // --- MCP AUTH (Dashboard, v0.3.5) ---

    /// <summary>
    /// The full secret, kept only in memory for the Copy button. It is
    /// never assigned to a bindable property, never logged, and never
    /// written to settings.json — the Dashboard only ever shows the
    /// censored text in AuthSecretMasked.
    /// </summary>
    private string? _mcpAuthSecret;

    /// <summary>
    /// Reads the AUTH secret from the MCP repo and updates the Dashboard
    /// display. The display is ALWAYS partially censored — first 5 and
    /// last 5 characters, middle replaced with bullets — and there is no
    /// show button, so a screenshot never leaks the middle of the secret.
    /// </summary>
    private void RefreshAuthSecret()
    {
        _mcpAuthSecret = CloudflareAuth.TryReadMcpAuthSecret(RepoPath);
        if (_mcpAuthSecret is null)
        {
            AuthSecretAvailable = false;
            AuthSecretMasked = "Not available — start MCP first (the secret is created when the server starts).";
            return;
        }

        AuthSecretAvailable = true;
        AuthSecretMasked = MaskAuthSecret(_mcpAuthSecret);
    }

    /// <summary>
    /// Shows the first 5 and last 5 characters of the secret, with the
    /// middle replaced by bullets. Short secrets are fully censored.
    /// </summary>
    private static string MaskAuthSecret(string secret) =>
        secret.Length <= 10
            ? new string('•', secret.Length)
            : secret[..5] + new string('•', 10) + secret[^5..];

    /// <summary>Copies the FULL (uncensored) AUTH secret to the clipboard.</summary>
    [RelayCommand]
    private async Task CopyAuthSecretAsync()
    {
        if (_mcpAuthSecret is null)
        {
            RefreshAuthSecret();
        }

        if (_mcpAuthSecret is null)
        {
            ShowToast("AUTH not available — start MCP first.");
            AppendLog("App", "Copy AUTH refused: no AUTH secret found (start MCP first).");
            return;
        }

        var topLevel = TopLevel.GetTopLevel(
            Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null);
        if (topLevel?.Clipboard is null)
        {
            ShowToast("Clipboard is not available.");
            return;
        }

        await topLevel.Clipboard.SetTextAsync(_mcpAuthSecret);
        AppendLog("App", "AUTH copied to clipboard.");
        ShowToast("AUTH copied.");
    }

    // --- Delete Cloudflare settings (v0.3.5) ---

    /// <summary>
    /// Deletes the Cloudflare settings: stops the tunnel, then (with an API
    /// token) deletes the tunnel in Zero Trust and the DNS record via the
    /// Cloudflare API, then deletes the local files in data\cloudflared.
    /// Without a token only the local files are deleted and the user is
    /// warned to delete the tunnel + DNS record in the Cloudflare dashboard
    /// themselves — otherwise the next tunnel with the same name may route
    /// to the old tunnel (Cloudflare Error 1033).
    /// </summary>
    [RelayCommand]
    private async Task DeleteCloudflaredSettingsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var owner = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;
        var confirmed = await Views.ConfirmDialog.ShowAsync(owner,
            "Delete Cloudflare settings?",
            "This stops the tunnel and deletes data\\cloudflared\\config.yml, the tunnel credentials (*.json) and cert.pem.\n\n" +
            "With an API token + Account ID + Zone ID in Settings it also deletes the tunnel in Cloudflare Zero Trust and the DNS record for your domain.\n\n" +
            "Without a token you must delete the tunnel and the DNS record in the Cloudflare dashboard yourself.",
            "Delete settings");
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (IsTunnelRunning)
            {
                AppendLog("Cloudflare", "Stopping the tunnel before deleting its settings...");
                await StopTunnelAsync();
                if (IsTunnelRunning)
                {
                    ShowToast("Tunnel is still running — delete cancelled.");
                    AppendLog("Cloudflare", "Delete cancelled: the tunnel could not be stopped.");
                    return;
                }
            }

            // Read the tunnel ID + domain BEFORE deleting the local files.
            var hasInfo = CloudflareAuth.TryGetPortableTunnelInfo(out var tunnelId, out var domain);
            var hasToken = !string.IsNullOrWhiteSpace(CloudflareApiToken) &&
                !string.IsNullOrWhiteSpace(CloudflareAccountId) &&
                !string.IsNullOrWhiteSpace(CloudflareZoneId);
            if (hasToken)
            {
                var token = CloudflareApiToken.Trim();
                if (hasInfo && tunnelId is not null)
                {
                    var (ok, detail) = await CloudflareApi.DeleteTunnelAsync(token, CloudflareAccountId.Trim(), tunnelId);
                    AppendLog("Cloudflare", detail);
                    if (!ok)
                    {
                        ShowToast("Tunnel delete via API failed — local files will still be deleted. See the log.");
                    }
                }
                else
                {
                    AppendLog("Cloudflare", "No tunnel ID in data\\cloudflared\\config.yml — skipping the tunnel delete in Cloudflare (delete it in Zero Trust if it still exists).");
                }

                if (!string.IsNullOrWhiteSpace(domain))
                {
                    var (ok, detail, _) = await CloudflareApi.DeleteDnsRecordsAsync(token, CloudflareZoneId.Trim(), domain);
                    AppendLog("Cloudflare", detail);
                    if (!ok)
                    {
                        ShowToast("DNS delete via API failed — local files will still be deleted. See the log.");
                    }
                }
            }
            else
            {
                AppendLog("Cloudflare", "No API token / Account ID / Zone ID in Settings — the tunnel in Cloudflare Zero Trust and the DNS record were NOT deleted in Cloudflare. Delete them in the Cloudflare dashboard, otherwise the next tunnel with the same name may route to the old tunnel (Cloudflare Error 1033).");
            }

            var (deleted, files) = CloudflareAuth.DeleteLocalCloudflaredSettings();
            AppendLog("Cloudflare", deleted > 0
                ? $"Deleted {deleted} Cloudflare setting file(s) from data\\cloudflared: {string.Join(", ", files)}."
                : "No Cloudflare setting files found in data\\cloudflared — nothing to delete locally.");
            await RefreshCloudflareLoginAsync();
            await CheckPrereqsAsync();
            RefreshTunnelUrl();
            ShowToast(deleted > 0 ? "Cloudflare settings deleted." : "No Cloudflare settings found to delete.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoginCloudflareAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            AppendLog("Cloudflare", "Starting Cloudflare login (browser will open)...");
            var (ok, detail) = await CloudflareAuth.LoginAsync(m => AppendLog("Cloudflare", m));
            await RefreshCloudflareLoginAsync();
            AppendLog("Cloudflare", detail);
            ShowToast(ok ? "Cloudflare login done." : "Cloudflare login did not finish.");
            await CheckPrereqsAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Tools page: 15 default tools + optional checkboxes ---

    [RelayCommand]
    private void RefreshTools()
    {
        var present = ToolPatchService.GetPresentTools(RepoPath);
        DefaultToolItems = new ObservableCollection<ToolItem>(
            ToolPatchService.DefaultTools.Select(t => new ToolItem(
                t.Name, t.Description, isDefault: true,
                isAvailable: present.Contains(t.Name),
                status: present.Contains(t.Name)
                    ? "Available in the server"
                    : "Not in the server yet — apply the 15-tool patch below")));
        OptionalToolItems = new ObservableCollection<ToolItem>(
            ToolPatchService.OptionalTools.Select(t => new ToolItem(
                t.Name, t.Description, isDefault: false,
                isAvailable: present.Contains(t.Name),
                status: present.Contains(t.Name)
                    ? "Available in the server"
                    : "Not enabled in the server — check and click Save & Apply")
            {
                IsSelected = _settings.OptionalTools.Contains(t.Name) || present.Contains(t.Name),
            }));
    }

    [RelayCommand]
    private async Task ApplyPatchAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var (ok, detail) = await ToolPatchService.ApplyPatchAsync(RepoPath, m => AppendLog("Patch", m));
            AppendLog("Patch", detail);
            ShowToast(ok ? "15-tool patch applied." : "15-tool patch: " + detail);
            RefreshTools();
            await RefreshHealthAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveToolsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var selected = OptionalToolItems.Where(t => t.IsSelected).Select(t => t.Name).ToList();
            _settings.OptionalTools = selected;
            SettingsService.Save(_settings);

            var (ok, detail) = await ToolPatchService.ApplyOptionalToolsPatchAsync(
                RepoPath, selected, m => AppendLog("Patch", m));
            AppendLog("Patch", detail);
            RefreshTools();
            await RefreshHealthAsync();

            if (ok)
            {
                ShowToast(IsMcpRunning
                    ? "Optional tools applied. Restart MCP to load them."
                    : "Optional tools saved and applied.");
            }
            else
            {
                ShowToast("Saved to settings, but patch failed: " + detail);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Location mode: portable (data\) vs legacy (C:\) ---

    [RelayCommand]
    private void UsePortableLocation()
    {
        LocationMode = "Portable";
        CloudflaredMode = "Auto";
        RepoPath = PortableTools.DefaultRepoPath;
        OnPropertyChanged(nameof(LocationModeText));
        SaveSettings();
        AppendLog("App", "Location mode: Portable (repo " + RepoPath + "). Files are NOT moved — use \"Migrate to portable\" to copy them.");
        ShowToast("Portable locations selected.");
    }

    [RelayCommand]
    private void UseLegacyLocation()
    {
        LocationMode = "Legacy";
        CloudflaredMode = "Legacy";
        RepoPath = @"C:\mcp\antigravity-gemini-mcp";
        OnPropertyChanged(nameof(LocationModeText));
        SaveSettings();
        AppendLog("App", "Location mode: Legacy (repo C:\\mcp\\antigravity-gemini-mcp, cloudflared %USERPROFILE%\\.cloudflared).");
        ShowToast("Legacy locations selected.");
    }

    [RelayCommand]
    private async Task MigrateToPortableAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var (ok, detail) = await Task.Run(() =>
                PortableMigration.MigrateToPortable(_settings, m => AppendLog("Migrate", m)));
            RepoPath = _settings.RepoPath;
            LocationMode = _settings.LocationMode;
            CloudflaredMode = _settings.CloudflaredMode;
            OnPropertyChanged(nameof(LocationModeText));
            AppendLog("Migrate", detail);
            ShowToast(ok ? "Moved to portable mode." : "Migration failed.");
            await CheckPrereqsAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Prerequisites ---

    [RelayCommand]
    private async Task CheckPrereqsAsync()
    {
        IsBusy = true;
        try
        {
            var items = new List<PrereqItem>();

            // Portable tools in data\ first, system PATH as fallback.
            var nodeExe = PortableTools.ResolveNodeExe();
            var nodeVersion = await PortableTools.GetVersionAsync(nodeExe);
            items.Add(new PrereqItem("Node.js", nodeVersion is not null ? $"{nodeVersion} ({nodeExe})" : "not found (portable data\\node, or PATH)", nodeVersion is not null));

            var cloudflaredExe = PortableTools.ResolveCloudflaredExe();
            var cloudflaredVersion = await PortableTools.GetVersionAsync(cloudflaredExe);
            items.Add(new PrereqItem("cloudflared", cloudflaredVersion is not null ? $"{cloudflaredVersion} ({cloudflaredExe})" : "not found (portable data\\cloudflared, or PATH)", cloudflaredVersion is not null));

            var gitExe = PortableTools.ResolveGitExe();
            var gitVersion = await PortableTools.GetVersionAsync(gitExe);
            items.Add(new PrereqItem("Git", gitVersion is not null ? $"{gitVersion} ({gitExe})" : "not found (portable data\\git, or PATH)", gitVersion is not null));

            var repoExists = Directory.Exists(RepoPath);
            items.Add(new PrereqItem("MCP repo folder", repoExists ? RepoPath : $"missing: {RepoPath}", repoExists));

            var serverPath = Path.Combine(RepoPath, "src", "server.mjs");
            var serverExists = File.Exists(serverPath);
            items.Add(new PrereqItem("MCP server (src/server.mjs)", serverExists ? serverPath : $"missing: {serverPath}", serverExists));

            var envPath = Path.Combine(RepoPath, ".env");
            var envExists = File.Exists(envPath);
            items.Add(new PrereqItem("MCP .env", envExists ? envPath : $"missing: {envPath}", envExists));

            // Bug 8 (clarification): green ONLY when config.yml exists AND
            // the credentials file it points at exists. A config alone, or
            // a config pointing at a missing <uuid>.json, stays red.
            var (configOk, configDetail) = CloudflareAuth.ValidateConfig(CloudflaredMode);
            items.Add(new PrereqItem("Cloudflared config (Named Tunnel)", configDetail, configOk));

            items.Add(new PrereqItem("Cloudflare login (cert.pem)",
                CloudflareAuth.HasCert ? CloudflareAuth.CertLocation : "not logged in — use the Login Cloudflare button",
                CloudflareAuth.HasCert));

            Prereqs = new ObservableCollection<PrereqItem>(items);
            AppendLog("App", $"Prerequisite check done: {items.Count(i => i.Ok)}/{items.Count} OK.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- MCP server ---

    [RelayCommand]
    private async Task StartMcpAsync()
    {
        if (IsMcpRunning)
        {
            return;
        }

        if (!File.Exists(Path.Combine(RepoPath, "src", "server.mjs")))
        {
            ShowToast("server.mjs not found. Check the repo path in Settings.");
            AppendLog("MCP", "Start refused: src/server.mjs not found.");
            return;
        }

        AppendLog("MCP", $"Starting node src/server.mjs in {RepoPath} (port {McpPort})...");
        var started = _mcp.Start(PortableTools.ResolveNodeExe(), "src/server.mjs", RepoPath, (kind, line) =>
            AppendLog(kind == "err" ? "MCP!" : "MCP", line));
        if (!started)
        {
            ShowToast("Failed to start node. Is Node.js installed?");
            AppendLog("MCP", "Failed to start node process.");
            return;
        }

        IsMcpRunning = true;
        McpStatusText = "Running — starting...";
        McpStatusBrush = YellowBrush;

        await Task.Delay(2000);
        await RefreshHealthAsync();
        RefreshAuthSecret();
        UpdateTunnelWarning();
        ShowToast("MCP server started.");
    }

    [RelayCommand]
    private async Task StopMcpAsync()
    {
        if (!IsMcpRunning)
        {
            return;
        }

        // v0.3.4: Stop() waits for the real exit and reports it.
        var mcpStopped = await Task.Run(() => _mcp.Stop());
        if (!mcpStopped)
        {
            AppendLog("MCP", "WARNING: node did not exit after Stop — it may still be running. Check Task Manager.");
        }

        IsMcpRunning = false;
        McpStatusText = "Stopped";
        McpStatusBrush = RedBrush;
        HealthText = "Health: unreachable — MCP is stopped. Start MCP from the Dashboard.";
        UpdateTunnelWarning();
        AppendLog("MCP", "MCP server stopped.");
        ShowToast("MCP server stopped.");
        await Task.CompletedTask;
    }

    /// <summary>Restart MCP (bug 9): stop, then start again, with clear status.</summary>
    [RelayCommand]
    private async Task RestartMcpAsync()
    {
        if (IsBusy)
        {
            return;
        }

        AppendLog("MCP", "Restarting MCP server...");
        McpStatusText = "Restarting...";
        McpStatusBrush = YellowBrush;
        if (IsMcpRunning)
        {
            await StopMcpAsync();
            await Task.Delay(500);
        }

        await StartMcpAsync();
        AppendLog("MCP", "MCP restart requested.");
    }

    // --- Cloudflare Tunnel ---

    [RelayCommand]
    private async Task StartTunnelAsync()
    {
        if (IsTunnelRunning)
        {
            return;
        }

        if (!IsMcpRunning)
        {
            ShowToast("Start the MCP server first, otherwise the tunnel returns 502.");
            AppendLog("Tunnel", "Start refused: MCP server is not running.");
            return;
        }

        // v0.3.4: a cloudflared from an earlier app session may still be
        // running (closing the app window leaves the tunnel running by
        // design). Starting another one would leave two tunnels connected;
        // stop the stray first.
        var (strayKilled, _) = await Task.Run(() => ManagedProcess.KillProcessesByExePath(PortableTools.ResolveCloudflaredExe()));
        if (strayKilled > 0)
        {
            AppendLog("Tunnel", $"Stopped {strayKilled} stray cloudflared process(es) from an earlier session before starting.");
        }

        string args;
        if (UseNamedTunnel)
        {
            // --config points at data\cloudflared\config.yml in Portable mode,
            // or the legacy config when the user chose Legacy locations.
            args = CloudflareAuth.ConfigArgs(CloudflaredMode) + $"tunnel run \"{TunnelName}\"";
            TunnelUrl = $"{PublicUrl.TrimEnd('/')}/mcp";
            AppendLog("Tunnel", $"Starting Named Tunnel '{TunnelName}' ({PublicUrl})...");
        }
        else
        {
            args = $"tunnel --url http://127.0.0.1:{McpPort}";
            AppendLog("Tunnel", $"Starting Quick Tunnel to http://127.0.0.1:{McpPort}...");
        }

        var started = _tunnel.Start(PortableTools.ResolveCloudflaredExe(), args, RepoPath, (kind, line) =>
        {
            AppendLog(kind == "err" ? "Tunnel!" : "Tunnel", line);
            if (!UseNamedTunnel)
            {
                var url = ProcessService.ParseQuickTunnelUrl(line);
                if (url is not null)
                {
                    TunnelUrl = $"{url}/mcp";
                    TunnelStatusText = $"Running — {url}";
                }
            }
        });
        if (!started)
        {
            ShowToast("Failed to start cloudflared. Is it installed?");
            AppendLog("Tunnel", "Failed to start cloudflared process.");
            return;
        }

        IsTunnelRunning = true;
        TunnelStatusText = UseNamedTunnel ? $"Running — {PublicUrl}" : "Running — waiting for URL...";
        TunnelStatusBrush = GreenBrush;
        UpdateTunnelWarning();
        ShowToast("Cloudflare Tunnel started.");
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task StopTunnelAsync()
    {
        if (!IsTunnelRunning)
        {
            return;
        }

        // v0.3.4: Stop() now waits for the real exit and reports it.
        // If the kill failed, sweep for stray cloudflared processes
        // running the app's own exe before claiming it stopped — the old
        // code logged "stopped" unconditionally while cloudflared could
        // still be running in the background.
        var stopped = await Task.Run(() => _tunnel.Stop());
        if (!stopped)
        {
            var cloudflaredExe = PortableTools.ResolveCloudflaredExe();
            var (killed, remaining) = await Task.Run(() => ManagedProcess.KillProcessesByExePath(cloudflaredExe));
            stopped = remaining == 0;
            AppendLog("Tunnel", stopped
                ? $"Cloudflare Tunnel did not exit on Kill; cleaned up {killed} stray cloudflared process(es)."
                : $"WARNING: cloudflared is still running ({remaining} process(es) could not be stopped). " +
                  "Close it from Task Manager, or restart the app and try Stop again.");
        }

        if (!stopped)
        {
            TunnelStatusText = "Stop failed — still running";
            TunnelStatusBrush = YellowBrush;
            ShowToast("Could not stop cloudflared — it is still running.");
            await Task.CompletedTask;
            return;
        }

        IsTunnelRunning = false;
        TunnelStatusText = "Stopped";
        TunnelStatusBrush = RedBrush;
        RefreshTunnelUrl();
        AppendLog("Tunnel", "Cloudflare Tunnel stopped.");
        ShowToast("Cloudflare Tunnel stopped.");
        await Task.CompletedTask;
    }

    // --- Health / status ---

    [RelayCommand]
    private async Task RefreshStatusAsync()
    {
        await RefreshCloudflareLoginAsync();
        RefreshAuthSecret();
        await CheckPrereqsAsync();
        await RefreshHealthAsync();
    }

    private async Task RefreshHealthAsync()
    {
        var health = await ProcessService.CheckHealthAsync(McpPort);
        if (health is null)
        {
            if (IsMcpRunning)
            {
                McpStatusText = "Running — no health response yet";
                McpStatusBrush = YellowBrush;
            }
            else
            {
                McpStatusText = "Stopped";
                McpStatusBrush = RedBrush;
            }

            // Bug 8: say WHY it is unreachable instead of a bare "unreachable".
            HealthText = IsMcpRunning
                ? "Health: unreachable — MCP is starting or not answering yet."
                : "Health: unreachable — MCP is stopped. Start MCP from the Dashboard.";
            UpdateTunnelWarning();
            return;
        }

        IsMcpRunning = true;
        McpStatusText = "Running — healthy";
        McpStatusBrush = GreenBrush;
        HealthText = $"Health: {health.Status} — {health.ToolCount} tools";
        AllowedRootsText = health.AllowedRoots.Length == 0
            ? "Allowed roots: (none)"
            : $"Allowed roots: {string.Join(", ", health.AllowedRoots)}";
        UpdateTunnelWarning();
    }

    // --- .env editor ---

    private string EnvPath => Path.Combine(RepoPath, ".env");

    private void LoadEnv()
    {
        // Bug 3: fallbacks are empty, not someone's personal folder/URL.
        EnvAllowedRoots = EnvFile.Get(EnvPath, "ALLOWED_ROOTS", string.Empty);
        EnvPublicUrl = EnvFile.Get(EnvPath, "PUBLIC_BASE_URL", string.Empty);
        EnvPort = EnvFile.Get(EnvPath, "PORT", "8787");
    }

    [RelayCommand]
    private void ReloadEnv()
    {
        LoadEnv();
        ShowToast(".env reloaded.");
    }

    [RelayCommand]
    private void SaveEnv()
    {
        if (!Directory.Exists(RepoPath))
        {
            ShowToast("Repo folder not found. Check the repo path in Settings.");
            return;
        }

        EnvFile.Set(EnvPath, "ALLOWED_ROOTS", EnvAllowedRoots.Trim());
        EnvFile.Set(EnvPath, "PUBLIC_BASE_URL", EnvPublicUrl.Trim());
        EnvFile.Set(EnvPath, "PORT", EnvPort.Trim());

        if (int.TryParse(EnvPort.Trim(), out var port) && port is >= 1 and <= 65535)
        {
            McpPort = port;
            McpPortText = port.ToString();
        }

        // Bug 7: a changed PUBLIC_BASE_URL must reach the Dashboard at once.
        if (!string.IsNullOrWhiteSpace(EnvPublicUrl))
        {
            PublicUrl = EnvPublicUrl.Trim();
        }

        RefreshTunnelUrl();
        AppendLog("App", $".env saved (ALLOWED_ROOTS={EnvAllowedRoots.Trim()}, PORT={EnvPort.Trim()}).");
        ShowToast(IsMcpRunning ? ".env saved. Restart MCP to apply." : ".env saved.");
    }

    // --- App settings ---

    [RelayCommand]
    private void SaveSettings()
    {
        if (!int.TryParse(McpPortText.Trim(), out var parsedPort) || parsedPort < 1 || parsedPort > 65535)
        {
            ShowToast("MCP port must be a number between 1 and 65535.");
            return;
        }

        McpPort = parsedPort;
        McpPortText = parsedPort.ToString();

        var disk = SettingsService.Load();
        _settings = new AppSettings
        {
            RepoPath = RepoPath.Trim(),
            TunnelName = TunnelName.Trim(),
            UseNamedTunnel = UseNamedTunnel,
            PublicUrl = PublicUrl.Trim(),
            McpPort = McpPort,
            LocationMode = LocationMode,
            CloudflaredMode = CloudflaredMode,
            OptionalTools = _settings.OptionalTools,
            CloudflareApiToken = CloudflareApiToken.Trim(),
            CloudflareAccountId = CloudflareAccountId.Trim(),
            CloudflareZoneId = CloudflareZoneId.Trim(),
            MinimizeToTray = MinimizeToTray,
            ShowTrayIcon = ShowTrayIcon,
            RunOnStartup = RunOnStartup,
            WindowWidth = disk.WindowWidth,
            WindowHeight = disk.WindowHeight,
            WindowX = disk.WindowX,
            WindowY = disk.WindowY,
            WindowMaximized = disk.WindowMaximized,
        };
        SettingsService.Save(_settings);
        OnPropertyChanged(nameof(LocationModeText));
        // v0.3.5: apply the Windows startup checkbox immediately — create
        // or remove the Run registry entry pointing at this exe.
        if (OperatingSystem.IsWindows() && RunOnStartup && !StartupService.SetEnabled(true))
        {
            AppendLog("App", "WARNING: could not write the Windows startup entry (registry). Startup will not be enabled.");
            ShowToast("Settings saved, but the Windows startup entry could not be written.");
        }
        else if (OperatingSystem.IsWindows() && !RunOnStartup)
        {
            StartupService.SetEnabled(false);
        }

        // Bug 7: the Dashboard URL follows the saved domain immediately.
        RefreshTunnelUrl();
        AppendLog("App", "Settings saved to settings.json (next to the exe).");
        ShowToast("Settings saved.");
    }

    // --- Links / clipboard / folders ---

    [RelayCommand]
    private void OpenHealth()
    {
        // Bug 8: never open a tunnel /health that can only answer 503 —
        // warn first when the tunnel runs but MCP is stopped.
        if (IsTunnelRunning && !IsMcpRunning)
        {
            ShowToast("Tunnel is running but MCP is stopped — /health would return 503. Start MCP first.");
            AppendLog("App", "Open /health refused: tunnel running, MCP stopped (would be 503).");
            return;
        }

        string url;
        if (IsTunnelRunning && UseNamedTunnel && !string.IsNullOrWhiteSpace(PublicUrl))
        {
            url = $"{PublicUrl.TrimEnd('/')}/health";
        }
        else if (IsTunnelRunning && !UseNamedTunnel &&
                 TunnelUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                 TunnelUrl.EndsWith("/mcp", StringComparison.OrdinalIgnoreCase))
        {
            url = TunnelUrl[..^4] + "/health";
        }
        else
        {
            url = $"http://127.0.0.1:{McpPort}/health";
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open browser: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task CopyUrlAsync()
    {
        var topLevel = TopLevel.GetTopLevel(
            Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null);
        if (topLevel?.Clipboard is null)
        {
            ShowToast("Clipboard is not available.");
            return;
        }

        await topLevel.Clipboard.SetTextAsync(TunnelUrl);
        ShowToast("MCP URL copied.");
    }

    [RelayCommand]
    private void OpenRepoFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = RepoPath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open folder: {ex.Message}");
        }
    }

    /// <summary>Folder picker for the repo path (bug 4) — no manual typing needed.</summary>
    [RelayCommand]
    private async Task PickRepoFolderAsync()
    {
        var picked = await FolderPickerService.PickFolderAsync(RepoPath, "Pick the MCP repo folder");
        if (picked is not null)
        {
            RepoPath = picked;
            AppendLog("App", "Repo folder picked: " + picked);
        }
    }

    /// <summary>Folder picker for ALLOWED_ROOTS (bug 4): appends the picked folder to the list.</summary>
    [RelayCommand]
    private async Task PickEnvRootsAsync()
    {
        var picked = await FolderPickerService.PickFolderAsync(null, "Pick a project folder for ALLOWED_ROOTS");
        if (picked is null)
        {
            return;
        }

        var roots = EnvAllowedRoots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (!roots.Contains(picked, StringComparer.OrdinalIgnoreCase))
        {
            roots.Add(picked);
        }

        EnvAllowedRoots = string.Join(",", roots);
        AppendLog("App", "ALLOWED_ROOTS folder picked: " + picked);
    }

    private async Task CheckAppUpdateSilentAsync()
    {
        if (IsCheckingUpdate || IsDownloadingUpdate)
        {
            return;
        }

        try
        {
            var result = await AppUpdateService.CheckForUpdateAsync();
            if (!result.Success || !result.UpdateAvailable)
            {
                return;
            }

            LatestVersionTag = result.LatestVersion;
            LatestDownloadUrl = result.DownloadUrl;
            LatestReleaseUrl = result.ReleaseUrl ?? AppUpdateService.LatestReleasePageUrl;
            UpdateStatusText = result.Message;
            IsUpdateBannerDismissed = false;
            IsUpdateAvailable = true;
            AppendLog("Update", result.Message);
            ShowToast($"Update {result.LatestVersion} available — open About to update.");
        }
        catch
        {
            // Silent check: stay quiet when offline or rate-limited.
        }
    }

    [RelayCommand]
    private void DismissUpdateBanner() => IsUpdateBannerDismissed = true;

    [RelayCommand]
    private async Task CheckAppUpdateAsync()
    {
        if (IsCheckingUpdate || IsDownloadingUpdate)
        {
            return;
        }

        IsCheckingUpdate = true;
        UpdateStatusText = "Checking GitHub Releases for updates...";
        try
        {
            var result = await AppUpdateService.CheckForUpdateAsync();
            LatestVersionTag = result.LatestVersion;
            LatestDownloadUrl = result.DownloadUrl;
            LatestReleaseUrl = result.ReleaseUrl ?? AppUpdateService.LatestReleasePageUrl;
            UpdateStatusText = result.Message;
            if (result.UpdateAvailable)
            {
                IsUpdateBannerDismissed = false;
            }

            IsUpdateAvailable = result.UpdateAvailable;
            AppendLog("Update", result.Message);
            if (!result.Success)
            {
                ShowToast("Update check failed.");
            }
            else if (result.UpdateAvailable)
            {
                ShowToast($"Update {result.LatestVersion} available.");
            }
            else
            {
                ShowToast("McpPilotUI is up to date.");
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    [RelayCommand]
    private async Task UpdateAndRestartAsync()
    {
        if (IsDownloadingUpdate || string.IsNullOrWhiteSpace(LatestDownloadUrl))
        {
            return;
        }

        IsDownloadingUpdate = true;
        UpdateProgress = 0;
        UpdateStatusText = $"Downloading McpPilotUI {LatestVersionTag}...";
        try
        {
            var progress = new Progress<double>(pct =>
            {
                UpdateProgress = pct;
                UpdateStatusText = $"Downloading McpPilotUI {LatestVersionTag}... {pct:0}%";
            });

            var (ok, msg) = await AppUpdateService.DownloadAndScheduleRestartAsync(
                LatestDownloadUrl, LatestVersionTag, progress);
            UpdateStatusText = msg;
            AppendLog("Update", msg);
            if (!ok)
            {
                ShowToast(msg);
                return;
            }

            ShowToast("Restarting to apply update...");
            await Task.Delay(400);
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown(0);
            }
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open link: {ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }

            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast($"Could not open folder: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ClearLog()
    {
        LogEntries.Clear();
        AppendLog("App", "Log cleared.");
    }

    // --- Helpers ---

    private void AppendLog(string source, string message)
    {
        var entry = new LogEntry(DateTime.Now.ToString("HH:mm:ss"), source, message);
        void Add()
        {
            LogEntries.Add(entry);
            while (LogEntries.Count > 500)
            {
                LogEntries.RemoveAt(0);
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Add();
        }
        else
        {
            Dispatcher.UIThread.Post(Add);
        }
    }

    private void ShowToast(string message)
    {
        ToastText = message;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private bool _trayMinimizeToastShown;

    /// <summary>
    /// Called when the window is minimized to the tray (v0.3.5). Shows the
    /// "still running in the tray" toast only the first time per session,
    /// so the user learns where the app went. Returns true on that first
    /// time (the window waits a moment so the toast can be read).
    /// </summary>
    public bool TryNotifyMinimizedToTray()
    {
        if (_trayMinimizeToastShown)
        {
            return false;
        }

        _trayMinimizeToastShown = true;
        AppendLog("App", "McpPilotUI minimized to the system tray — MCP and Tunnel keep running. Double-click the tray icon (or right-click > Show) to bring it back.");
        ShowToast("Minimized to tray — MCP and Tunnel keep running.");
        return true;
    }
}


