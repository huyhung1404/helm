using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.Sdk.Mcp;

namespace Helm.Tools.Review;

/// <summary>
/// Review's tools for agents: only what a folder cannot do. Sending a report is writing a folder in the inbox (the
/// "helm-review" skill says how); these wait for Hùng's answer and list the items. Both only read.
/// </summary>
public static class ReviewMcp
{
    private const int MaxWaitSeconds = 600;

    public static void Register(IToolMcp mcp, ReviewHolder holder)
    {
        foreach (var tool in Tools(holder)) mcp.Add(tool);
    }

    public static IReadOnlyList<ToolMcpTool> Tools(ReviewHolder holder) =>
    [
        new("review_wait", "Waits for the user's answer to a report sent to Helm Review (the inbox folder <project>/<item>). Returns the reply to each question as soon as the user sends it, or answered=false after timeout_s (call again to keep waiting). Use only when the next step needs the answer; the answer also lands in <item>.answer.md beside the folder.",
            Schema(("item", "string", "The item folder's name in the inbox.", true), ("project", "string", "The project folder (the repo's folder name); omit for an item directly in the inbox.", false),
                ("timeout_s", "integer", "How long to wait, at most 600 (default 300).", false)),
            (args, ct) => WaitAsync(holder, args, ct)) { ReadOnly = true },

        new("review_list", "Lists recent Review items (newest first): source folder, title, project, whether the user still has to answer, the answer when given.",
            Schema(("project", "string", "Only this project.", false)),
            (args, _) => ListAsync(holder, Str(args, "project"))) { ReadOnly = true },
    ];

    private static async Task<object?> WaitAsync(ReviewHolder holder, JsonElement args, CancellationToken ct)
    {
        if (holder.Service is not { } service) return new { error = "Review is not running in Helm (turn the tool on)." };
        var name = Str(args, "item") ?? "";
        if (name.Length == 0) return new { error = "item is required." };
        var source = Str(args, "project") is { Length: > 0 } project ? $"{project}/{name}" : name;
        var seconds = Math.Clamp(Int(args, "timeout_s") ?? 300, 1, MaxWaitSeconds);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));

        // While this call waits, Review knows an agent will get the answer by itself (no "copied" notice).
        using var waiting = service.Await(source);
        var changed = new SemaphoreSlim(0);
        void OnChanged() => changed.Release();
        await service.OnUi(() =>
        {
            service.Book.Changed += OnChanged;
            return 0;
        }).ConfigureAwait(false);
        try
        {
            while (true)
            {
                var item = await service.OnUi(() => service.Book.FromSource(source)).ConfigureAwait(false);
                if (item is { Answer: { } answer }) return Answered(item, answer);
                if (item is { Asks.Count: 0 }) return new { answered = false, state = "no-questions", title = item.Title };
                try
                {
                    await changed.WaitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return new { answered = false, state = item is null ? "not-imported" : "waiting" };
                }
            }
        }
        finally
        {
            await service.OnUi(() =>
            {
                service.Book.Changed -= OnChanged;
                return 0;
            }).ConfigureAwait(false);
        }
    }

    private static async Task<object?> ListAsync(ReviewHolder holder, string? project)
    {
        if (holder.Service is not { } service) return new { error = "Review is not running in Helm (turn the tool on)." };
        var items = await service.OnUi(() => service.Book.Items
            .Where(i => project is null || string.Equals(i.Project, project, StringComparison.OrdinalIgnoreCase))
            .Take(30)
            .ToList()).ConfigureAwait(false);
        return new
        {
            items = items.Select(i => new
            {
                source = i.Source,
                title = i.Title,
                project = i.Project,
                shown = i.ShownAt,
                waiting = i.Waiting,
                saved = i.Saved,
                answer = i.Answer?.ToString(),
            }),
        };
    }

    private static object Answered(ReviewItem item, ReviewAnswer answer) => new
    {
        answered = true,
        title = item.Title,
        replies = answer.Replies.Select(r => new { question = r.Question, choice = r.Choice, note = r.Note }),
        note = answer.Note,
    };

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

    private static int? Int(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
