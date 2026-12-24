using System.Text.Json;
using System.Text.RegularExpressions;

namespace Helm.Tools.ClaudeEnv;

/// <summary>The projects Claude Code knows on this PC (~/.claude.json), and the same folder written in several ways.</summary>
public static partial class ProjectFolders
{
    /// <summary>"c:/Project/Helm/" → "C:\Project\Helm".</summary>
    public static string Normal(string folder)
    {
        var path = folder.Replace('/', '\\').TrimEnd('\\');
        return path.Length >= 2 && path[1] == ':' ? char.ToUpperInvariant(path[0]) + path[1..] : path;
    }

    public static bool Same(string a, string b) => string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The folders in ~/.claude.json's "projects", each once.</summary>
    public static IReadOnlyList<string> Known(string claudeJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(claudeJson);
            return doc.RootElement.TryGetProperty("projects", out var projects) && projects.ValueKind == JsonValueKind.Object
                ? projects.EnumerateObject().Select(p => Normal(p.Name)).Where(p => p.Length > 3).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The folder's name in ~/.claude/projects, where its conversations are.</summary>
    public static string HistoryName(string folder) => NotWord().Replace(folder, "-");

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NotWord();
}
