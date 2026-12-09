using System.Diagnostics;

namespace McpPilotUI.Services;

/// <summary>
/// Portable tools live in a "data" folder next to the exe, never installed
/// system-wide and never added to the system PATH:
///   data\node\        - Node.js portable (node.exe)
///   data\cloudflared\ - cloudflared-windows-amd64.exe
///   data\git\         - PortableGit (bin\git.exe, or cmd\git.exe on newer Git)
/// Everything here only resolves paths; downloading lives in PortableToolsService.
/// </summary>
public static class PortableTools
{
    /// <summary>Folder next to the exe that holds portable tools (data\).</summary>
    public static string DataRoot => Path.Combine(AppContext.BaseDirectory, "data");

    public static string NodeDir => Path.Combine(DataRoot, "node");
    public static string CloudflaredDir => Path.Combine(DataRoot, "cloudflared");
    public static string GitDir => Path.Combine(DataRoot, "git");
    public static string DownloadsDir => Path.Combine(DataRoot, "downloads");

    /// <summary>Default MCP repo folder for a new install: data\mcp-server next to the exe.</summary>
    public static string DefaultRepoPath => Path.Combine(DataRoot, "mcp-server");

    public static string NodeExe => Path.Combine(NodeDir, "node.exe");
    public static string CloudflaredExe => Path.Combine(CloudflaredDir, "cloudflared-windows-amd64.exe");

    /// <summary>PortableGit exe: bin\git.exe on classic layouts, cmd\git.exe on Git 2.56+.</summary>
    public static string? GitExe
    {
        get
        {
            var bin = Path.Combine(GitDir, "bin", "git.exe");
            if (File.Exists(bin))
            {
                return bin;
            }

            var cmd = Path.Combine(GitDir, "cmd", "git.exe");
            if (File.Exists(cmd))
            {
                return cmd;
            }

            return null;
        }
    }

    public static bool HasPortableNode => File.Exists(NodeExe);
    public static bool HasPortableCloudflared => File.Exists(CloudflaredExe);
    public static bool HasPortableGit => GitExe is not null;

    /// <summary>Portable node.exe if present, otherwise "node" from PATH.</summary>
    public static string ResolveNodeExe() => HasPortableNode ? NodeExe : "node";

    /// <summary>Portable cloudflared if present, otherwise "cloudflared" from PATH.</summary>
    public static string ResolveCloudflaredExe() => HasPortableCloudflared ? CloudflaredExe : "cloudflared";

    /// <summary>Portable git if present, otherwise "git" from PATH.</summary>
    public static string ResolveGitExe() => GitExe ?? "git";

    /// <summary>Runs "exe --version" and returns the first output line, or null.</summary>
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

            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(outTask, errTask);
            await process.WaitForExitAsync();
            var output = outTask.Result;
            var error = errTask.Result;
            var text = string.IsNullOrWhiteSpace(output) ? error : output;
            return text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault()?.Trim();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Runs a short command and captures stdout+stderr. Returns exit code and output.
    /// Used for git / cloudflared setup commands (clone, tunnel create, ...).
    /// </summary>
    public static async Task<(int ExitCode, string Output)> RunCommandAsync(
        string fileName, string arguments, string workingDirectory,
        Action<string>? onLine = null, int timeoutSeconds = 300)
    {
        var output = new System.Text.StringBuilder();
        var outputLock = new object();
        Process? process = null;
        try
        {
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
            process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    lock (outputLock)
                    {
                        output.AppendLine(e.Data);
                    }

                    onLine?.Invoke(e.Data);
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    lock (outputLock)
                    {
                        output.AppendLine(e.Data);
                    }

                    onLine?.Invoke(e.Data);
                }
            };
            if (!process.Start())
            {
                return (-1, "Could not start " + fileName);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            await process.WaitForExitAsync(cts.Token);
            lock (outputLock)
            {
                return (process.ExitCode, output.ToString());
            }
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Best effort kill on timeout.
            }

            return (-1, "Timed out after " + timeoutSeconds + "s: " + fileName + " " + arguments);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
        finally
        {
            process?.Dispose();
        }
    }
}

