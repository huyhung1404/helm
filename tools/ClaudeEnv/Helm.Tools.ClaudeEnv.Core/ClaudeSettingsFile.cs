using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// The "env" part of a Claude Code settings file (~/.claude/settings.json, or a project's .claude/settings.local.json).
/// Everything else in the file stays. A file that cannot be read as JSON is never written.
/// </summary>
public sealed class ClaudeSettingsFile(string path)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Path { get; } = path;

    public static ClaudeSettingsFile ForProject(string folder) =>
        new(System.IO.Path.Combine(folder, ".claude", "settings.local.json"));

    /// <summary>The variables in the file now (none when there is no file).</summary>
    public IReadOnlyDictionary<string, string> ReadEnv() =>
        (Load()["env"] as JsonObject)?.ToDictionary(p => p.Key, p => p.Value?.ToString() ?? "") ?? new Dictionary<string, string>();

    /// <summary>Takes the managed variables out, sets <paramref name="values"/>; keeps the file before it as .bak.</summary>
    public void Apply(IReadOnlyDictionary<string, string> values, IReadOnlySet<string> managed)
    {
        var root = Load();
        if (root["env"] is { } found and not JsonObject)
            throw new InvalidDataException($"\"env\" trong {Path} không phải là một object ({found.GetValueKind()}).");

        var env = root["env"] as JsonObject ?? new JsonObject();
        foreach (var key in managed) env.Remove(key);
        foreach (var (key, value) in values) env[key] = value;
        if (env.Count == 0) root.Remove("env");
        else if (env.Parent is null) root["env"] = env;

        if (root.Count == 0 && !File.Exists(Path)) return;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temp = Path + ".helm-tmp";
        File.WriteAllText(temp, root.ToJsonString(Format));
        // One step, so Claude Code (which watches the file) never reads half of it.
        if (File.Exists(Path)) File.Replace(temp, Path, Path + ".bak");
        else File.Move(temp, Path);
    }

    private JsonObject Load()
    {
        if (!File.Exists(Path)) return new JsonObject();
        var text = File.ReadAllText(Path);
        if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
        try
        {
            return JsonNode.Parse(text) as JsonObject ?? throw new InvalidDataException($"{Path} không phải là một object JSON.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{Path} không phải JSON hợp lệ, Helm không sửa gì.", e);
        }
    }
}
