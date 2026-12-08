namespace Helm.Tools.Flow;

/// <summary>A piece of work: its waterfall of nodes on branches, from its start to (maybe) its end.</summary>
public sealed class FlowItem
{
    internal FlowItem(string id) => Id = id;

    public string Id { get; }

    public string Title { get; internal set; } = "";

    public IReadOnlyList<string> Tags { get; internal set; } = [];

    public string State { get; internal set; } = FlowState.Active;

    public bool IsDone => State == FlowState.Done;

    public DateTimeOffset Created { get; internal set; }

    /// <summary>The last time anything in it changed.</summary>
    public DateTimeOffset Updated { get; internal set; }

    /// <summary>The branch the flow started on.</summary>
    public string MainBranch { get; internal set; } = "";

    /// <summary>Every node, in the order they were written (top to bottom of the waterfall).</summary>
    public IReadOnlyList<FlowNode> Nodes => NodeList;

    internal List<FlowNode> NodeList { get; } = [];

    /// <summary>Every branch, in the order they were made.</summary>
    public IReadOnlyList<FlowBranch> Branches => BranchList;

    internal List<FlowBranch> BranchList { get; } = [];

    public FlowBranch? Branch(string id) => BranchList.FirstOrDefault(b => b.Id == id);

    /// <summary>The last node on a branch (where the next one goes).</summary>
    public FlowNode? Tail(string branchId) => NodeList.LastOrDefault(n => n.Branch == branchId);
}

public sealed class FlowNode
{
    internal FlowNode(string id, string flow) => (Id, Flow) = (id, flow);

    public string Id { get; }

    public string Flow { get; }

    public string Kind { get; internal set; } = FlowKind.Work;

    public string Title { get; internal set; } = "";

    public string? Body { get; internal set; }

    public string Branch { get; internal set; } = "";

    public IReadOnlyList<string> Parents { get; internal set; } = [];

    public DateTimeOffset At { get; internal set; }

    public string By { get; internal set; } = FlowAuthor.Me;

    public string? Session { get; internal set; }

    public IReadOnlyList<string> Links { get; internal set; } = [];

    /// <summary>A decision: the branches it weighed and did not take.</summary>
    public IReadOnlyList<string> Considered { get; internal set; } = [];

    /// <summary>A question or left-off thought that has its answer.</summary>
    public bool IsResolved { get; internal set; }

    public string? Answer { get; internal set; }

    /// <summary>Waiting for an answer: an open question or a left-off thought nobody came back to.</summary>
    public bool IsOpen => FlowKind.IsOpenable(Kind) && !IsResolved;

    /// <summary>Its place in its flow (0 = first written).</summary>
    public int Order { get; internal set; }

    public bool IsEdited { get; internal set; }
}

public sealed class FlowBranch
{
    internal FlowBranch(string id, string flow) => (Id, Flow) = (id, flow);

    public string Id { get; }

    public string Flow { get; }

    public string Name { get; internal set; } = "";

    /// <summary>The node it forked from (null for a flow's main branch).</summary>
    public string? From { get; internal set; }

    public string State { get; internal set; } = BranchState.Active;

    public bool IsLive => BranchState.IsLive(State);

    /// <summary>Why it was dropped (or the decision that left it).</summary>
    public string? Reason { get; internal set; }

    /// <summary>The dropped branch this one brings back.</summary>
    public string? Reopens { get; internal set; }

    /// <summary>Why the dropped branch was brought back.</summary>
    public string? ReopenReason { get; internal set; }

    /// <summary>Merged: the branch it went into.</summary>
    public string? Into { get; internal set; }

    /// <summary>The next step on it, as last written.</summary>
    public string? Next { get; internal set; }

    public DateTimeOffset At { get; internal set; }

    /// <summary>When it was dropped, merged or paused (its last state change).</summary>
    public DateTimeOffset StateAt { get; internal set; }

    public bool IsMain { get; internal set; }
}

/// <summary>
/// Every flow, rebuilt from the log. Events that do not fit (a node on a branch that never arrived, an edit of an unknown
/// node) are skipped, so a log from a newer or broken writer still reads.
/// </summary>
public sealed class FlowBook
{
    private readonly Dictionary<string, FlowItem> _flows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FlowNode> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FlowBranch> _branches = new(StringComparer.Ordinal);

    public static FlowBook Empty { get; } = new();

    /// <summary>Flows, the most recently changed first.</summary>
    public IReadOnlyList<FlowItem> Flows { get; private set; } = [];

    public FlowItem? Flow(string id) => _flows.GetValueOrDefault(id);

    public FlowNode? Node(string id) => _nodes.GetValueOrDefault(id);

    public FlowBranch? Branch(string id) => _branches.GetValueOrDefault(id);

    /// <param name="events">In log order.</param>
    public static FlowBook Build(IEnumerable<FlowEvent> events)
    {
        var book = new FlowBook();
        var list = events as IReadOnlyList<FlowEvent> ?? events.ToList();
        // Creations first: an edit, node or state written on a device whose clock ran behind still finds what it is about.
        foreach (var e in list)
        {
            if (e.Type == FlowEventType.FlowCreated) book.CreateFlow(e);
        }
        foreach (var e in list)
        {
            if (e.Type == FlowEventType.BranchCreated) book.CreateBranch(e);
        }
        foreach (var e in list)
        {
            switch (e.Type)
            {
                case FlowEventType.NodeAdded: book.AddNode(e); break;
                case FlowEventType.FlowEdited: book.EditFlow(e); break;
                case FlowEventType.FlowStateChanged: book.SetFlowState(e); break;
                case FlowEventType.NodeEdited: book.EditNode(e); break;
                case FlowEventType.NodeResolved: book.ResolveNode(e); break;
                case FlowEventType.BranchStateChanged: book.SetBranchState(e); break;
                case FlowEventType.BranchEdited: book.EditBranch(e); break;
            }
        }
        book.Flows = book._flows.Values.OrderByDescending(f => f.Updated).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
        return book;
    }

    private void CreateFlow(FlowEvent e)
    {
        if (e.Id.Length == 0 || _flows.ContainsKey(e.Id)) return;
        _flows[e.Id] = new FlowItem(e.Id)
        {
            Title = e.Title ?? "",
            Tags = e.Tags ?? [],
            Created = e.At,
            Updated = e.At,
            MainBranch = e.Branch ?? "",
        };
    }

    private void CreateBranch(FlowEvent e)
    {
        if (e.Id.Length == 0 || _branches.ContainsKey(e.Id) || !_flows.TryGetValue(e.Flow, out var flow)) return;
        var branch = new FlowBranch(e.Id, flow.Id)
        {
            Name = e.Title ?? "",
            From = e.From,
            Reopens = e.Reopens,
            ReopenReason = e.Reopens is null ? null : e.Reason,
            At = e.At,
            StateAt = e.At,
            IsMain = flow.MainBranch == e.Id,
        };
        _branches[e.Id] = branch;
        flow.BranchList.Add(branch);
        Touch(flow, e.At);
    }

    private void AddNode(FlowEvent e)
    {
        if (e.Id.Length == 0 || _nodes.ContainsKey(e.Id) || !_flows.TryGetValue(e.Flow, out var flow)) return;
        if (e.Branch is null || !_branches.TryGetValue(e.Branch, out var branch) || branch.Flow != flow.Id) return;
        var node = new FlowNode(e.Id, flow.Id)
        {
            Kind = FlowKind.IsValid(e.Kind) ? e.Kind! : FlowKind.Work,
            Title = e.Title ?? "",
            Body = e.Body,
            Branch = branch.Id,
            // Only parents already in this flow: the waterfall flows down, never up.
            Parents = (e.Parents ?? []).Where(p => _nodes.TryGetValue(p, out var parent) && parent.Flow == flow.Id).Distinct().ToList(),
            At = e.At,
            By = e.By,
            Session = e.Session,
            Links = e.Links ?? [],
            Considered = e.Considered ?? [],
            Order = flow.NodeList.Count,
        };
        _nodes[e.Id] = node;
        flow.NodeList.Add(node);
        Touch(flow, e.At);
    }

    private void EditFlow(FlowEvent e)
    {
        if (!_flows.TryGetValue(e.Id, out var flow)) return;
        if (!string.IsNullOrWhiteSpace(e.Title)) flow.Title = e.Title;
        if (e.Tags is not null) flow.Tags = e.Tags;
        Touch(flow, e.At);
    }

    private void SetFlowState(FlowEvent e)
    {
        if (!_flows.TryGetValue(e.Id, out var flow) || e.State is not (FlowState.Active or FlowState.Done)) return;
        flow.State = e.State;
        Touch(flow, e.At);
    }

    private void EditNode(FlowEvent e)
    {
        if (!_nodes.TryGetValue(e.Id, out var node)) return;
        if (!string.IsNullOrWhiteSpace(e.Title)) node.Title = e.Title;
        if (e.Body is not null) node.Body = e.Body.Length == 0 ? null : e.Body;
        if (e.Links is not null) node.Links = e.Links;
        node.IsEdited = true;
        Touch(_flows[node.Flow], e.At);
    }

    private void ResolveNode(FlowEvent e)
    {
        if (!_nodes.TryGetValue(e.Id, out var node)) return;
        node.IsResolved = true;
        node.Answer = e.Reason;
        Touch(_flows[node.Flow], e.At);
    }

    private void SetBranchState(FlowEvent e)
    {
        if (!_branches.TryGetValue(e.Id, out var branch)
            || e.State is not (BranchState.Active or BranchState.Paused or BranchState.Dropped or BranchState.Merged)) return;
        branch.State = e.State;
        branch.Reason = e.State == BranchState.Dropped ? e.Reason : branch.Reason;
        branch.Into = e.State == BranchState.Merged ? e.Into : null;
        branch.StateAt = e.At;
        Touch(_flows[branch.Flow], e.At);
    }

    private void EditBranch(FlowEvent e)
    {
        if (!_branches.TryGetValue(e.Id, out var branch)) return;
        if (!string.IsNullOrWhiteSpace(e.Title)) branch.Name = e.Title;
        if (e.Body is not null) branch.Next = e.Body.Length == 0 ? null : e.Body;
        Touch(_flows[branch.Flow], e.At);
    }

    private static void Touch(FlowItem flow, DateTimeOffset at)
    {
        if (at > flow.Updated) flow.Updated = at;
    }
}
