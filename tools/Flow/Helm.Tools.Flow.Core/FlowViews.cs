namespace Helm.Tools.Flow;

/// <summary>How much of the waterfall is shown.</summary>
public enum FlowLevel
{
    /// <summary>Every node.</summary>
    Full,

    /// <summary>The backbone: start, forks, merges, decisions, dropped branches, the end.</summary>
    Skeleton,
}

/// <summary>Only one sort of node (with the start, so the waterfall keeps its top).</summary>
public enum FlowFilter
{
    None,
    Decisions,
    Dropped,
    Open,
}

/// <summary>Which nodes a level and a filter show, search, and the way to a node.</summary>
public static class FlowViews
{
    public static Func<FlowNode, bool> Shows(FlowItem flow, FlowLevel level, FlowFilter filter)
    {
        var forks = flow.Branches.Where(b => b.From is not null).Select(b => b.From!).ToHashSet(StringComparer.Ordinal);
        var firstOfBranch = new HashSet<string>(StringComparer.Ordinal);
        var lastOfBranch = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in flow.Nodes)
        {
            if (!lastOfBranch.ContainsKey(n.Branch)) firstOfBranch.Add(n.Id);
            lastOfBranch[n.Branch] = n.Id;
        }
        var dropEnds = flow.Branches.Where(b => b.State == BranchState.Dropped && lastOfBranch.ContainsKey(b.Id))
            .Select(b => lastOfBranch[b.Id]).ToHashSet(StringComparer.Ordinal);
        var dropped = flow.Branches.Where(b => b.State == BranchState.Dropped).Select(b => b.Id).ToHashSet(StringComparer.Ordinal);

        bool Backbone(FlowNode n) =>
            n.Kind is FlowKind.Start or FlowKind.Decision or FlowKind.End
            || n.Parents.Count > 1 || forks.Contains(n.Id) || firstOfBranch.Contains(n.Id) || dropEnds.Contains(n.Id);

        bool Filtered(FlowNode n) => filter switch
        {
            FlowFilter.Decisions => n.Kind == FlowKind.Decision,
            FlowFilter.Dropped => dropped.Contains(n.Branch) || forks.Contains(n.Id) && flow.Branches.Any(b => b.From == n.Id && dropped.Contains(b.Id)),
            FlowFilter.Open => n.IsOpen,
            _ => true,
        };

        return n => (n.Kind == FlowKind.Start || Filtered(n)) && (level == FlowLevel.Full || filter != FlowFilter.None || Backbone(n));
    }

    /// <summary>Nodes whose title, text or answer holds every word of <paramref name="query"/> (case and accents ignored).</summary>
    public static IReadOnlyList<FlowNode> Search(FlowItem flow, string? query)
    {
        var words = Fold(query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];
        return flow.Nodes.Where(n =>
        {
            var text = Fold($"{n.Title} {n.Body} {n.Answer}");
            return words.All(w => text.Contains(w, StringComparison.Ordinal));
        }).ToList();
    }

    /// <summary>The node and every node it came from, up to the start: the way that led to it.</summary>
    public static IReadOnlySet<string> PathTo(FlowItem flow, string nodeId)
    {
        var byId = flow.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var branches = flow.Branches.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var previous = new Dictionary<string, string>(StringComparer.Ordinal);
        var last = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in flow.Nodes)
        {
            if (last.TryGetValue(n.Branch, out var p)) previous[n.Id] = p;
            last[n.Branch] = n.Id;
        }
        var path = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(nodeId);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!path.Add(id) || !byId.TryGetValue(id, out var n)) continue;
            if (n.Parents.Count > 0)
            {
                foreach (var p in n.Parents) stack.Push(p);
            }
            else if (previous.TryGetValue(id, out var prev)) stack.Push(prev);
            else if (branches.TryGetValue(n.Branch, out var b) && b.From is { } from) stack.Push(from);
        }
        return path;
    }

    /// <summary>Lower case without Vietnamese accents (đ → d), so "quyet dinh" finds "Quyết định".</summary>
    public static string Fold(string text)
    {
        var d = text.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var b = new System.Text.StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            b.Append(c == 'đ' ? 'd' : c);
        }
        return b.ToString();
    }
}

/// <summary>A live branch as "Now" shows it: where it stopped and what comes next.</summary>
public sealed record FlowNowBranch(FlowBranch Branch, FlowNode? Tail, int Nodes);

/// <summary>
/// "Now": what a flow needs from its reader the moment it opens. The live branches (where each stopped, its next step),
/// what waits for an answer (open questions, left-off thoughts), and what is new since the last look.
/// </summary>
public sealed record FlowNow(
    IReadOnlyList<FlowNowBranch> Branches,
    IReadOnlyList<FlowNode> Open,
    IReadOnlyList<FlowNode> New,
    IReadOnlyList<FlowNode> RecentDecisions)
{
    /// <param name="lastSeen">When the reader last looked at this flow (null: never; nothing counts as new then).</param>
    /// <param name="me">The reader: their own writes are never "new".</param>
    public static FlowNow Of(FlowItem flow, DateTimeOffset? lastSeen, string me = FlowAuthor.Me)
    {
        var branches = flow.Branches.Where(b => b.IsLive)
            .Select(b => new FlowNowBranch(b, flow.Tail(b.Id), flow.Nodes.Count(n => n.Branch == b.Id)))
            .OrderByDescending(b => b.Branch.IsMain).ThenBy(b => b.Branch.State == BranchState.Paused)
            .ThenByDescending(b => b.Tail?.At ?? b.Branch.At)
            .ToList();
        var open = flow.Nodes.Where(n => n.IsOpen && flow.Branch(n.Branch) is { IsLive: true }).Reverse().ToList();
        var fresh = lastSeen is { } seen ? flow.Nodes.Where(n => n.At > seen && n.By != me).ToList() : [];
        var decisions = flow.Nodes.Where(n => n.Kind == FlowKind.Decision).TakeLast(3).Reverse().ToList();
        return new FlowNow(branches, open, fresh, decisions);
    }
}
