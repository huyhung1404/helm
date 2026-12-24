using System.Text.Json;

namespace Helm.Tools.ClaudeEnv;

/// <summary>A Claude Code session running on this PC, as it writes itself in ~/.claude/sessions/&lt;pid&gt;.json.</summary>
/// <param name="Started">When its process started (a Windows file time): tells it from a later process with the same id.</param>
public sealed record ClaudeSession(int ProcessId, string Folder, bool InVsCode, long Started = 0)
{
    public static ClaudeSession? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("pid", out var pid) && pid.ValueKind == JsonValueKind.Number && pid.TryGetInt32(out var id)
                   && root.TryGetProperty("cwd", out var cwd) && cwd.ValueKind == JsonValueKind.String
                ? new(id, cwd.GetString()!, root.TryGetProperty("entrypoint", out var e) && e.ValueKind == JsonValueKind.String && e.GetString() == "claude-vscode",
                    root.TryGetProperty("procStart", out var s) && s.ValueKind == JsonValueKind.String && long.TryParse(s.GetString(), out var at) ? at : 0)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the session works in <paramref name="project"/>: that very folder. A session in a folder inside it does not
    /// read the project's settings, so it does not count.
    /// </summary>
    public bool IsIn(string project) => ProjectFolders.Same(Folder, project);
}
