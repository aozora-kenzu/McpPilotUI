using CommunityToolkit.Mvvm.ComponentModel;

namespace McpPilotUI.Models;

/// <summary>One prerequisite check shown on the dashboard.</summary>
public sealed record PrereqItem(string Name, string Detail, bool Ok);

/// <summary>One line in the log viewer.</summary>
public sealed record LogEntry(string Time, string Source, string Message);

/// <summary>Parsed result of GET /health on the local MCP server.</summary>
public sealed record McpHealth(string Status, int ToolCount, string[] AllowedRoots);

/// <summary>
/// One portable-tool download in the Setup Wizard (bug 2): file name,
/// total/downloaded bytes, percent, speed and ETA — not just a bare %.
/// </summary>
public sealed partial class DownloadItem : ObservableObject
{
    public DownloadItem(string toolName, string fileName)
    {
        ToolName = toolName;
        _fileName = fileName;
    }

    public string ToolName { get; }

    [ObservableProperty] private string _fileName;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private long _totalBytes;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private long _downloadedBytes;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private double _percent;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private double _speedBytesPerSec;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private double _etaSeconds = -1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DetailText))] private string _status = "Waiting…";

    /// <summary>One-line detail shown under the progress bar, e.g. "12.4 / 36.2 MB (34%) — 1.2 MB/s — ETA 20s".</summary>
    public string DetailText =>
        TotalBytes > 0
            ? $"{FormatBytes(DownloadedBytes)} / {FormatBytes(TotalBytes)} ({Percent:0}%) — {FormatBytes((long)SpeedBytesPerSec)}/s" +
              (EtaSeconds >= 0 ? $" — ETA {FormatTime(EtaSeconds)}" : string.Empty)
            : DownloadedBytes > 0
                ? $"{FormatBytes(DownloadedBytes)} downloaded — {FormatBytes((long)SpeedBytesPerSec)}/s"
                : Status;

    public static string FormatBytes(long bytes) =>
        bytes switch
        {
            < 1024 => bytes + " B",
            < 1024 * 1024 => (bytes / 1024.0).ToString("0.0") + " KB",
            _ => (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB",
        };

    public static string FormatTime(double seconds) =>
        seconds switch
        {
            < 60 => ((int)seconds) + "s",
            _ => ((int)seconds / 60) + "m " + ((int)seconds % 60) + "s",
        };
}

/// <summary>
/// One MCP tool on the Tools page. Default tools are checked and locked;
/// optional tools can be checked by the user (choice saved to settings.json).
/// IsAvailable tells whether the tool is actually present in the server
/// right now; Status explains it in plain words.
/// </summary>
public sealed partial class ToolItem : ObservableObject
{
    public ToolItem(string name, string description, bool isDefault, bool isAvailable, string status)
    {
        Name = name;
        Description = description;
        IsDefault = isDefault;
        IsAvailable = isAvailable;
        Status = status;
        IsSelected = isDefault;
    }

    public string Name { get; }
    public string Description { get; }
    public bool IsDefault { get; }
    public bool IsAvailable { get; }
    public string Status { get; }

    [ObservableProperty] private bool _isSelected;
}


