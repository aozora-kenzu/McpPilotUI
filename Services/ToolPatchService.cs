using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace McpPilotUI.Services;

/// <summary>
/// The bundled 15-tool patch for antigravity-gemini-mcp.
///
/// Upstream ships 10 tools. The patch adds the 5 write tools
/// (write_file, edit_file, delete_file, delete_directory, create_directory)
/// and AGENTS.md auto-load in the server instructions, so the server has 15.
///
/// The patch itself lives in Tools/apply-15-tool-patch.mjs, embedded in the
/// exe (see McpPilotUI.csproj). It is run with the portable node from data\,
/// so the app never depends on an external patch file that might be missing.
/// The script is idempotent (re-running it changes nothing when the tools
/// are already there), backs up src/*.mjs to *.bak, and restores them if
/// `node --check` fails. McpPilotUI only applies it; it never edits the
/// server code itself.
/// </summary>
public static class ToolPatchService
{
    /// <summary>The 15 default tools (10 upstream + 5 from the patch).</summary>
    public static readonly (string Name, string Description)[] DefaultTools =
    {
        ("list_projects", "List projects under ALLOWED_ROOTS."),
        ("list_files", "List files and folders inside a project."),
        ("read_file", "Read a file with line numbers."),
        ("search_code", "Search code with ripgrep / grep."),
        ("git_status", "Git branch, modified files, recent commits."),
        ("git_diff", "Git diff of a project."),
        ("run_tests", "Run test / build commands in a project."),
        ("write_plan_file", "Write a .md / .txt plan file."),
        ("write_file", "Create or overwrite a file. (patch)"),
        ("edit_file", "Replace one exact piece of text in a file. (patch)"),
        ("delete_file", "Delete a single file. (patch)"),
        ("delete_directory", "Delete a folder and everything in it. (patch)"),
        ("create_directory", "Create a folder (including parents). (patch)"),
        ("list_antigravity_sessions", "List recent Antigravity sessions."),
        ("read_antigravity_session", "Read an Antigravity conversation."),
    };

    /// <summary>
    /// Optional extra tools bundled via tools/apply-optional-tools-patch.mjs.
    /// Checking/unchecking and clicking "Save &amp; Apply" injects or removes
    /// the selected handlers cleanly in src/tools.mjs (zero npm dependencies).
    /// </summary>
    public static readonly (string Name, string Description)[] OptionalTools =
    {
        ("download_file", "Download a URL into a project folder (max 50 MB)."),
        ("zip_directory", "Archive a folder to a .zip file."),
        ("unzip_file", "Extract a .zip file inside a project."),
        ("sqlite_query", "Run a read-only SQL query on a .db / .sqlite file (Node 22.5+)."),
        ("http_request", "Fetch an HTTP/HTTPS URL and return status, headers, and body."),
        ("git_commit", "Stage and commit changes in a Git repo with a message."),
    };

    private const string ResourceName = "McpPilotUI.tools.apply-15-tool-patch.mjs";
    private const string OptionalResourceName = "McpPilotUI.tools.apply-optional-tools-patch.mjs";

    /// <summary>Which of the 15 default tools are present in the repo's src/tools.mjs.</summary>
    public static HashSet<string> GetPresentTools(string repoPath)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var toolsPath = Path.Combine(repoPath, "src", "tools.mjs");
            if (!File.Exists(toolsPath))
            {
                return found;
            }

            var text = File.ReadAllText(toolsPath);
            foreach (Match m in Regex.Matches(text, @"name:\s*'([a-z_]+)'"))
            {
                found.Add(m.Groups[1].Value);
            }
        }
        catch
        {
            // Unreadable repo: report nothing present.
        }

        return found;
    }

    public static bool IsPatched(string repoPath)
    {
        var present = GetPresentTools(repoPath);
        return new[] { "write_file", "edit_file", "delete_file", "delete_directory", "create_directory" }
            .All(t => present.Contains(t));
    }

    /// <summary>
    /// Applies the bundled 15-tool patch to a repo (default step of the Setup
    /// Wizard). Runs the embedded .mjs script with node (portable first) and
    /// returns the script's JSON result. Returns (false, ...) when node or
    /// the repo is missing — never throws.
    /// </summary>
    public static async Task<(bool Ok, string Detail)> ApplyPatchAsync(string repoPath, Action<string>? log = null)
    {
        if (!Directory.Exists(Path.Combine(repoPath, "src")) ||
            !File.Exists(Path.Combine(repoPath, "src", "tools.mjs")))
        {
            return (false, "15-tool patch skipped: src/tools.mjs not found in " + repoPath);
        }

        if (IsPatched(repoPath))
        {
            return (true, "15-tool patch already applied (15 tools found). Nothing changed.");
        }

        string script;
        try
        {
            using var stream = typeof(ToolPatchService).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
            {
                return (false, "15-tool patch failed: embedded patch script not found in the exe.");
            }

            using var reader = new StreamReader(stream);
            script = await reader.ReadToEndAsync();
        }
        catch (Exception ex)
        {
            return (false, "15-tool patch failed: could not read the embedded patch script: " + ex.Message);
        }

        var nodeExe = PortableTools.ResolveNodeExe();
        log?.Invoke("Applying the bundled 15-tool patch (write/edit/delete/create + AGENTS.md)...");
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = nodeExe,
                Arguments = "- \"" + repoPath + "\"",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var process = new Process { StartInfo = startInfo };
            process.Start();
            await process.StandardInput.WriteAsync(script);
            process.StandardInput.Close();
            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(outTask, errTask);
            await process.WaitForExitAsync();
            var output = outTask.Result;
            var error = errTask.Result;
            var line = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var ok = root.TryGetProperty("changed", out var c) && c.GetBoolean()
                    || root.TryGetProperty("alreadyPatched", out var a) && a.GetBoolean();
                var detail = root.TryGetProperty("detail", out var d) ? d.GetString() ?? "" : line;
                var count = root.TryGetProperty("toolsCount", out var n) ? n.GetInt32() : 0;
                log?.Invoke(detail);
                return (ok, detail + (count > 0 ? " Tools in src/tools.mjs: " + count + "." : string.Empty));
            }
            catch
            {
                return (false, "15-tool patch failed (exit " + process.ExitCode + "). Output: " + (output + error).Trim());
            }
        }
        catch (Exception ex)
        {
            return (false, "15-tool patch failed: could not start node (" + nodeExe + "): " + ex.Message);
        }
    }

    /// <summary>
    /// Applies or removes the selected optional tools in src/tools.mjs using the
    /// embedded apply-optional-tools-patch.mjs script. Passing an empty list
    /// cleanly removes all previously injected optional tools.
    /// </summary>
    public static async Task<(bool Ok, string Detail)> ApplyOptionalToolsPatchAsync(
        string repoPath,
        IEnumerable<string> enabledTools,
        Action<string>? log = null)
    {
        if (!Directory.Exists(Path.Combine(repoPath, "src")) ||
            !File.Exists(Path.Combine(repoPath, "src", "tools.mjs")))
        {
            return (false, "Optional tools patch skipped: src/tools.mjs not found in " + repoPath);
        }

        string script;
        try
        {
            using var stream = typeof(ToolPatchService).Assembly.GetManifestResourceStream(OptionalResourceName);
            if (stream is null)
            {
                return (false, "Optional tools patch failed: embedded patch script not found in the exe.");
            }

            using var reader = new StreamReader(stream);
            script = await reader.ReadToEndAsync();
        }
        catch (Exception ex)
        {
            return (false, "Optional tools patch failed: could not read embedded script: " + ex.Message);
        }

        var listArg = string.Join(",", enabledTools.Distinct(StringComparer.Ordinal));
        var nodeExe = PortableTools.ResolveNodeExe();
        log?.Invoke(string.IsNullOrEmpty(listArg)
            ? "Removing optional tools from src/tools.mjs..."
            : "Applying optional tools (" + listArg + ") to src/tools.mjs...");

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = nodeExe,
                Arguments = "- \"" + repoPath + "\" \"" + listArg + "\"",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var process = new Process { StartInfo = startInfo };
            process.Start();
            await process.StandardInput.WriteAsync(script);
            process.StandardInput.Close();
            var outTask = process.StandardOutput.ReadToEndAsync();
            var errTask = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(outTask, errTask);
            await process.WaitForExitAsync();
            var output = outTask.Result;
            var error = errTask.Result;
            var line = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var ok = root.TryGetProperty("ok", out var o) && o.GetBoolean();
                var detail = root.TryGetProperty("detail", out var d) ? d.GetString() ?? line : line;
                log?.Invoke(detail);
                return (ok, detail);
            }
            catch
            {
                return (false, "Optional tools patch failed (exit " + process.ExitCode + "). Output: " + (output + error).Trim());
            }
        }
        catch (Exception ex)
        {
            return (false, "Optional tools patch failed: could not start node (" + nodeExe + "): " + ex.Message);
        }
    }
}
