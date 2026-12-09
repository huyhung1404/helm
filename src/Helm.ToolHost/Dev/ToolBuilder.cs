using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Helm.ToolHost.Dev;

/// <summary>A developer-mode build: whether it worked, its errors, and the entry assembly it made.</summary>
public sealed record ToolBuildResult(bool Ok, IReadOnlyList<string> Errors, TimeSpan Took, string? EntryPath);

/// <summary>Builds a tool's source with the .NET SDK for developer mode (<c>dotnet build -c Debug</c>).</summary>
public static partial class ToolBuilder
{
    /// <summary>
    /// The project that builds the tool for Windows in <paramref name="folder"/> (a .csproj, or the folder of one): the
    /// only .csproj at its top, else the only &lt;…&gt;.Windows project one folder down (tools/&lt;Name&gt;/&lt;Name&gt;.Windows).
    /// </summary>
    /// <returns>The project's full path, or null with <paramref name="problem"/> saying why.</returns>
    public static string? FindProject(string folder, out string? problem)
    {
        problem = null;
        if (File.Exists(folder) && folder.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) return Path.GetFullPath(folder);
        if (!Directory.Exists(folder))
        {
            problem = $"{folder} does not exist.";
            return null;
        }
        // A tool's folder (tools/<Name>/) names the project that builds it in tool.json.
        ToolSource? source;
        try
        {
            source = ToolSource.Read(folder);
        }
        catch (ToolPackageException ex)
        {
            problem = ex.Message;
            return null;
        }
        if (source is not null)
        {
            var named = Path.GetFullPath(Path.Combine(folder, source.Windows));
            if (File.Exists(named)) return named;
            problem = $"{Path.Combine(folder, ToolSource.FileName)} names {source.Windows}, which is not there.";
            return null;
        }
        var top = Directory.GetFiles(folder, "*.csproj");
        if (top.Length == 1) return Path.GetFullPath(top[0]);
        if (top.Length > 1)
        {
            problem = $"{folder} has {top.Length} projects; pick the one that builds the tool.";
            return null;
        }
        var windows = Directory.GetDirectories(folder)
            .SelectMany(d => Directory.GetFiles(d, "*.csproj"))
            .Where(p => Path.GetFileNameWithoutExtension(p).EndsWith(".Windows", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (windows.Count == 1) return Path.GetFullPath(windows[0]);
        problem = windows.Count == 0
            ? $"No project in {folder}: pick the tool's folder (with a .csproj, or a <Name>.Windows project)."
            : $"{folder} has {windows.Count} Windows projects; pick the one that builds the tool.";
        return null;
    }

    /// <summary>The project's assembly name: its &lt;AssemblyName&gt;, else the file name.</summary>
    public static string AssemblyNameOf(string project)
    {
        var match = AssemblyNameTag().Match(File.ReadAllText(project));
        return match.Success && !match.Groups[1].Value.Contains('$') ? match.Groups[1].Value.Trim() : Path.GetFileNameWithoutExtension(project);
    }

    /// <summary>The source files a change of which needs a new build.</summary>
    public static bool IsSource(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Any(p => p is "bin" or "obj" or ".git" or ".vs")) return false;
        var extension = Path.GetExtension(path);
        return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".axaml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".props", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".targets", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Builds <paramref name="project"/> into <paramref name="output"/> (emptied first).</summary>
    public static async Task<ToolBuildResult> BuildAsync(string project, string output, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        Directory.CreateDirectory(output);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(project)!,
        };
        foreach (var arg in new[] { "build", project, "-c", "Debug", "-o", output, "--nologo", "-v", "q", "-clp:NoSummary", "-p:UseAppHost=false" })
            start.ArgumentList.Add(arg);
        // Not the CLI's first-run text, and no telemetry from Helm's builds.
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        var lines = new List<string>();
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new Win32Exception("dotnet did not start.");
        }
        catch (Win32Exception)
        {
            return new ToolBuildResult(false, ["The .NET SDK is not installed (dotnet was not found). Developer mode needs it: https://dot.net"], watch.Elapsed, null);
        }
        using (process)
        {
            process.OutputDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (lines) lines.Add(line); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } line) lock (lines) lines.Add(line); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw;
            }
            var entry = Path.Combine(output, AssemblyNameOf(project) + ".dll");
            if (process.ExitCode == 0 && File.Exists(entry)) return new ToolBuildResult(true, [], watch.Elapsed, entry);
            List<string> all;
            lock (lines) all = [.. lines];
            return new ToolBuildResult(false, Errors(all, process.ExitCode, entry), watch.Elapsed, null);
        }
    }

    /// <summary>The distinct error lines of a build's output, shortest form first; the end of the output when it has none.</summary>
    internal static IReadOnlyList<string> Errors(IReadOnlyList<string> output, int exitCode, string entry)
    {
        var errors = output.Where(l => ErrorLine().IsMatch(l)).Select(Shorten).Distinct(StringComparer.Ordinal).ToList();
        if (errors.Count > 0) return errors;
        if (exitCode == 0) return [$"The build did not make {Path.GetFileName(entry)}."];
        return output.Count == 0 ? [$"dotnet build failed (exit code {exitCode})."] : output.TakeLast(10).ToList();
    }

    // "C:\…\HelloView.axaml.cs(12,5): error CS1002: ; expected [C:\…\Hello.csproj]" → "HelloView.axaml.cs(12,5): error CS1002: ; expected"
    private static string Shorten(string line)
    {
        var text = ProjectSuffix().Replace(line.Trim(), "");
        var paren = text.IndexOf("): ", StringComparison.Ordinal);
        var colon = text.IndexOf(": error", StringComparison.Ordinal);
        var end = paren >= 0 ? paren : colon;
        if (end > 0)
        {
            var path = text[..end];
            var open = path.LastIndexOf('(');
            var file = open > 0 ? path[..open] : path;
            text = Path.GetFileName(file) + text[file.Length..];
        }
        return text;
    }

    [GeneratedRegex(@"<AssemblyName>([^<]+)</AssemblyName>")]
    private static partial Regex AssemblyNameTag();

    [GeneratedRegex(@":\s*error\s+[A-Z]+\d*\s*:|:\s*error\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex ErrorLine();

    [GeneratedRegex(@"\s*\[[^\]]+\.csproj[^\]]*\]\s*$")]
    private static partial Regex ProjectSuffix();
}
