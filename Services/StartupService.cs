using Microsoft.Win32;

namespace McpPilotUI.Services;

/// <summary>
/// "Run on Windows startup" via the HKCU Run registry key. The value
/// points at the current exe path (portable), so moving the app folder is
/// handled by updating the entry on startup when the checkbox is on.
/// Windows-only: every method is a no-op (false) elsewhere and never throws,
/// so a registry failure can never block startup or saving settings.
/// </summary>
public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "McpPilotUI";

    /// <summary>Full path of the running exe (portable — follows the app folder).</summary>
    public static string CurrentExePath() =>
        Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, "McpPilotUI.exe");

    private static string QuotedExePath() => "\"" + CurrentExePath() + "\"";

    /// <summary>
    /// True when the Run entry exists; PathMatches says whether it already
    /// points at this exe (false after the portable folder was moved).
    /// </summary>
    public static (bool Exists, bool PathMatches) ReadState()
    {
        if (!OperatingSystem.IsWindows())
        {
            return (false, false);
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            var value = key?.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(value))
            {
                return (false, false);
            }

            return (true, string.Equals(value.Trim(), QuotedExePath(), StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return (false, false);
        }
    }

    /// <summary>
    /// Called on startup: the checkbox reflects the registry (reality),
    /// not just settings.json. When the entry exists but points at an old
    /// path (portable folder moved) and the setting says startup is on,
    /// the entry is updated to the current exe path. Returns whether
    /// startup is currently enabled.
    /// </summary>
    public static bool SyncOnStartup(bool runOnStartupSetting)
    {
        var (exists, matches) = ReadState();
        if (exists && !matches && runOnStartupSetting)
        {
            SetEnabled(true);
        }

        return exists;
    }

    /// <summary>
    /// Creates the Run entry (enabled) or removes it (disabled).
    /// Returns false when the registry could not be written.
    /// </summary>
    public static bool SetEnabled(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key is null)
            {
                return false;
            }

            if (enabled)
            {
                key.SetValue(ValueName, QuotedExePath(), RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
