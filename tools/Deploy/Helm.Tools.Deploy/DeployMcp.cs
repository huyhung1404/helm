using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.Sdk.Mcp;

namespace Helm.Tools.Deploy;

/// <summary>Deploy's backend once the tool runs (set at start, so agents reach it without the page open).</summary>
public sealed class DeployHolder
{
    public IDeployBackend? Backend { get; set; }

    /// <summary>Runs work on the UI thread (the page and the pattern live there).</summary>
    public Action<Action>? Post { get; set; }

    /// <summary>Brings Deploy's page to the front.</summary>
    public Action? OpenPage { get; set; }
}

/// <summary>
/// Deploy's tools for agents. <c>deploy_status</c> reads what could be released, the checks and the running batch.
/// <c>deploy_start</c> starts a batch of the items it names: Helm opens Deploy and asks Hùng for his 9-dot pattern, and
/// nothing is committed, tagged or pushed without it. There is no way around the pattern.
/// </summary>
public static class DeployMcp
{
    public static void Register(IToolMcp mcp, DeployHolder holder)
    {
        foreach (var tool in Tools(holder)) mcp.Add(tool);
    }

    public static IReadOnlyList<ToolMcpTool> Tools(DeployHolder holder) =>
    [
        new("deploy_status",
            "What Deploy would release and how the current batch is going. Returns the running batch (each item's stage, step, progress, time left, problem notes) and, unless progress_only, the candidates (key, title, kind helm/tool/promote, from → to version, changes) and the checks that must pass (on main, up to date, CI, changelog, token). Reads git (fetch) and GitHub's public API. Call it before deploy_start, and to follow a batch.",
            Schema(("progress_only", "boolean", "Only the running batch (fast, no git or GitHub reads).", false)),
            (args, ct) => StatusAsync(holder, Bool(args, "progress_only") ?? false, ct)) { ReadOnly = true },

        new("deploy_start",
            "Starts a release batch of the named candidates (keys from deploy_status: \"helm\", a tool id, or a promotion like \"keyboard:stable\"). Helm opens Deploy and asks the user to draw their 9-dot pattern; only then it makes the release commit, tags, pushes main and develop, and approves the runs. Returns started=true once pushed (follow it with deploy_status progress_only), started=false with the reason when a check fails or the user cancels the pattern.",
            Schema(("items", "array", "Candidate keys to release together, e.g. [\"helm\"] or [\"helm\", \"spaces\"].", true),
                ("stable", "array", "Tool keys among items that also go stable in the same run (else they go out as preview).", false)),
            (args, ct) => StartAsync(holder, args, ct)),

        new("deploy_rerun",
            "Runs what failed in the last batch again, in the same GitHub runs (only their failed jobs; what passed is kept). Nothing is committed, tagged or pushed. Helm opens Deploy and asks the user to draw their 9-dot pattern first. Use it when deploy_status shows the batch over with items whose can_rerun is true; read their note first: a real failure needs a fix and a new release, not a re-run.",
            Schema(),
            (_, ct) => RerunAsync(holder, ct)),
    ];

    private static async Task<object?> StatusAsync(DeployHolder holder, bool progressOnly, CancellationToken ct)
    {
        if (holder.Backend is not { } backend) return NotRunning;
        var running = Running(backend);
        if (progressOnly) return new { running };
        var data = await backend.LoadAsync(ct).ConfigureAwait(false);
        return new
        {
            repository = backend.Repository,
            sandbox = backend.Sandbox,
            token = backend.TokenSet,
            problem = data.Problem,
            running,
            candidates = data.Candidates.Select(c => new
            {
                key = c.Key,
                title = c.Title,
                kind = c.Kind.ToString().ToLowerInvariant(),
                from = c.From,
                to = c.To,
                changes = c.Changes,
            }),
            checks = data.Checks.Select(c => new { name = c.Name, ok = c.Ok, blocking = c.Blocking, detail = c.Detail }),
            ready = data.Problem is null && !backend.IsRunning && data.Checks.All(c => c.Ok || !c.Blocking),
        };
    }

    private static async Task<object?> StartAsync(DeployHolder holder, JsonElement args, CancellationToken ct)
    {
        if (holder.Backend is not { } backend || holder.Post is not { } post) return NotRunning;
        if (backend.IsRunning) return new { started = false, reason = "Một lô đang chạy: theo dõi nó bằng deploy_status." };
        var keys = Strings(args, "items");
        if (keys.Count == 0) return new { started = false, reason = "items is required." };
        var stable = Strings(args, "stable").ToHashSet(StringComparer.OrdinalIgnoreCase);

        var data = await backend.LoadAsync(ct).ConfigureAwait(false);
        var unknown = keys.Where(k => !data.Candidates.Any(c => string.Equals(c.Key, k, StringComparison.OrdinalIgnoreCase))).ToList();
        if (unknown.Count > 0)
            return new { started = false, reason = $"Không có trong lô: {string.Join(", ", unknown)}. Có thể phát hành: {string.Join(", ", data.Candidates.Select(c => c.Key))}." };

        var picked = data.Candidates.Where(c => keys.Contains(c.Key, StringComparer.OrdinalIgnoreCase))
            .Select(c => new CandidateRow(c) { IsSelected = true, Stable = c.Kind == ItemKind.Tool ? stable.Contains(c.Key) : c.Stable })
            .ToList();

        var said = await AskAsync(holder, post, () => backend.StartAsync(picked), ct).ConfigureAwait(false);
        return said switch
        {
            null => new { started = true, title = backend.Running?.Title, items = picked.Select(p => p.Candidate.Key) },
            "" => new { started = false, reason = "Người dùng đã huỷ hình: không có gì được commit hay đẩy lên." },
            _ => new { started = false, reason = said },
        };
    }

    private static async Task<object?> RerunAsync(DeployHolder holder, CancellationToken ct)
    {
        if (holder.Backend is not { } backend || holder.Post is not { } post) return NotRunning;
        if (backend.IsRunning) return new { started = false, reason = "Một lô đang chạy: theo dõi nó bằng deploy_status." };
        if (backend.Progress is not { CanRerun: true } last) return new { started = false, reason = "Không có phần nào hỏng để chạy lại." };
        var items = last.Items.Where(i => i.CanRerun).Select(i => i.Key).ToList();
        var said = await AskAsync(holder, post, backend.RerunAsync, ct).ConfigureAwait(false);
        return said switch
        {
            null => new { started = true, title = backend.Running?.Title, items },
            "" => new { started = false, reason = "Người dùng đã huỷ hình: không chạy lại gì." },
            _ => new { started = false, reason = said },
        };
    }

    /// <summary>On the UI thread: Deploy comes to the front, then the batch asks for the pattern there.</summary>
    private static async Task<string?> AskAsync(DeployHolder holder, Action<Action> post, Func<Task<string?>> start, CancellationToken ct)
    {
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(async () =>
        {
            try
            {
                holder.OpenPage?.Invoke();
                done.TrySetResult(await start());
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        });
        return await done.Task.WaitAsync(ct).ConfigureAwait(false);
    }

    private static object? Running(IDeployBackend backend) => backend.Progress is not { } p ? null : new
    {
        title = p.Title,
        started = p.StartedAt,
        percent = p.Percent,
        summary = p.Summary,
        over = p.IsOver,
        problem = p.HasProblem,
        items = p.Items.Select(i => new
        {
            key = i.Key,
            title = i.Title,
            stage = i.Stage.ToString(),   // for agents: not the words on the screen
            step = i.Step,
            steps = $"{i.StepsDone}/{i.StepsTotal}",
            remaining_min = i.Remaining is { } r ? (int?)Math.Ceiling(r.TotalMinutes) : null,
            slow = i.Stalled,
            can_rerun = i.CanRerun,
            note = i.Note,
        }),
    };

    private static readonly object NotRunning = new { error = "Deploy is not running in Helm (turn the tool on)." };

    private static JsonObject Schema(params (string Name, string Type, string Description, bool Required)[] properties)
    {
        var props = new JsonObject();
        foreach (var p in properties)
        {
            var prop = new JsonObject { ["type"] = p.Type, ["description"] = p.Description };
            if (p.Type == "array") prop["items"] = new JsonObject { ["type"] = "string" };
            props[p.Name] = prop;
        }
        var schema = new JsonObject { ["type"] = "object", ["properties"] = props };
        var required = properties.Where(p => p.Required).Select(p => (JsonNode)p.Name).ToArray();
        if (required.Length > 0) schema["required"] = new JsonArray(required);
        return schema;
    }

    private static bool? Bool(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static List<string> Strings(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Where(s => s.Length > 0).ToList()
            : [];
}
