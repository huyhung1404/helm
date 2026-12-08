using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.Sdk.Mcp;

namespace Helm.Tools.Flow;

/// <summary>
/// Flow's tools for agents. Thin on purpose: they read and write nodes, branches and decisions; how an agent should
/// write a flow (one node per decision, milestone or fork, never per message) lives in the "flow" skill, so it changes
/// without a release. Everything an agent writes is marked as Claude's, with its session.
/// </summary>
public static class FlowMcp
{
    public static void Register(IToolMcp mcp, FlowStore store)
    {
        foreach (var tool in Tools(store)) mcp.Add(tool);
    }

    public static IReadOnlyList<ToolMcpTool> Tools(FlowStore store) =>
    [
        new("flow_list", "Lists the user's flows (one per problem or piece of work): id, title, project tags, live branches, open questions. done=true lists finished (archived) ones.",
            Schema(("done", "boolean", "Finished flows instead of active ones.", false)),
            (args, _) => Run(() => List(store, Bool(args, "done")))) { ReadOnly = true },

        new("flow_get", "Reads one flow. view: 'now' (default: live branches with where each stopped and its next step, open questions, recent decisions), 'skeleton' (the backbone: forks, merges, decisions, dropped branches with reasons), 'full' (every node), 'branch' (one branch's nodes; give branch), 'path' (the nodes that led to a node; give node). Never the whole graph unless asked.",
            Schema(("flow", "string", "The flow's id.", true), ("view", "string", "now | skeleton | full | branch | path", false),
                ("branch", "string", "For view=branch.", false), ("node", "string", "For view=path.", false)),
            (args, _) => Run(() => Get(store, Req(args, "flow"), Str(args, "view") ?? "now", Str(args, "branch"), Str(args, "node")))) { ReadOnly = true },

        new("flow_create", "Starts a flow for a problem or piece of work (e.g. when turning a session into a flow). start: the first node's line (what started it).",
            Schema(("title", "string", "The problem, in a few words.", true), ("start", "string", "What started it.", false),
                ("tags", "array", "Project tags: Helm, Fairy, iKame…", false), ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { flow = store.CreateFlow(Req(args, "title"), Str(args, "start"), Strs(args, "tags"), FlowAuthor.Claude, Str(args, "session")) })),

        new("flow_add", "Adds a node at the end of a branch (main if none): kind work (done), idea, talk, decision, question or leftoff (a thought left half-way). One node per milestone, decision or fork, not per message.",
            Schema(("flow", "string", "The flow's id.", true), ("kind", "string", "work | idea | talk | decision | question | leftoff", true),
                ("title", "string", "One line.", true), ("body", "string", "More, when the line is not enough.", false),
                ("branch", "string", "The branch's id (default: main).", false), ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { node = store.AddNode(Req(args, "flow"), Req(args, "kind"), Req(args, "title"), Str(args, "body"), Str(args, "branch"), null, null, FlowAuthor.Claude, Str(args, "session")) })),

        new("flow_branch", "Starts a branch from a node when the work splits into another direction to try, with its first node (an idea unless kind says otherwise).",
            Schema(("flow", "string", "The flow's id.", true), ("from", "string", "The node it forks from.", true), ("name", "string", "The direction it tries.", true),
                ("title", "string", "Its first node.", true), ("body", "string", "", false), ("kind", "string", "Its first node's kind (default idea).", false),
                ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() =>
            {
                var (branch, node) = store.Branch(Req(args, "flow"), Req(args, "from"), Req(args, "name"), Req(args, "title"), Str(args, "body"),
                    Str(args, "kind") ?? FlowKind.Idea, FlowAuthor.Claude, Str(args, "session"));
                return new { branch, node };
            })),

        new("flow_merge", "Joins a live branch into another one (two ideas combined): a node on the target, by default a decision saying what came of it.",
            Schema(("branch", "string", "The branch that joins.", true), ("into", "string", "The branch it joins.", true), ("title", "string", "What the merge brings together.", true),
                ("body", "string", "", false), ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { node = store.Merge(Req(args, "branch"), Req(args, "into"), Req(args, "title"), Str(args, "body"), FlowKind.Decision, FlowAuthor.Claude, Str(args, "session")) })),

        new("flow_decide", "Records a decision: what was chosen (title), why (why), and the live branches it weighed and did not take (considered: their ids), which are dropped with the decision as reason.",
            Schema(("flow", "string", "The flow's id.", true), ("title", "string", "What was chosen.", true), ("why", "string", "Why.", false),
                ("branch", "string", "Where the decision goes (default: main).", false), ("considered", "array", "Branch ids weighed and not taken.", false),
                ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { node = store.Decide(Req(args, "flow"), Req(args, "title"), Str(args, "why"), Str(args, "branch"), Strs(args, "considered"), FlowAuthor.Claude, Str(args, "session")) })),

        new("flow_drop", "Sets a branch aside for good, with the reason (kept and shown forever; it can be reopened).",
            Schema(("branch", "string", "The branch's id.", true), ("reason", "string", "Why it is dropped.", true)),
            (args, _) => Run(() => { store.Drop(Req(args, "branch"), Req(args, "reason"), FlowAuthor.Claude); return new { dropped = true }; })),

        new("flow_reopen", "Brings a dropped branch back as a new branch (the old one is never changed), saying what changed since it was dropped. Read the old reason first (flow_get view=skeleton) and check it no longer holds.",
            Schema(("branch", "string", "The dropped branch's id.", true), ("reason", "string", "Why it is back.", true), ("from", "string", "The node to start from (default: main's last).", false),
                ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() =>
            {
                var (branch, node) = store.Reopen(Req(args, "branch"), Req(args, "reason"), Str(args, "from"), FlowAuthor.Claude, Str(args, "session"));
                return new { branch, node };
            })),

        new("flow_ask", "Asks the user something on the flow: a question node they answer in Helm. Read the answer later with flow_get (view=now lists open ones; answered ones carry their answer).",
            Schema(("flow", "string", "The flow's id.", true), ("question", "string", "The question.", true), ("body", "string", "Context or options.", false),
                ("branch", "string", "Default: main.", false), ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { node = store.AddNode(Req(args, "flow"), FlowKind.Question, Req(args, "question"), Str(args, "body"), Str(args, "branch"), null, null, FlowAuthor.Claude, Str(args, "session")) })),

        new("flow_resolve", "Answers an open question or closes a left-off thought (what became of it).",
            Schema(("node", "string", "The question's or thought's id.", true), ("answer", "string", "The answer.", false)),
            (args, _) => Run(() => { store.Resolve(Req(args, "node"), Str(args, "answer"), FlowAuthor.Claude); return new { resolved = true }; })),

        new("flow_next", "Sets a branch's next step (shown on Now), or renames it.",
            Schema(("branch", "string", "The branch's id.", true), ("next", "string", "The next step ('' clears it).", false), ("name", "string", "A new name.", false)),
            (args, _) => Run(() => { store.EditBranch(Req(args, "branch"), Str(args, "name"), Str(args, "next"), FlowAuthor.Claude); return new { saved = true }; })),

        new("flow_complete", "Finishes a flow (the user said it is done): an end node with the summary, then it is archived. It can be reopened.",
            Schema(("flow", "string", "The flow's id.", true), ("summary", "string", "How it ended.", false), ("session", "string", "This agent session's id.", false)),
            (args, _) => Run(() => new { node = store.Complete(Req(args, "flow"), Str(args, "summary"), FlowAuthor.Claude, Str(args, "session")) })),
    ];

    // ---- reads -------------------------------------------------------------------------------------------------

    private static object List(FlowStore store, bool done) =>
        store.Book.Flows.Where(f => f.IsDone == done).Select(f => new
        {
            id = f.Id,
            title = f.Title,
            tags = f.Tags,
            updated = f.Updated,
            liveBranches = f.Branches.Count(b => b.IsLive),
            open = f.Nodes.Count(n => n.IsOpen),
            nodes = f.Nodes.Count,
        }).ToList();

    private static object Get(FlowStore store, string flowId, string view, string? branch, string? node)
    {
        var flow = store.Book.Flow(flowId) ?? throw new FlowException("No such flow.");
        var head = new Dictionary<string, object?>
        {
            ["id"] = flow.Id, ["title"] = flow.Title, ["tags"] = flow.Tags, ["state"] = flow.State, ["nodes"] = flow.Nodes.Count,
        };
        switch (view)
        {
            case "now":
                var now = FlowNow.Of(flow, null);
                head["branches"] = now.Branches.Select(b => new
                {
                    id = b.Branch.Id, name = b.Branch.Name, state = b.Branch.State, next = b.Branch.Next, nodes = b.Nodes,
                    last = b.Tail is null ? null : Node(flow, b.Tail),
                });
                head["open"] = now.Open.Select(n => Node(flow, n));
                head["recentDecisions"] = now.RecentDecisions.Select(n => Node(flow, n));
                head["recentlyAnswered"] = flow.Nodes.Where(n => n.IsResolved).TakeLast(5).Select(n => Node(flow, n));
                break;
            case "skeleton":
            case "full":
                var shows = FlowViews.Shows(flow, view == "full" ? FlowLevel.Full : FlowLevel.Skeleton, FlowFilter.None);
                head["branches"] = Branches(flow.Branches);
                head["nodeList"] = flow.Nodes.Where(shows).Select(n => Node(flow, n));
                break;
            case "branch":
                var b2 = flow.Branch(branch ?? "") ?? throw new FlowException("Give branch: one of this flow's branch ids.");
                head["branch"] = Branches(flow.Branches.Where(b => b.Id == b2.Id)).Single();
                head["nodeList"] = flow.Nodes.Where(n => n.Branch == b2.Id).Select(n => Node(flow, n));
                break;
            case "path":
                var target = flow.Nodes.FirstOrDefault(n => n.Id == node) ?? throw new FlowException("Give node: one of this flow's node ids.");
                var path = FlowViews.PathTo(flow, target.Id);
                head["nodeList"] = flow.Nodes.Where(n => path.Contains(n.Id)).Select(n => Node(flow, n));
                break;
            default:
                throw new FlowException("view is one of: now, skeleton, full, branch, path.");
        }
        return head;
    }

    private static IEnumerable<object> Branches(IEnumerable<FlowBranch> branches) => branches.Select(b => (object)new
    {
        id = b.Id, name = b.Name, state = b.State, from = b.From, reason = b.Reason, reopens = b.Reopens, reopenReason = b.ReopenReason,
        into = b.Into, next = b.Next,
    });

    private static object Node(FlowItem flow, FlowNode n) => new
    {
        id = n.Id,
        kind = n.Kind,
        title = n.Title,
        body = n.Body,
        branch = n.Branch,
        branchName = flow.Branch(n.Branch)?.Name,
        parents = n.Parents,
        at = n.At,
        by = n.By,
        session = n.Session,
        open = n.IsOpen ? true : (bool?)null,
        answer = n.Answer,
        considered = n.Considered.Count == 0 ? null : n.Considered,
    };

    // ---- plumbing ----------------------------------------------------------------------------------------------

    private static Task<object?> Run(Func<object> call)
    {
        try
        {
            return Task.FromResult<object?>(call());
        }
        catch (FlowException ex)
        {
            return Task.FromResult<object?>(new { error = ex.Message });
        }
    }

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

    private static string? Str(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>A required argument: missing reads as empty, which the store refuses in words.</summary>
    private static string Req(JsonElement args, string name) => Str(args, name) ?? "";

    private static bool Bool(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string>? Strs(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : null;
}
