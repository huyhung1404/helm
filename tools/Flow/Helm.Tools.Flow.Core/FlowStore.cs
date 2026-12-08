using System.Security.Cryptography;

namespace Helm.Tools.Flow;

/// <summary>Where Flow's events are kept: the tool's synced collection in Helm, a list in tests and the Gallery.</summary>
public interface IFlowLog
{
    /// <summary>Every event, in log order.</summary>
    IReadOnlyList<FlowEvent> All();

    void Add(FlowEvent e);

    /// <summary>After a write here or a sync from another device (any thread).</summary>
    event EventHandler? Changed;
}

/// <summary>A refused change, in words for the person or agent who asked.</summary>
public sealed class FlowException(string message) : Exception(message);

/// <summary>
/// Reads flows and changes them. Every change is one or more events added to the log; the book is rebuilt from the log
/// when it changed. Every write names who made it (<see cref="FlowAuthor"/>) and, for an agent, its session.
/// </summary>
public sealed class FlowStore
{
    private readonly IFlowLog _log;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _gate = new();
    private FlowBook? _book;

    public FlowStore(IFlowLog log, Func<DateTimeOffset>? now = null)
    {
        _log = log;
        _now = now ?? (() => DateTimeOffset.Now);
        _log.Changed += (_, _) =>
        {
            lock (_gate) _book = null;
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>After any change (any thread).</summary>
    public event EventHandler? Changed;

    public FlowBook Book
    {
        get
        {
            lock (_gate) return _book ??= FlowBook.Build(_log.All());
        }
    }

    /// <summary>A short random id (12 base-32 characters).</summary>
    public static string NewId()
    {
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        Span<byte> bytes = stackalloc byte[12];
        RandomNumberGenerator.Fill(bytes);
        return string.Create(12, bytes.ToArray(), (s, b) =>
        {
            for (var i = 0; i < s.Length; i++) s[i] = alphabet[b[i] % 32];
        });
    }

    // ---- flows -------------------------------------------------------------------------------------------------

    /// <summary>A new flow: its main branch and its Start node.</summary>
    /// <returns>The flow's id.</returns>
    public string CreateFlow(string title, string? start = null, IReadOnlyList<string>? tags = null, string by = FlowAuthor.Me, string? session = null)
    {
        title = Required(title, "A flow needs a title: the problem it is about.");
        var flow = NewId();
        var main = NewId();
        var at = _now();
        Write(new FlowEvent { Type = FlowEventType.FlowCreated, Flow = flow, Id = flow, Title = title, Tags = Clean(tags), Branch = main, At = at, By = by, Session = session });
        Write(new FlowEvent { Type = FlowEventType.BranchCreated, Flow = flow, Id = main, Title = "Main", At = at, By = by, Session = session });
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow, Id = NewId(), Branch = main, Kind = FlowKind.Start, At = at, By = by, Session = session,
            Title = string.IsNullOrWhiteSpace(start) ? title : start.Trim(),
        });
        return flow;
    }

    public void EditFlow(string flowId, string? title = null, IReadOnlyList<string>? tags = null, string by = FlowAuthor.Me)
    {
        var flow = FlowOf(flowId);
        if (title is not null) Required(title, "A flow needs a title.");
        Write(new FlowEvent { Type = FlowEventType.FlowEdited, Flow = flow.Id, Id = flow.Id, Title = title?.Trim(), Tags = tags is null ? null : Clean(tags), At = _now(), By = by });
    }

    /// <summary>Finishes the flow: an End node on the main branch, then the flow goes to the archive.</summary>
    public string Complete(string flowId, string? summary = null, string by = FlowAuthor.Me, string? session = null)
    {
        var flow = FlowOf(flowId);
        if (flow.IsDone) throw new FlowException("This flow is already done.");
        var at = _now();
        var end = NewId();
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = end, Branch = flow.MainBranch, Kind = FlowKind.End, At = at, By = by, Session = session,
            Title = string.IsNullOrWhiteSpace(summary) ? "Done" : summary.Trim(), Parents = Tail(flow, flow.MainBranch),
        });
        Write(new FlowEvent { Type = FlowEventType.FlowStateChanged, Flow = flow.Id, Id = flow.Id, State = FlowState.Done, At = at, By = by });
        return end;
    }

    /// <summary>Brings a finished flow back: it flows on from where it stopped.</summary>
    public void ReopenFlow(string flowId, string by = FlowAuthor.Me)
    {
        var flow = FlowOf(flowId);
        if (!flow.IsDone) throw new FlowException("This flow is not done.");
        Write(new FlowEvent { Type = FlowEventType.FlowStateChanged, Flow = flow.Id, Id = flow.Id, State = FlowState.Active, At = _now(), By = by });
    }

    // ---- nodes -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Adds a node at the end of a branch (the main branch when none is named), or after <paramref name="after"/>.
    /// </summary>
    /// <returns>The node's id.</returns>
    public string AddNode(string flowId, string kind, string title, string? body = null, string? branchId = null, string? after = null,
        IReadOnlyList<string>? links = null, string by = FlowAuthor.Me, string? session = null)
    {
        var flow = OpenFlow(flowId);
        if (!FlowKind.Addable.Contains(kind)) throw new FlowException($"Unknown kind '{kind}'. One of: {string.Join(", ", FlowKind.Addable)}.");
        title = Required(title, "A node needs a title: one line that says what happened.");
        var branch = LiveBranch(flow, branchId ?? flow.MainBranch);
        List<string>? parents = Tail(flow, branch.Id);
        if (after is not null)
        {
            var node = NodeOf(flow, after);
            parents = [node.Id];
        }
        var id = NewId();
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = id, Branch = branch.Id, Kind = kind, Title = title, Body = Trim(body),
            Parents = parents, Links = Clean(links), At = _now(), By = by, Session = session,
        });
        return id;
    }

    public void EditNode(string nodeId, string? title = null, string? body = null, IReadOnlyList<string>? links = null, string by = FlowAuthor.Me)
    {
        var node = Book.Node(nodeId) ?? throw new FlowException("No such node.");
        if (title is not null) Required(title, "A node needs a title.");
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeEdited, Flow = node.Flow, Id = node.Id, Title = title?.Trim(), Body = body?.Trim(),
            Links = links is null ? null : Clean(links), At = _now(), By = by,
        });
    }

    /// <summary>Answers a question, or closes a left-off thought (what became of it).</summary>
    public void Resolve(string nodeId, string? answer = null, string by = FlowAuthor.Me)
    {
        var node = Book.Node(nodeId) ?? throw new FlowException("No such node.");
        if (!FlowKind.IsOpenable(node.Kind)) throw new FlowException("Only a question or a left-off thought is resolved.");
        if (node.IsResolved) throw new FlowException("It is already resolved.");
        Write(new FlowEvent { Type = FlowEventType.NodeResolved, Flow = node.Flow, Id = node.Id, Reason = Trim(answer), At = _now(), By = by });
    }

    /// <summary>
    /// A decision on a branch: what was chosen (<paramref name="title"/>), why (<paramref name="why"/>), and the live
    /// branches that were weighed and not taken, which are dropped with the decision as their reason.
    /// </summary>
    public string Decide(string flowId, string title, string? why = null, string? branchId = null, IReadOnlyList<string>? considered = null,
        string by = FlowAuthor.Me, string? session = null)
    {
        var flow = OpenFlow(flowId);
        var branch = LiveBranch(flow, branchId ?? flow.MainBranch);
        var others = (considered ?? []).Distinct().ToList();
        foreach (var other in others)
        {
            if (other == branch.Id) throw new FlowException("A decision cannot set aside its own branch.");
            if (flow.Branch(other) is null) throw new FlowException("A considered branch is not in this flow.");
        }
        title = Required(title, "A decision needs what was chosen.");
        var at = _now();
        var id = NewId();
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = id, Branch = branch.Id, Kind = FlowKind.Decision, Title = title, Body = Trim(why),
            Parents = Tail(flow, branch.Id), Considered = others.Count == 0 ? null : others, At = at, By = by, Session = session,
        });
        foreach (var other in others.Where(o => flow.Branch(o)!.IsLive))
        {
            Write(new FlowEvent { Type = FlowEventType.BranchStateChanged, Flow = flow.Id, Id = other, State = BranchState.Dropped, Reason = $"Not chosen: {title}", At = at, By = by });
        }
        return id;
    }

    // ---- branches ----------------------------------------------------------------------------------------------

    /// <summary>A new branch from a node, with its first node (an idea unless told otherwise).</summary>
    /// <returns>The branch's id and its first node's id.</returns>
    public (string Branch, string Node) Branch(string flowId, string fromNode, string name, string title, string? body = null,
        string kind = FlowKind.Idea, string by = FlowAuthor.Me, string? session = null)
    {
        var flow = OpenFlow(flowId);
        var from = NodeOf(flow, fromNode);
        if (!FlowKind.Addable.Contains(kind)) throw new FlowException($"Unknown kind '{kind}'.");
        name = Required(name, "A branch needs a name: the direction it tries.");
        title = Required(title, "The branch's first node needs a title.");
        var at = _now();
        var branch = NewId();
        var node = NewId();
        Write(new FlowEvent { Type = FlowEventType.BranchCreated, Flow = flow.Id, Id = branch, Title = name, From = from.Id, At = at, By = by, Session = session });
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = node, Branch = branch, Kind = kind, Title = title, Body = Trim(body),
            Parents = [from.Id], At = at, By = by, Session = session,
        });
        return (branch, node);
    }

    /// <summary>Sets a branch aside for good. It stays in the waterfall, faded, with its reason; it can be reopened.</summary>
    public void Drop(string branchId, string reason, string by = FlowAuthor.Me)
    {
        var (flow, branch) = BranchOf(branchId);
        if (flow.IsDone) throw new FlowException("This flow is done: reopen it first.");
        if (branch.IsMain) throw new FlowException("The main branch cannot be dropped: complete the flow instead.");
        if (!branch.IsLive) throw new FlowException("This branch is not live.");
        reason = Required(reason, "Say why it is dropped: that is what makes it worth keeping.");
        Write(new FlowEvent { Type = FlowEventType.BranchStateChanged, Flow = flow.Id, Id = branch.Id, State = BranchState.Dropped, Reason = reason, At = _now(), By = by });
    }

    public void Pause(string branchId, bool paused, string by = FlowAuthor.Me)
    {
        var (flow, branch) = BranchOf(branchId);
        if (!branch.IsLive) throw new FlowException("This branch is not live.");
        Write(new FlowEvent { Type = FlowEventType.BranchStateChanged, Flow = flow.Id, Id = branch.Id, State = paused ? BranchState.Paused : BranchState.Active, At = _now(), By = by });
    }

    /// <summary>Joins a branch into another: a node on the target with both ends as parents; the branch is then merged.</summary>
    public string Merge(string branchId, string intoBranchId, string title, string? body = null, string kind = FlowKind.Decision,
        string by = FlowAuthor.Me, string? session = null)
    {
        var (flow, branch) = BranchOf(branchId);
        if (flow.IsDone) throw new FlowException("This flow is done: reopen it first.");
        if (!branch.IsLive) throw new FlowException("Only a live branch is merged.");
        if (branchId == intoBranchId) throw new FlowException("A branch cannot merge into itself.");
        var into = LiveBranch(flow, intoBranchId);
        if (!FlowKind.Addable.Contains(kind)) throw new FlowException($"Unknown kind '{kind}'.");
        title = Required(title, "Say what the merge brings together.");
        var parents = (Tail(flow, into.Id) ?? []).Concat(Tail(flow, branch.Id) ?? []).ToList();
        var at = _now();
        var id = NewId();
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = id, Branch = into.Id, Kind = kind, Title = title, Body = Trim(body),
            Parents = parents, At = at, By = by, Session = session,
        });
        Write(new FlowEvent { Type = FlowEventType.BranchStateChanged, Flow = flow.Id, Id = branch.Id, State = BranchState.Merged, Into = into.Id, At = at, By = by });
        return id;
    }

    /// <summary>
    /// Brings a dropped branch back. The old one is never changed: a new branch starts from <paramref name="fromNode"/>
    /// (the main branch's last node when none is named), points back at it, and says why it is back.
    /// </summary>
    public (string Branch, string Node) Reopen(string droppedBranchId, string reason, string? fromNode = null, string by = FlowAuthor.Me, string? session = null)
    {
        var (flow, dropped) = BranchOf(droppedBranchId);
        if (flow.IsDone) throw new FlowException("This flow is done: reopen it first.");
        if (dropped.State != BranchState.Dropped) throw new FlowException("Only a dropped branch is reopened.");
        reason = Required(reason, "Say why it is back: what changed since it was dropped.");
        var from = fromNode is null ? flow.Tail(flow.MainBranch) : NodeOf(flow, fromNode);
        if (from is null) throw new FlowException("Nothing to start from.");
        var at = _now();
        var branch = NewId();
        var node = NewId();
        Write(new FlowEvent
        {
            Type = FlowEventType.BranchCreated, Flow = flow.Id, Id = branch, Title = dropped.Name, From = from.Id, Reopens = dropped.Id, Reason = reason,
            At = at, By = by, Session = session,
        });
        Write(new FlowEvent
        {
            Type = FlowEventType.NodeAdded, Flow = flow.Id, Id = node, Branch = branch, Kind = FlowKind.Idea, Title = $"Reopened: {dropped.Name}", Body = reason,
            Parents = [from.Id], At = at, By = by, Session = session,
        });
        return (branch, node);
    }

    public void EditBranch(string branchId, string? name = null, string? next = null, string by = FlowAuthor.Me)
    {
        var (flow, branch) = BranchOf(branchId);
        if (name is not null) Required(name, "A branch needs a name.");
        Write(new FlowEvent { Type = FlowEventType.BranchEdited, Flow = flow.Id, Id = branch.Id, Title = name?.Trim(), Body = next?.Trim(), At = _now(), By = by });
    }

    // ---- helpers -----------------------------------------------------------------------------------------------

    private void Write(FlowEvent e) => _log.Add(e);

    private FlowItem FlowOf(string id) => Book.Flow(id) ?? throw new FlowException("No such flow.");

    private FlowItem OpenFlow(string id)
    {
        var flow = FlowOf(id);
        if (flow.IsDone) throw new FlowException("This flow is done: reopen it first.");
        return flow;
    }

    private static FlowNode NodeOf(FlowItem flow, string id) =>
        flow.Nodes.FirstOrDefault(n => n.Id == id) ?? throw new FlowException("No such node in this flow.");

    private (FlowItem Flow, FlowBranch Branch) BranchOf(string id)
    {
        var branch = Book.Branch(id) ?? throw new FlowException("No such branch.");
        return (Book.Flow(branch.Flow)!, branch);
    }

    private static FlowBranch LiveBranch(FlowItem flow, string id)
    {
        var branch = flow.Branch(id) ?? throw new FlowException("No such branch in this flow.");
        return branch.State switch
        {
            BranchState.Dropped => throw new FlowException($"'{branch.Name}' was dropped: reopen it to go on with it."),
            BranchState.Merged => throw new FlowException($"'{branch.Name}' was merged: go on in the branch it went into."),
            _ => branch,
        };
    }

    private static List<string>? Tail(FlowItem flow, string branchId)
    {
        if (flow.Tail(branchId) is { } tail) return [tail.Id];
        // A branch with no node yet goes on from its fork point.
        return flow.Branch(branchId)?.From is { } from ? [from] : null;
    }

    private static string Required(string? text, string message) =>
        string.IsNullOrWhiteSpace(text) ? throw new FlowException(message) : text.Trim();

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static List<string>? Clean(IReadOnlyList<string>? values)
    {
        var list = values?.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct().ToList();
        return list is { Count: > 0 } ? list : null;
    }
}
