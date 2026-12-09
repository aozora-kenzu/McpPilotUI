using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using McpPilotUI.Models;

namespace McpPilotUI.Services;

/// <summary>
/// A long-running child process (node / cloudflared) whose stdout and
/// stderr lines are forwarded to the UI thread.
/// </summary>
public sealed class ManagedProcess : IDisposable
{
    private Process? _process;

    public bool IsRunning => _process is { HasExited: false };

    public event Action<string>? Exited;

    /// <summary>Starts the process. Returns false when the exe cannot be found.</summary>
    public bool Start(string fileName, string arguments, string workingDirectory, Action<string, string> onLine)
    {
        if (IsRunning)
        {
            return true;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                Dispatcher.UIThread.Post(() => onLine("out", e.Data));
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                Dispatcher.UIThread.Post(() => onLine("err", e.Data));
            }
        };
        process.Exited += (_, _) =>
        {
            if (ReferenceEquals(_process, process))
            {
                _process = null;
                Dispatcher.UIThread.Post(() => Exited?.Invoke(fileName));
            }
        };

        try
        {
            if (!process.Start())
            {
                return false;
            }
        }
        catch
        {
            return false;
        }

        _process = process;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return true;
    }

    /// <summary>
    /// Kills the whole process tree and waits until the process is really
    /// gone (up to 5 s, then one retry). Returns true only when the process
    /// has exited.
    ///
    /// v0.3.4 fix: the old Stop() set _process = null first, swallowed
    /// every Kill exception, and returned immediately without waiting —
    /// so a failed kill left cloudflared/node running in the background
    /// while the app believed it was stopped (and with no handle left to
    /// kill it with). The next Start then spawned a duplicate process.
    /// Callers must check the return value instead of assuming "stopped".
    /// </summary>
    public bool Stop()
    {
        var process = _process;
        _process = null;
        if (process is null)
        {
            return true;
        }

        var exited = false;
        for (var attempt = 0; attempt < 2 && !exited; attempt++)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }

                exited = process.WaitForExit(5000);
            }
            catch
            {
                // Kill can throw when the process exited between the check
                // and the kill; re-check instead of assuming it is gone.
                try
                {
                    exited = process.HasExited;
                }
                catch
                {
                    exited = true;
                }
            }
        }

        if (!exited)
        {
            try
            {
                exited = process.HasExited;
            }
            catch
            {
                exited = true;
            }
        }

        process.Dispose();
        return exited;
    }

    /// <summary>
    /// Kills any remaining processes whose executable is exactly
    /// <paramref name="exePath"/> — e.g. a cloudflared orphaned by an
    /// earlier app run, or one whose Kill failed. Only processes running
    /// that exact exe are touched, never a same-named process from
    /// elsewhere. Returns (killed, stillRunning).
    /// </summary>
    public static (int Killed, int StillRunning) KillProcessesByExePath(string exePath)
    {
        var killed = 0;
        var stillRunning = 0;
        var exeName = Path.GetFileNameWithoutExtension(exePath);
        if (string.IsNullOrWhiteSpace(exeName))
        {
            return (0, 0);
        }

        foreach (var candidate in Process.GetProcessesByName(exeName))
        {
            try
            {
                string? mainModule;
                try
                {
                    mainModule = candidate.MainModule?.FileName;
                }
                catch
                {
                    continue; // Cannot inspect it: leave it alone.
                }

                if (!string.Equals(mainModule, exePath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (candidate.HasExited)
                {
                    continue;
                }

                candidate.Kill(entireProcessTree: true);
                if (candidate.WaitForExit(5000))
                {
                    killed++;
                }
                else
                {
                    stillRunning++;
                }
            }
            catch
            {
                try
                {
                    if (!candidate.HasExited)
                    {
                        stillRunning++;
                    }
                }
                catch
                {
                    // Gone in the meantime.
                }
            }
            finally
            {
                candidate.Dispose();
            }
        }

        return (killed, stillRunning);
    }

    public void Dispose() => Stop();
}

public static class ProcessService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    /// <summary>GET http://127.0.0.1:{port}/health and parses status/tools/roots.</summary>
    public static async Task<McpHealth?> CheckHealthAsync(int port)
    {
        try
        {
            using var response = await Http.GetAsync($"http://127.0.0.1:{port}/health");
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "?" : "?";

            var toolCount = 0;
            if (root.TryGetProperty("tools", out var tools) && tools.ValueKind == JsonValueKind.Array)
            {
                toolCount = tools.GetArrayLength();
            }

            var roots = Array.Empty<string>();
            if (root.TryGetProperty("allowed_roots", out var allowed) && allowed.ValueKind == JsonValueKind.Array)
            {
                roots = allowed.EnumerateArray()
                    .Select(e => e.GetString() ?? string.Empty)
                    .Where(v => v.Length > 0)
                    .ToArray();
            }

            return new McpHealth(status, toolCount, roots);
        }
        catch
        {
            return null;
        }
    }

    private static readonly Regex QuickTunnelUrl =
        new(@"https://[a-z0-9-]+\.trycloudflare\.com", RegexOptions.Compiled);

    /// <summary>Finds the public Quick Tunnel URL inside a cloudflared log line.</summary>
    public static string? ParseQuickTunnelUrl(string line)
    {
        var match = QuickTunnelUrl.Match(line);
        return match.Success ? match.Value : null;
    }
}
