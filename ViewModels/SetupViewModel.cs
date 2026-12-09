using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using McpPilotUI.Models;
using McpPilotUI.Services;

namespace McpPilotUI.ViewModels;

/// <summary>
/// Setup Wizard: from zero to a working local MCP, using only portable
/// tools in data\ next to the exe. Steps:
///   0 Tools (check/download Node, cloudflared, Git)
///   1 Repo folder + clone
///   2 .env (domain, roots, port)
///   3 Named Tunnel (manual Cloudflare login in the browser)
///   4 Test (start MCP + /health)
/// </summary>
public partial class SetupViewModel : ObservableObject
{
    private readonly MainViewModel _parent;
    private readonly PortableToolsService _tools = new();
    private readonly SetupService _setup = new();
    private CancellationTokenSource? _cts;

    public SetupViewModel(MainViewModel parent)
    {
        _parent = parent;
        // New installs default to the portable repo (data\mcp-server next to
        // the exe). An existing settings.json keeps its own path instead.
        RepoPath = parent.RepoPath;
        // Bug 3: no personal domain/roots are pre-filled. The user types
        // their own (the UI shows generic placeholders instead).
        Domain = parent.PublicUrl.Replace("https://", string.Empty).TrimEnd('/');
        TunnelName = parent.TunnelName;
        AllowedRoots = string.Empty;
        McpPort = parent.McpPort;
        McpPortText = parent.McpPort.ToString();
        _ = RefreshLoginStatusAsync();
    }

    // --- Wizard state ---
    [ObservableProperty] private int _stepIndex;
    [ObservableProperty] private string _stepTitle = "1. Portable tools";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressText = "Ready.";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private string _doneText = string.Empty;

    // --- Inputs ---
    [ObservableProperty] private string _repoPath = PortableTools.DefaultRepoPath;
    [ObservableProperty] private string _domain = string.Empty;
    [ObservableProperty] private string _tunnelName = string.Empty;
    [ObservableProperty] private bool _useNamedTunnel = true;
    [ObservableProperty] private string _allowedRoots = string.Empty;
    [ObservableProperty] private int _mcpPort = 8787;
    [ObservableProperty] private string _mcpPortText = "8787";

    /// <summary>True when Quick Tunnel is selected (bug 5: Named-only fields hide then).</summary>
    public bool IsQuickTunnel => !UseNamedTunnel;

    partial void OnUseNamedTunnelChanged(bool value) => OnPropertyChanged(nameof(IsQuickTunnel));

    // --- Download details (bug 2): one row per tool with file, size, %, speed, ETA. ---
    [ObservableProperty] private ObservableCollection<DownloadItem> _downloadItems = new();

    // --- Tool status (step 0) ---
    [ObservableProperty] private ObservableCollection<PrereqItem> _toolItems = new();
    [ObservableProperty] private bool _toolsReady;

    // --- 15-tool patch status (applied automatically after cloning) ---
    [ObservableProperty] private string _patchStatusText = "15-tool patch: not applied yet (runs automatically after cloning).";

    // --- Tunnel (step 3) ---
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private bool _tunnelCreated;

    /// <summary>Login status shown on the wizard's tunnel step.</summary>
    [ObservableProperty] private string _loginStatusText = "Not logged in yet";

    /// <summary>
    /// v0.3.5: actually verifies the login with `cloudflared tunnel list`
    /// instead of only checking that cert.pem exists. The old version
    /// said "logged in" whenever the file was there, so pressing
    /// "Check login status" looked like it did nothing.
    /// </summary>
    [RelayCommand]
    private async Task RefreshLoginStatusAsync()
    {
        LoginStatusText = "Checking login status…";
        var (ok, detail) = await CloudflareAuth.CheckLoginAsync(m => Log("Setup", m));
        IsLoggedIn = ok;
        LoginStatusText = detail;
        Log("Setup", detail);
    }

    // --- Log (own list, also mirrored to the Dashboard log) ---
    [ObservableProperty] private ObservableCollection<LogEntry> _setupLog = new();

    public string[] StepNames { get; } =
    {
        "1. Portable tools", "2. Repo folder", "3. .env", "4. Named Tunnel", "5. Test",
    };

    public string DataFolder => PortableTools.DataRoot;

    private void Log(string source, string message)
    {
        var entry = new LogEntry(DateTime.Now.ToString("HH:mm:ss"), source, message);
        void Add()
        {
            SetupLog.Add(entry);
            while (SetupLog.Count > 500)
            {
                SetupLog.RemoveAt(0);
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

    private void SetStep(int index)
    {
        StepIndex = index;
        StepTitle = StepNames[index];
        IsDone = false;
    }

    /// <summary>
    /// Progress reporter for downloads (bug 2): updates the per-file
    /// DownloadItem (file name, size, %, speed, ETA) and the top progress
    /// bar/text, so the user sees what is downloading and how fast.
    /// </summary>
    private IProgress<PortableToolsService.DownloadProgress> ProgressReporter(string toolName)
    {
        var item = DownloadItems.FirstOrDefault(d => d.ToolName == toolName);
        if (item is null)
        {
            item = new DownloadItem(toolName, toolName);
            DownloadItems.Add(item);
        }

        var captured = item;
        return new Progress<PortableToolsService.DownloadProgress>(p =>
        {
            captured.FileName = p.FileName;
            captured.TotalBytes = p.TotalBytes;
            captured.DownloadedBytes = p.DownloadedBytes;
            captured.Percent = p.Percent < 0 ? 0 : p.Percent * 100;
            captured.SpeedBytesPerSec = p.SpeedBytesPerSec;
            captured.EtaSeconds = p.EtaSeconds;
            captured.Status = p.Percent >= 1 ? "Done." : "Downloading…";
            Progress = captured.Percent;
            ProgressText = p.TotalBytes > 0
                ? $"Downloading {p.FileName} — {captured.DetailText}"
                : $"Downloading {p.FileName}…";
        });
    }

    // --- Step 0: check tools ---
    [RelayCommand]
    private async Task CheckToolsAsync()
    {
        IsBusy = true;
        ProgressText = "Checking portable tools in data\\ ...";
        try
        {
            var items = await _tools.CheckAsync();
            ToolItems = new ObservableCollection<PrereqItem>(items);
            ToolsReady = items.All(i => i.Ok);
            await RefreshLoginStatusAsync();
            Log("Setup", "Tool check done: " + items.Count(i => i.Ok) + "/" + items.Count + " ready in data\\.");
            if (!ToolsReady)
            {
                Log("Setup", "Missing tools will be downloaded into data\\ (portable, no system install).");
            }
        }
        finally
        {
            IsBusy = false;
            ProgressText = ToolsReady ? "All portable tools are ready." : "Some tools are missing.";
        }
    }

    // --- Step 0: download missing tools ---
    [RelayCommand]
    private async Task DownloadToolsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        try
        {
            // One detail row per tool (bug 2): file, size, %, speed, ETA.
            if (DownloadItems.Count == 0)
            {
                DownloadItems = new ObservableCollection<DownloadItem>
                {
                    new("Node.js", "—"),
                    new("cloudflared", "—"),
                    new("Git", "—"),
                };
            }

            var (nodeOk, nodeDetail) = await _tools.EnsureNodeAsync(ProgressReporter("Node.js"), m => Log("Setup", m), token);
            Log("Setup", nodeDetail);
            if (!nodeOk)
            {
                ProgressText = "Node.js failed. Press Retry.";
                return;
            }

            Progress = 0;
            var (cfOk, cfDetail) = await _tools.EnsureCloudflaredAsync(ProgressReporter("cloudflared"), m => Log("Setup", m), token);
            Log("Setup", cfDetail);
            if (!cfOk)
            {
                ProgressText = "cloudflared failed. Press Retry.";
                return;
            }

            Progress = 0;
            var (gitOk, gitDetail) = await _tools.EnsureGitAsync(ProgressReporter("Git"), m => Log("Setup", m), token);
            Log("Setup", gitDetail);
            if (!gitOk)
            {
                ProgressText = "Git failed. Press Retry.";
                return;
            }

            Progress = 100;
            ProgressText = "All portable tools are ready.";
            await CheckToolsAsync();
        }
        catch (OperationCanceledException)
        {
            ProgressText = "Download cancelled.";
            Log("Setup", "Download cancelled.");
        }
        catch (Exception ex)
        {
            ProgressText = "Download failed: " + ex.Message;
            Log("Setup", "Download failed: " + ex.Message);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    // --- Step 1: clone repo ---
    [RelayCommand]
    private async Task CloneRepoAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(RepoPath))
        {
            ProgressText = "Pick a repo folder first.";
            return;
        }

        IsBusy = true;
        ProgressText = "Cloning the MCP repo...";
        try
        {
            var (ok, detail) = await _setup.CloneRepoAsync(RepoPath.Trim(), m => Log("Setup", m));
            Log("Setup", detail);
            ProgressText = detail;
            // The 15-tool patch runs automatically inside CloneRepoAsync.
            PatchStatusText = ToolPatchService.IsPatched(RepoPath.Trim())
                ? "15-tool patch: applied (15 tools in src/tools.mjs)."
                : "15-tool patch: not applied — " + detail;
            if (ok)
            {
                SetStep(2);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Folder picker for the repo folder (bug 4).</summary>
    [RelayCommand]
    private async Task PickRepoFolderAsync()
    {
        var picked = await FolderPickerService.PickFolderAsync(RepoPath, "Pick the MCP repo folder");
        if (picked is not null)
        {
            RepoPath = picked;
            Log("Setup", "Repo folder picked: " + picked);
        }
    }

    /// <summary>Folder picker for ALLOWED_ROOTS (bug 4): appends the picked folder.</summary>
    [RelayCommand]
    private async Task PickAllowedRootsAsync()
    {
        var picked = await FolderPickerService.PickFolderAsync(null, "Pick a project folder for ALLOWED_ROOTS");
        if (picked is null)
        {
            return;
        }

        var roots = AllowedRoots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (!roots.Contains(picked, StringComparer.OrdinalIgnoreCase))
        {
            roots.Add(picked);
        }

        AllowedRoots = string.Join(",", roots);
        Log("Setup", "ALLOWED_ROOTS folder picked: " + picked);
    }

    // --- Step 2: write .env + save settings ---
    [RelayCommand]
    private void WriteEnvAndSave()
    {
        if (IsBusy)
        {
            return;
        }

        // Bug 3 + bug 5: Named Tunnel needs a domain, tunnel name and at
        // least one allowed root. Quick Tunnel needs none of those.
        if (UseNamedTunnel && string.IsNullOrWhiteSpace(Domain))
        {
            ProgressText = "Enter your domain first (Named Tunnel needs one).";
            Log("Setup", "Write .env refused: domain is empty.");
            return;
        }

        if (UseNamedTunnel && string.IsNullOrWhiteSpace(TunnelName))
        {
            ProgressText = "Enter a tunnel name first.";
            Log("Setup", "Write .env refused: tunnel name is empty.");
            return;
        }

        if (string.IsNullOrWhiteSpace(AllowedRoots))
        {
            ProgressText = "Pick at least one project folder for ALLOWED_ROOTS (folder button).";
            Log("Setup", "Write .env refused: ALLOWED_ROOTS is empty.");
            return;
        }

        if (!int.TryParse(McpPortText.Trim(), out var parsedPort) || parsedPort < 1 || parsedPort > 65535)
        {
            ProgressText = "MCP port must be a number between 1 and 65535.";
            Log("Setup", "Write .env refused: invalid port.");
            return;
        }

        McpPort = parsedPort;
        McpPortText = parsedPort.ToString();

        var publicUrl = UseNamedTunnel ? "https://" + Domain.Trim().TrimEnd('/') : string.Empty;
        var (ok, detail) = _setup.WriteEnv(RepoPath.Trim(), AllowedRoots, publicUrl, McpPort.ToString());
        Log("Setup", detail);
        ProgressText = detail;
        if (!ok)
        {
            return;
        }

        _parent.RepoPath = RepoPath.Trim();
        _parent.TunnelName = TunnelName.Trim();
        _parent.UseNamedTunnel = UseNamedTunnel;
        _parent.PublicUrl = publicUrl;
        _parent.McpPort = McpPort;
        _parent.McpPortText = McpPort.ToString();
        _parent.SaveSettingsCommand.Execute(null);
        Log("Setup", "Settings saved to settings.json (next to the exe).");
        SetStep(UseNamedTunnel ? 3 : 4);
    }

    // --- Step 3: Cloudflare login (manual, in the browser) ---
    [RelayCommand]
    private async Task CloudflareLoginAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ProgressText = "Waiting for the Cloudflare login in your browser...";
        try
        {
            var (ok, detail) = await _setup.CloudflareLoginAsync(m => Log("Setup", m));
            Log("Setup", detail);
            ProgressText = detail;
            await RefreshLoginStatusAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Step 3: create tunnel + route DNS ---
    [RelayCommand]
    private async Task CreateTunnelAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ProgressText = "Creating the tunnel...";
        try
        {
            var (ok, detail) = await _setup.CreateTunnelAsync(TunnelName.Trim(), Domain.Trim(), m => Log("Setup", m), McpPort);
            Log("Setup", detail);
            ProgressText = detail;
            TunnelCreated = ok;
            if (ok)
            {
                SetStep(4);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Step 4: test — start MCP briefly ONLY to test /health, then stop it ---
    // Bug 6: the Setup Wizard only TESTS. MCP is started here for the
    // /health check and stopped right after, so the Dashboard is the only
    // place that starts MCP for real use.
    [RelayCommand]
    private async Task TestMcpAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ProgressText = "Starting MCP and checking /health...";
        var wasRunning = _parent.IsMcpRunning;
        try
        {
            if (!wasRunning)
            {
                _parent.StartMcpCommand.Execute(null);
                await Task.Delay(3000);
            }

            var (ok, detail) = await _setup.TestHealthAsync(McpPort);
            Log("Setup", detail);
            ProgressText = detail;
            if (ok)
            {
                IsDone = true;
                DoneText = "Test passed — MCP stopped after the test. Start it from the Dashboard.";
                Log("Setup", DoneText);
            }
        }
        finally
        {
            // Always stop the MCP this test started; leave a Dashboard-started
            // MCP alone.
            if (!wasRunning && _parent.IsMcpRunning)
            {
                _parent.StopMcpCommand.Execute(null);
                Log("Setup", "MCP stopped after test — start it from the Dashboard.");
            }

            IsBusy = false;
        }
    }

    // --- Navigation ---
    [RelayCommand]
    private void NextStep()
    {
        if (StepIndex < StepNames.Length - 1)
        {
            SetStep(StepIndex + 1);
        }
    }

    [RelayCommand]
    private void PreviousStep()
    {
        if (StepIndex > 0)
        {
            SetStep(StepIndex - 1);
        }
    }

    [RelayCommand]
    private void CancelDownload()
    {
        _cts?.Cancel();
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(PortableTools.DataRoot);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = PortableTools.DataRoot,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Log("Setup", "Could not open data folder: " + ex.Message);
        }
    }
}


