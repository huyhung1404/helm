using System.Diagnostics;
using System.Text;

namespace Helm.Tools.Deploy;

public sealed record GitResult(int ExitCode, string Output, string Error)
{
    public bool Ok => ExitCode == 0;

    public string Text => Output.Trim();

    public IReadOnlyList<string> Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The last lines of what git said, for a message.</summary>
    public string Said => string.Join(" ", (Error.Length > 0 ? Error : Output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));
}

/// <summary>git in one repository folder.</summary>
public interface IGit
{
    string Folder { get; }

    Task<GitResult> RunAsync(CancellationToken ct, params string[] args);
}

/// <summary><see cref="IGit"/> through git.exe on PATH; output as UTF-8, no prompts (a push that needs a password fails).</summary>
public sealed class ProcessGit(string folder) : IGit
{
    public string Folder { get; } = folder;

    public async Task<GitResult> RunAsync(CancellationToken ct, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("core.quotepath=off");
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        try
        {
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var error = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return new GitResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return new GitResult(-1, "", "git không chạy được: " + e.Message);
        }
    }
}
