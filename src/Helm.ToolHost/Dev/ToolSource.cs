using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Helm.ToolHost.Dev;

/// <summary>
/// A tool's tool.json, next to its projects (tools/&lt;Name&gt;/tool.json): its id and version, and the projects that
/// build it. CI finds the tool of a tag tool/&lt;id&gt;/v&lt;version&gt; by it; its version is the one released.
/// </summary>
public sealed record ToolSource(string Id, string Version, string Windows, string? Android = null, string? Tests = null)
{
    public const string FileName = "tool.json";

    /// <summary>Reads the tool.json of <paramref name="folder"/>; null when there is none.</summary>
    /// <exception cref="ToolPackageException">It does not read.</exception>
    public static ToolSource? Read(string folder)
    {
        var file = Path.Combine(folder, FileName);
        if (!File.Exists(file)) return null;
        try
        {
            var source = JsonSerializer.Deserialize<ToolSource>(File.ReadAllBytes(file), ToolManifest.Json);
            if (source is null || string.IsNullOrEmpty(source.Id) || string.IsNullOrEmpty(source.Version) || string.IsNullOrEmpty(source.Windows))
                throw new ToolPackageException($"{file} needs id, version and windows.");
            return source;
        }
        catch (JsonException ex)
        {
            throw new ToolPackageException($"{file} does not read: {ex.Message}");
        }
    }

    /// <summary>Sets the version in tool.json, keeping the rest of the file as it is.</summary>
    public static void SetVersion(string folder, string version)
    {
        var file = Path.Combine(folder, FileName);
        var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new ToolPackageException($"{file} is not an object.");
        node["version"] = version;
        File.WriteAllText(file, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    /// <summary>The next patch version: 0.3.1 after 0.3.0; 0.3.0 after 0.3.0-preview.2.</summary>
    public static string NextPatch(string version)
    {
        _ = ToolVersion.Parse(version);
        var core = version.Split('-', 2)[0].Split('.');
        if (version.Contains('-')) return string.Join('.', core);
        return $"{core[0]}.{core[1]}.{int.Parse(core[2], System.Globalization.CultureInfo.InvariantCulture) + 1}";
    }
}

/// <summary>Runs a command line tool (git, dotnet) and collects what it prints.</summary>
internal static class ToolProcess
{
    public sealed record Result(int ExitCode, string Output)
    {
        public bool Ok => ExitCode == 0;

        public string LastLines(int count = 8) => string.Join(Environment.NewLine, Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(count));
    }

    public static async Task<Result> RunAsync(string file, string directory, CancellationToken ct, params string[] args)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = directory,
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        // git must never wait for a password or an editor nobody sees.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_EDITOR"] = "true";
        var output = new StringBuilder();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return new Result(-1, $"{file} was not found.");
        }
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
        lock (output) return new Result(process.ExitCode, output.ToString());
    }
}
