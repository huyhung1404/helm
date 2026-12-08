namespace Helm.Tools.Flow;

/// <summary>A node's place in the waterfall: its row (top to bottom) and its lane (left to right).</summary>
public sealed record FlowRow(int Index, int Lane, FlowNode Node, FlowBranch Branch)
{
    /// <summary>On a dropped branch: drawn faded.</summary>
    public bool IsFaded => Branch.State == BranchState.Dropped;

    /// <summary>The last shown node of a branch that still flows on.</summary>
    public bool IsLiveTail { get; init; }

    /// <summary>The first shown node of a branch other than the main one (where its name is shown).</summary>
    public bool IsBranchStart { get; init; }

    /// <summary>The last shown node of a dropped branch (where its reason is shown).</summary>
    public bool IsDropEnd { get; init; }
}

public enum FlowEdgeKind
{
    /// <summary>Down its own lane.</summary>
    Straight,

    /// <summary>A branch leaving its parent: bends out right under the parent, then runs down its own lane.</summary>
    Fork,

    /// <summary>A branch joining another: runs down its own lane, then bends in just above the node it joins.</summary>
    Merge,

    /// <summary>A reopened branch pointing back at the dropped one it brings back (dashed, takes no lane).</summary>
    Reopen,
}

public sealed record FlowEdge(int FromRow, int FromLane, int ToRow, int ToLane, FlowEdgeKind Kind, bool IsFaded);

/// <summary>
/// The waterfall's geometry for the nodes shown: rows, lanes and the edges between them. Hidden nodes (skeleton,
/// filters) are skipped and their edges joined to the nearest shown ancestor, so the shape stays true. Lanes are
/// reused once a branch ended, so a long flow with many short branches stays narrow.
/// </summary>
public sealed class FlowLayout
{
    private FlowLayout(IReadOnlyList<FlowRow> rows, IReadOnlyList<FlowEdge> edges, int lanes)
    {
        Rows = rows;
        Edges = edges;
        LaneCount = lanes;
        ById = rows.ToDictionary(r => r.Node.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<FlowRow> Rows { get; }

    public IReadOnlyList<FlowEdge> Edges { get; }

    public int LaneCount { get; }

    public IReadOnlyDictionary<string, FlowRow> ById { get; }

    public static FlowLayout Empty { get; } = new([], [], 0);

    /// <param name="show">Which nodes are shown (null: all).</param>
    public static FlowLayout Build(FlowItem flow, Func<FlowNode, bool>? show = null)
    {
        var nodes = flow.Nodes;
        if (nodes.Count == 0) return Empty;
        var byId = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var branches = flow.Branches.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var shown = nodes.Where(n => show is null || show(n)).ToList();
        if (shown.Count == 0) return Empty;
        var rowOf = new Dictionary<string, int>(shown.Count, StringComparer.Ordinal);
        for (var i = 0; i < shown.Count; i++) rowOf[shown[i].Id] = i;

        // Each node's parents: written ones, else the node before it on its branch, else the branch's fork point.
        var previousOnBranch = new Dictionary<string, string>(StringComparer.Ordinal);
        var lastOnBranch = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in nodes)
        {
            if (lastOnBranch.TryGetValue(n.Branch, out var prev)) previousOnBranch[n.Id] = prev;
            lastOnBranch[n.Branch] = n.Id;
        }
        IReadOnlyList<string> ParentsOf(FlowNode n)
        {
            if (n.Parents.Count > 0) return n.Parents;
            if (previousOnBranch.TryGetValue(n.Id, out var prev)) return [prev];
            return branches.TryGetValue(n.Branch, out var b) && b.From is { } from && byId.ContainsKey(from) ? [from] : [];
        }

        // The nearest shown ancestors of a hidden parent (memoised: a long hidden run is walked once).
        var shownAncestors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string> Visible(string id)
        {
            if (rowOf.ContainsKey(id)) return [id];
            if (shownAncestors.TryGetValue(id, out var known)) return known;
            shownAncestors[id] = [];   // a cycle (a broken log) ends here
            var found = new List<string>();
            if (byId.TryGetValue(id, out var node))
            {
                foreach (var p in ParentsOf(node))
                {
                    foreach (var a in Visible(p)) if (!found.Contains(a)) found.Add(a);
                }
            }
            shownAncestors[id] = found;
            return found;
        }

        var parents = new List<string>[shown.Count];
        for (var i = 0; i < shown.Count; i++)
        {
            var list = new List<string>();
            foreach (var p in ParentsOf(shown[i]))
            {
                foreach (var a in Visible(p))
                {
                    if (!list.Contains(a) && rowOf[a] < i) list.Add(a);
                }
            }
            parents[i] = list;
        }

        // Each branch's rows: from its fork (where it bends out) to its last node or the merge it runs down to.
        var span = new Dictionary<string, (int Start, int End, int First, int Last)>(StringComparer.Ordinal);
        for (var i = 0; i < shown.Count; i++)
        {
            var b = shown[i].Branch;
            span[b] = span.TryGetValue(b, out var s) ? s with { End = Math.Max(s.End, i), Last = i } : (i, i, i, i);
        }
        for (var i = 0; i < shown.Count; i++)
        {
            var b = shown[i].Branch;
            foreach (var p in parents[i])
            {
                var pb = byId[p].Branch;
                if (pb == b) continue;
                var pr = rowOf[p];
                if (span[b].First == i) span[b] = span[b] with { Start = Math.Min(span[b].Start, pr) };   // fork into b
                else span[pb] = span[pb] with { End = Math.Max(span[pb].End, i) };                       // merge from pb
            }
        }

        // Lanes: the main branch keeps lane 0; the others take the leftmost lane free for their whole span.
        var lane = new Dictionary<string, int>(StringComparer.Ordinal);
        var laneEnds = new List<int> { int.MaxValue };   // lane 0 is the main branch's for good
        if (span.ContainsKey(flow.MainBranch)) lane[flow.MainBranch] = 0;
        foreach (var (branch, s) in span.Where(kv => kv.Key != flow.MainBranch).OrderBy(kv => kv.Value.Start).ThenBy(kv => kv.Value.First))
        {
            var free = -1;
            for (var l = 1; l < laneEnds.Count; l++)
            {
                if (laneEnds[l] < s.Start) { free = l; break; }
            }
            if (free < 0) { free = laneEnds.Count; laneEnds.Add(0); }
            laneEnds[free] = s.End;
            lane[branch] = free;
        }
        // A flow whose main branch is all hidden still starts at the left.
        if (!span.ContainsKey(flow.MainBranch) && lane.Count > 0 && !lane.ContainsValue(0))
        {
            foreach (var k in lane.Keys.ToList()) lane[k]--;
        }

        var rows = new FlowRow[shown.Count];
        for (var i = 0; i < shown.Count; i++)
        {
            var n = shown[i];
            var branch = branches[n.Branch];
            var s = span[n.Branch];
            rows[i] = new FlowRow(i, lane[n.Branch], n, branch)
            {
                IsBranchStart = s.First == i && !branch.IsMain,
                IsLiveTail = s.Last == i && branch.IsLive && !flow.IsDone && n.Kind != FlowKind.End,
                IsDropEnd = s.Last == i && branch.State == BranchState.Dropped,
            };
        }

        var edges = new List<FlowEdge>();
        for (var i = 0; i < shown.Count; i++)
        {
            foreach (var p in parents[i])
            {
                var pr = rowOf[p];
                var from = rows[pr];
                var to = rows[i];
                var faded = from.IsFaded || to.IsFaded;
                var kind = from.Lane == to.Lane ? FlowEdgeKind.Straight
                    : span[to.Node.Branch].First == i && from.Node.Branch != to.Node.Branch ? FlowEdgeKind.Fork
                    : FlowEdgeKind.Merge;
                edges.Add(new FlowEdge(pr, from.Lane, i, to.Lane, kind, faded));
            }
        }
        // A reopened branch points back at the end of the dropped one it brings back.
        foreach (var branch in flow.Branches.Where(b => b.Reopens is not null && span.ContainsKey(b.Id)))
        {
            if (span.TryGetValue(branch.Reopens!, out var old))
            {
                var first = span[branch.Id].First;
                if (old.Last < first) edges.Add(new FlowEdge(old.Last, rows[old.Last].Lane, first, rows[first].Lane, FlowEdgeKind.Reopen, false));
            }
        }

        return new FlowLayout(rows, edges, lane.Count == 0 ? 0 : lane.Values.Max() + 1);
    }
}
