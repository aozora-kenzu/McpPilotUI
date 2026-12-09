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
            Dispatcher.UIThread.Post(() => Exited?.Invoke(fileName));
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

    public void Stop()
    {
        var process = _process;
        _process = null;
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Already gone.
        }

        process.Dispose();
    }

    public void Dispose() => Stop();
}

public static class ProcessService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    /// <summary>Checks whether a command is on PATH (runs "where &lt;exe&gt;").</summary>
    public static async Task<(bool Ok, string Detail)> CheckToolAsync(string exe)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c where {exe}",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return (false, "could not run where");
            }

            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                return (false, "not found in PATH");
            }

            var firstLine = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? exe;
            return (true, firstLine);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Returns the version string of "exe --version", or null.</summary>
    public static async Task<string?> GetVersionAsync(string exe)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var text = string.IsNullOrWhiteSpace(output) ? error : output;
            return text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        }
        catch
        {
            return null;
        }
    }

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
