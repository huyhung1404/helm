using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Helm.Tools.Spaces;

/// <summary>
/// Adds Spaces' hooks to Claude Code's settings file (<c>~/.claude/settings.json</c>) and takes them out again, leaving
/// everything else as it was (other hooks such as a notifier, permissions, plugins). Spaces' entries are <c>http</c>
/// hooks whose URL path is <see cref="LocalServer.HookPath"/>; nothing else is ever changed or removed.
/// </summary>
internal static class ClaudeHooks
{
    /// <summary>What Spaces listens to: a prompt (Claude works), permission asks and questions, tool runs (it moved on), the end.</summary>
    public static readonly string[] Events = ["UserPromptSubmit", "PermissionRequest", "PostToolUse", "Stop", "SessionEnd"];

    public const int TimeoutSeconds = 3;

    public static string Url(int port) => $"http://127.0.0.1:{port}{LocalServer.HookPath}";

    public static string SettingsPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    /// <summary>Settings JSON with Spaces' hooks for this port and token (old Spaces entries replaced).</summary>
    /// <exception cref="JsonException">The file is not a JSON object: the caller leaves it alone.</exception>
    public static string Install(string? json, int port, string token)
    {
        var root = Parse(json);
        Remove(root);
        if (root["hooks"] is not JsonObject hooks) root["hooks"] = hooks = new JsonObject();
        foreach (var name in Events)
        {
            if (hooks[name] is not JsonArray list) hooks[name] = list = new JsonArray();
            list.Add(new JsonObject
            {
                ["hooks"] = new JsonArray(new JsonObject
                {
                    ["type"] = "http",
                    ["url"] = Url(port),
                    ["headers"] = new JsonObject { ["Authorization"] = "Bearer " + token },
                    ["timeout"] = TimeoutSeconds,
                }),
            });
        }
        return Write(root);
    }

    /// <summary>Settings JSON without Spaces' hooks; null when there were none (nothing to write).</summary>
    public static string? Uninstall(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var root = Parse(json);
        return Remove(root) ? Write(root) : null;
    }

    /// <summary>The file has Spaces' hooks for exactly this port and token on every event (no rewrite needed).</summary>
    public static bool IsInstalled(string? json, int port, string token)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        JsonObject root;
        try
        {
            root = Parse(json);
        }
        catch (JsonException)
        {
            return false;
        }
        if (root["hooks"] is not JsonObject hooks) return false;
        foreach (var name in Events)
        {
            var ours = (hooks[name] as JsonArray)?.OfType<JsonObject>().SelectMany(Ours).ToList() ?? [];
            if (ours.Count != 1) return false;
            if (ours[0]["url"]?.GetValue<string>() != Url(port)) return false;
            if (ours[0]["headers"]?["Authorization"]?.GetValue<string>() != "Bearer " + token) return false;
        }
        return true;
    }

    private static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return node as JsonObject ?? throw new JsonException("Claude settings are not a JSON object.");
    }

    /// <summary>Takes out every Spaces hook; drops entries and event lists that only held Spaces'.</summary>
    private static bool Remove(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks) return false;
        var changed = false;
        foreach (var (name, value) in hooks.ToList())
        {
            if (value is not JsonArray list) continue;
            foreach (var entry in list.OfType<JsonObject>().ToList())
            {
                if (entry["hooks"] is not JsonArray inner) continue;
                var ours = inner.OfType<JsonObject>().Where(IsOurs).ToList();
                if (ours.Count == 0) continue;
                foreach (var hook in ours) inner.Remove(hook);
                if (inner.Count == 0) list.Remove(entry);
                changed = true;
            }
            if (list.Count == 0) hooks.Remove(name);
        }
        if (changed && hooks.Count == 0) root.Remove("hooks");
        return changed;
    }

    private static IEnumerable<JsonObject> Ours(JsonObject entry) => (entry["hooks"] as JsonArray)?.OfType<JsonObject>().Where(IsOurs) ?? [];

    private static bool IsOurs(JsonObject hook) =>
        hook["type"] is JsonValue t && t.GetValueKind() == JsonValueKind.String && t.GetValue<string>() == "http"
        && hook["url"] is JsonValue u && u.GetValueKind() == JsonValueKind.String
        && Uri.TryCreate(u.GetValue<string>(), UriKind.Absolute, out var uri) && uri.IsLoopback && uri.AbsolutePath == LocalServer.HookPath;

    private static string Write(JsonObject root) => root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";

    /// <summary>The line a hook puts on its VS Code window (null: Claude works, nothing waits).</summary>
    public static (string Cwd, string? Note)? NoteOf(JsonElement hook)
    {
        string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (Str(hook, "cwd") is not { Length: > 0 } cwd) return null;
        var note = Str(hook, "hook_event_name") switch
        {
            "PermissionRequest" when Str(hook, "tool_name") == "AskUserQuestion" => "Claude đang hỏi: " + Short(Question(hook) ?? "có câu hỏi"),
            "PermissionRequest" => "Claude cần quyền: " + Short(Str(hook, "tool_name") ?? "một công cụ"),
            "Stop" => WindowNews.DonePrefix + (Str(hook, "last_assistant_message") is { Length: > 0 } m ? ": " + Short(m) : ""),
            _ => null,
        };
        return (cwd, note);
    }

    private static string? Question(JsonElement hook) =>
        hook.TryGetProperty("tool_input", out var input) && input.TryGetProperty("questions", out var qs) && qs.ValueKind == JsonValueKind.Array
            && qs.GetArrayLength() > 0 && qs[0].TryGetProperty("question", out var q) ? q.GetString() : null;

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        while (line.Contains("  ", StringComparison.Ordinal)) line = line.Replace("  ", " ", StringComparison.Ordinal);
        return line.Length <= 90 ? line : line[..89] + "…";
    }
}
