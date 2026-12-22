using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.Sdk.Mcp;

namespace Helm.Tools.Keyboard;

/// <summary>What the MCP tools reach once the tool runs (they are registered before its services exist).</summary>
internal sealed class ReportsHolder
{
    public TypingReports? Reports { get; set; }

    public IKeyboardTool? Tool { get; set; }
}

/// <summary>
/// Helm Keyboard's tools for agents: typing reports, so an agent can see what the input method did with the keys the
/// user typed when typing went wrong, and fix it.
/// </summary>
internal static class KeyboardMcp
{
    public static void Register(IToolMcp mcp, ReportsHolder holder)
    {
        mcp.Add(new ToolMcpTool("keyboard_reports",
            "Lists Helm Keyboard's typing reports, newest first: id, when, the user's note (what went wrong, what they meant to type), how many events and typed keys.",
            Schema(), (_, _) => Task.FromResult<object?>(List(holder))) { ReadOnly = true });

        mcp.Add(new ToolMcpTool("keyboard_report",
            "Reads one typing report as a timeline: every key the Helm Keyboard input method saw in each app (key down/up, ms since the previous key), what it decided (Type, Commit, Backspace…), the word before and after, the app's text around the caret after each edit ([ ] = caret or selection), and flags (Vietnamese on, composing, eaten…). Password boxes show as •.",
            Schema(("id", "string", "The report's id from keyboard_reports; omit for the newest.", false)),
            (args, _) => Task.FromResult(Read(holder, Str(args, "id")))) { ReadOnly = true });

        mcp.Add(new ToolMcpTool("keyboard_report_create",
            "Makes a typing report now from the keys the user typed last (as many as the user set, 100 by default), with a note of what went wrong. Use when the user says in the chat that typing just went wrong.",
            Schema(("note", "string", "What went wrong and what the user meant to type, in their words.", true)),
            (args, _) => CreateAsync(holder, Str(args, "note") ?? "")));
    }

    private static object? List(ReportsHolder holder)
    {
        if (holder.Reports is not { } reports) return NotRunning;
        var list = reports.List();
        return new
        {
            folder = reports.Directory,
            reports = list.Take(30).Select(r => new { id = r.Id, created = r.Created.ToString("yyyy-MM-dd HH:mm:ss"), note = r.Note, events = r.Events, typedKeys = r.TypedKeys }),
        };
    }

    private static object? Read(ReportsHolder holder, string? id)
    {
        if (holder.Reports is not { } reports) return NotRunning;
        id ??= reports.List().FirstOrDefault()?.Id;
        if (id is null) return new { error = "There are no typing reports yet." };
        return reports.ReadTimeline(id) is { } timeline
            ? new { id, json = reports.PathOf(id), timeline }
            : new { error = $"No typing report {id}." };
    }

    private static async Task<object?> CreateAsync(ReportsHolder holder, string note)
    {
        if (holder.Tool is not { } tool) return NotRunning;
        if (!tool.Settings.TraceTyping) return new { error = "Writing keys down is off in Helm Keyboard's settings." };
        var report = await tool.CreateReportAsync(note).ConfigureAwait(false);
        return report is null
            ? new { error = "Nothing typed was written down yet (the input method writes keys only after Helm turned it on; apps opened before may need a moment)." }
            : new { id = report.Id, events = report.Events, typedKeys = report.TypedKeys };
    }

    private static readonly object NotRunning = new { error = "Helm Keyboard is not running in Helm (turn the tool on)." };

    private static JsonObject Schema(params (string Name, string Type, string Description, bool Required)[] properties)
    {
        var props = new JsonObject();
        foreach (var p in properties) props[p.Name] = new JsonObject { ["type"] = p.Type, ["description"] = p.Description };
        var schema = new JsonObject { ["type"] = "object", ["properties"] = props };
        var required = properties.Where(p => p.Required).Select(p => (JsonNode)p.Name).ToArray();
        if (required.Length > 0) schema["required"] = new JsonArray(required);
        return schema;
    }

    private static string? Str(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
