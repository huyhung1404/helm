namespace Helm.Tools.Flow.Tests;

/// <summary>The waterfall's shape: lanes, forks and merges, hidden nodes, the views over it, and "Now".</summary>
public sealed class FlowLayoutTests
{
    private readonly MemoryLog _log = new();
    private readonly StepClock _clock = new(DateTimeOffset.Parse("2026-12-08T09:00:00+07:00", System.Globalization.CultureInfo.InvariantCulture));
    private readonly FlowStore _store;

    public FlowLayoutTests() => _store = new FlowStore(_log, _clock.Next);

    private FlowItem Flow(string id) => _store.Book.Flow(id)!;

    [Fact]
    public void A_straight_flow_is_one_lane_top_to_bottom()
    {
        var flow = _store.CreateFlow("Flow");
        _store.AddNode(flow, FlowKind.Talk, "a");
        _store.AddNode(flow, FlowKind.Idea, "b");

        var layout = FlowLayout.Build(Flow(flow));
        Assert.Equal(1, layout.LaneCount);
        Assert.Equal([0, 1, 2], layout.Rows.Select(r => r.Index));
        Assert.All(layout.Edges, e => Assert.Equal(FlowEdgeKind.Straight, e.Kind));
        Assert.Equal(2, layout.Edges.Count);
        Assert.True(layout.Rows[^1].IsLiveTail);
    }

    [Fact]
    public void A_branch_takes_its_own_lane_forks_out_and_merges_back()
    {
        var flow = _store.CreateFlow("Flow");
        var idea = _store.AddNode(flow, FlowKind.Idea, "Auto lanes");
        var (branch, first) = _store.Branch(flow, idea, "MCP", "Claude writes");
        _store.AddNode(flow, FlowKind.Work, "Layout on main");
        _store.AddNode(flow, FlowKind.Work, "Tools", branchId: branch);
        var merge = _store.Merge(branch, Flow(flow).MainBranch, "MVP");

        var layout = FlowLayout.Build(Flow(flow));
        Assert.Equal(2, layout.LaneCount);
        Assert.Equal(1, layout.ById[first].Lane);
        Assert.True(layout.ById[first].IsBranchStart);
        Assert.Equal(0, layout.ById[merge].Lane);
        Assert.Contains(layout.Edges, e => e.Kind == FlowEdgeKind.Fork && e.FromRow == layout.ById[idea].Index && e.ToRow == layout.ById[first].Index);
        Assert.Contains(layout.Edges, e => e.Kind == FlowEdgeKind.Merge && e.FromLane == 1 && e.ToRow == layout.ById[merge].Index);
        // Merged: the branch does not flow on.
        Assert.DoesNotContain(layout.Rows, r => r.Lane == 1 && r.IsLiveTail);
    }

    [Fact]
    public void A_lane_is_reused_once_its_branch_has_ended()
    {
        var flow = _store.CreateFlow("Flow");
        var main = Flow(flow).MainBranch;
        for (var i = 0; i < 5; i++)
        {
            var at = _store.AddNode(flow, FlowKind.Work, $"step {i}");
            var (b, _) = _store.Branch(flow, at, $"try {i}", "idea");
            _store.Merge(b, main, $"merged {i}");
        }

        Assert.Equal(2, FlowLayout.Build(Flow(flow)).LaneCount);
    }

    [Fact]
    public void Branches_alive_at_the_same_time_sit_side_by_side()
    {
        var flow = _store.CreateFlow("Flow");
        var start = Flow(flow).Nodes[0].Id;
        var (a, _) = _store.Branch(flow, start, "A", "a");
        var (b, _) = _store.Branch(flow, start, "B", "b");
        _store.AddNode(flow, FlowKind.Work, "a2", branchId: a);
        _store.AddNode(flow, FlowKind.Work, "b2", branchId: b);

        var layout = FlowLayout.Build(Flow(flow));
        var lanes = layout.Rows.GroupBy(r => r.Node.Branch).ToDictionary(g => g.Key, g => g.Select(r => r.Lane).Distinct().Single());
        Assert.NotEqual(lanes[a], lanes[b]);
        Assert.Equal(3, layout.LaneCount);
    }

    [Fact]
    public void A_reopened_branch_points_back_at_the_dropped_one_and_the_dropped_one_is_faded()
    {
        var flow = _store.CreateFlow("Flow");
        var start = Flow(flow).Nodes[0].Id;
        var (old, oldFirst) = _store.Branch(flow, start, "Web", "WebView");
        _store.Drop(old, "Two UI stacks");
        _store.AddNode(flow, FlowKind.Work, "Packages");
        var (_, first) = _store.Reopen(old, "Charts");

        var layout = FlowLayout.Build(Flow(flow));
        Assert.True(layout.ById[oldFirst].IsFaded);
        Assert.True(layout.ById[oldFirst].IsDropEnd);
        Assert.Contains(layout.Edges, e => e.Kind == FlowEdgeKind.Reopen && e.FromRow == layout.ById[oldFirst].Index && e.ToRow == layout.ById[first].Index);
    }

    [Fact]
    public void The_skeleton_keeps_the_backbone_and_joins_edges_over_what_it_hides()
    {
        var flow = _store.CreateFlow("Flow");
        _store.AddNode(flow, FlowKind.Talk, "talk 1");
        var fork = _store.AddNode(flow, FlowKind.Work, "work 1");
        var (b, first) = _store.Branch(flow, fork, "B", "idea");
        _store.AddNode(flow, FlowKind.Work, "hidden on B", branchId: b);
        _store.Drop(b, "no");
        _store.AddNode(flow, FlowKind.Talk, "talk 2");
        var decision = _store.Decide(flow, "Go on");
        _store.AddNode(flow, FlowKind.Work, "after");

        var f = Flow(flow);
        var layout = FlowLayout.Build(f, FlowViews.Shows(f, FlowLevel.Skeleton, FlowFilter.None));
        var shown = layout.Rows.Select(r => r.Node.Title).ToList();
        Assert.Equal([f.Nodes[0].Title, "work 1", "idea", "hidden on B", "Go on"], shown);
        // The decision hangs from the fork point: the talk between them is hidden.
        Assert.Contains(layout.Edges, e => e.FromRow == layout.ById[fork].Index && e.ToRow == layout.ById[decision].Index);
        Assert.Contains(layout.Edges, e => e.FromRow == layout.ById[fork].Index && e.ToRow == layout.ById[first].Index && e.Kind == FlowEdgeKind.Fork);
    }

    [Fact]
    public void Filters_show_one_sort_of_node_under_the_start()
    {
        var flow = _store.CreateFlow("Flow");
        var q = _store.AddNode(flow, FlowKind.Question, "Per problem?");
        _store.AddNode(flow, FlowKind.Work, "x");
        _store.Decide(flow, "Lanes");
        _store.AddNode(flow, FlowKind.LeftOff, "Thinking about node size");
        _store.Resolve(q, "yes");

        var f = Flow(flow);
        Assert.Equal(["Flow", "Lanes"], FlowLayout.Build(f, FlowViews.Shows(f, FlowLevel.Full, FlowFilter.Decisions)).Rows.Select(r => r.Node.Title));
        Assert.Equal(["Flow", "Thinking about node size"], FlowLayout.Build(f, FlowViews.Shows(f, FlowLevel.Full, FlowFilter.Open)).Rows.Select(r => r.Node.Title));
    }

    [Fact]
    public void Search_ignores_case_and_vietnamese_accents()
    {
        var flow = _store.CreateFlow("Flow");
        _store.AddNode(flow, FlowKind.Decision, "Quyết định: một flow là một vấn đề");
        _store.AddNode(flow, FlowKind.Work, "Đã làm lõi", body: "đồng bộ E2EE");

        Assert.Single(FlowViews.Search(Flow(flow), "quyet dinh"));
        Assert.Single(FlowViews.Search(Flow(flow), "DONG BO"));
        Assert.Empty(FlowViews.Search(Flow(flow), "android"));
        Assert.Empty(FlowViews.Search(Flow(flow), "  "));
    }

    [Fact]
    public void The_path_to_a_node_runs_up_both_sides_of_a_merge_to_the_start()
    {
        var flow = _store.CreateFlow("Flow");
        var a = _store.AddNode(flow, FlowKind.Idea, "a");
        var (b, first) = _store.Branch(flow, a, "B", "b1");
        var side = _store.AddNode(flow, FlowKind.Work, "main side");
        var merge = _store.Merge(b, Flow(flow).MainBranch, "m");
        var unrelated = _store.AddNode(flow, FlowKind.Work, "after");

        var path = FlowViews.PathTo(Flow(flow), merge);
        Assert.Contains(first, path);
        Assert.Contains(side, path);
        Assert.Contains(Flow(flow).Nodes[0].Id, path);
        Assert.DoesNotContain(unrelated, path);
    }

    [Fact]
    public void Now_shows_live_branches_open_items_and_what_others_wrote_since_the_last_look()
    {
        var flow = _store.CreateFlow("Flow");
        var start = Flow(flow).Nodes[0].Id;
        var (side, _) = _store.Branch(flow, start, "Side", "idea");
        var (gone, _) = _store.Branch(flow, start, "Gone", "idea");
        _store.EditBranch(side, next: "Try the MCP tools");
        var q = _store.AddNode(flow, FlowKind.Question, "Ask Hùng?", branchId: gone);
        _store.Drop(gone, "no");
        var seen = _clock.Peek;
        var mine = _store.AddNode(flow, FlowKind.LeftOff, "Was thinking about colours");
        var claude = _store.AddNode(flow, FlowKind.Work, "Wrote the layout", by: FlowAuthor.Claude);

        var now = FlowNow.Of(Flow(flow), seen);
        Assert.Equal(["Main", "Side"], now.Branches.Select(b => b.Branch.Name));
        Assert.Equal("Try the MCP tools", now.Branches[1].Branch.Next);
        // An open question on a dropped branch no longer waits.
        Assert.Equal([mine], now.Open.Select(n => n.Id));
        Assert.Equal([claude], now.New.Select(n => n.Id));
        Assert.DoesNotContain(q, now.Open.Select(n => n.Id));
        Assert.Empty(FlowNow.Of(Flow(flow), null).New);
    }
}
