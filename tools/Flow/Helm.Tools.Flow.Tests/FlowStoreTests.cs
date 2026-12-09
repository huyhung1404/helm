namespace Helm.Tools.Flow.Tests;

/// <summary>Writing a flow: nodes, branches, decisions, dropping and reopening, finishing; what is refused.</summary>
public sealed class FlowStoreTests
{
    private readonly MemoryLog _log = new();
    private readonly StepClock _clock = new(DateTimeOffset.Parse("2026-12-08T09:00:00+07:00", System.Globalization.CultureInfo.InvariantCulture));
    private readonly FlowStore _store;

    public FlowStoreTests() => _store = new FlowStore(_log, _clock.Next);

    [Fact]
    public void A_new_flow_has_its_main_branch_and_a_start_node()
    {
        var id = _store.CreateFlow("Tool packages", tags: ["Helm"]);

        var flow = _store.Book.Flow(id)!;
        Assert.Equal("Tool packages", flow.Title);
        Assert.Equal(["Helm"], flow.Tags);
        var main = Assert.Single(flow.Branches);
        Assert.True(main.IsMain);
        var start = Assert.Single(flow.Nodes);
        Assert.Equal(FlowKind.Start, start.Kind);
        Assert.Equal(main.Id, start.Branch);
    }

    [Fact]
    public void Nodes_go_on_from_the_end_of_their_branch()
    {
        var flow = _store.CreateFlow("Flow");
        var a = _store.AddNode(flow, FlowKind.Talk, "The problem is lost context");
        var b = _store.AddNode(flow, FlowKind.Idea, "Lanes like git log --graph", body: "No drag and drop");

        var book = _store.Book;
        Assert.Equal([book.Flow(flow)!.Nodes[0].Id], book.Node(a)!.Parents);
        Assert.Equal([a], book.Node(b)!.Parents);
        Assert.Equal("No drag and drop", book.Node(b)!.Body);
    }

    [Fact]
    public void A_branch_forks_from_a_node_and_merges_back_with_both_ends_as_parents()
    {
        var flow = _store.CreateFlow("Flow");
        var idea = _store.AddNode(flow, FlowKind.Idea, "Auto lanes");
        var (branch, first) = _store.Branch(flow, idea, "MCP first", "Claude writes through MCP");
        var onMain = _store.AddNode(flow, FlowKind.Work, "Lane layout");
        var merge = _store.Merge(branch, _store.Book.Flow(flow)!.MainBranch, "MVP = lanes + MCP");

        var book = _store.Book;
        Assert.Equal([idea], book.Node(first)!.Parents);
        Assert.Equal([onMain, first], book.Node(merge)!.Parents);
        Assert.Equal(BranchState.Merged, book.Branch(branch)!.State);
        Assert.Equal(book.Flow(flow)!.MainBranch, book.Branch(branch)!.Into);
        Assert.Equal(FlowKind.Decision, book.Node(merge)!.Kind);
    }

    [Fact]
    public void A_dropped_branch_keeps_its_reason_and_takes_no_more_nodes()
    {
        var flow = _store.CreateFlow("Flow");
        var start = _store.Book.Flow(flow)!.Nodes[0].Id;
        var (branch, _) = _store.Branch(flow, start, "Free canvas", "Drag nodes anywhere");

        Assert.Throws<FlowException>(() => _store.Drop(branch, " "));
        _store.Drop(branch, "Keeping a layout tidy is the work we want to avoid");

        var dropped = _store.Book.Branch(branch)!;
        Assert.Equal(BranchState.Dropped, dropped.State);
        Assert.Equal("Keeping a layout tidy is the work we want to avoid", dropped.Reason);
        var refused = Assert.Throws<FlowException>(() => _store.AddNode(flow, FlowKind.Work, "More", branchId: branch));
        Assert.Contains("reopen", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reopening_never_changes_the_dropped_branch_and_says_why_it_is_back()
    {
        var flow = _store.CreateFlow("Flow");
        var start = _store.Book.Flow(flow)!.Nodes[0].Id;
        var (old, _) = _store.Branch(flow, start, "Web in a WebView", "HTML pages");
        _store.Drop(old, "Two UI stacks");
        var tail = _store.AddNode(flow, FlowKind.Work, "Packages built");

        var (again, first) = _store.Reopen(old, "Charts are easier in HTML");

        var book = _store.Book;
        Assert.Equal(BranchState.Dropped, book.Branch(old)!.State);
        Assert.Equal("Two UI stacks", book.Branch(old)!.Reason);
        var back = book.Branch(again)!;
        Assert.Equal(old, back.Reopens);
        Assert.Equal("Charts are easier in HTML", back.ReopenReason);
        Assert.Equal("Web in a WebView", back.Name);
        Assert.Equal([tail], book.Node(first)!.Parents);
        Assert.Equal("Charts are easier in HTML", book.Node(first)!.Body);
    }

    [Fact]
    public void A_decision_drops_the_branches_it_weighed_with_itself_as_the_reason()
    {
        var flow = _store.CreateFlow("Where tools live");
        var start = _store.Book.Flow(flow)!.Nodes[0].Id;
        var (repo, _) = _store.Branch(flow, start, "A repo per tool", "Separate repos");
        var (folder, _) = _store.Branch(flow, start, "tools/ in Helm", "One repo");

        var decision = _store.Decide(flow, "tools/ in Helm", "One CI, one Gallery", branchId: folder, considered: [repo]);

        var book = _store.Book;
        Assert.Equal(FlowKind.Decision, book.Node(decision)!.Kind);
        Assert.Equal("One CI, one Gallery", book.Node(decision)!.Body);
        Assert.Equal([repo], book.Node(decision)!.Considered);
        Assert.Equal(BranchState.Dropped, book.Branch(repo)!.State);
        Assert.Equal("Không chọn: tools/ in Helm", book.Branch(repo)!.Reason);
        Assert.True(book.Branch(folder)!.IsLive);
        Assert.Throws<FlowException>(() => _store.Decide(flow, "x", branchId: folder, considered: [folder]));
    }

    [Fact]
    public void Questions_and_left_off_thoughts_stay_open_until_resolved()
    {
        var flow = _store.CreateFlow("Flow");
        var question = _store.AddNode(flow, FlowKind.Question, "One flow per problem or per project?");
        var work = _store.AddNode(flow, FlowKind.Work, "Model written");

        Assert.True(_store.Book.Node(question)!.IsOpen);
        Assert.Throws<FlowException>(() => _store.Resolve(work, "x"));
        _store.Resolve(question, "Per problem, with project tags");

        var node = _store.Book.Node(question)!;
        Assert.False(node.IsOpen);
        Assert.Equal("Per problem, with project tags", node.Answer);
        Assert.Throws<FlowException>(() => _store.Resolve(question, "again"));
    }

    [Fact]
    public void A_finished_flow_ends_on_its_main_branch_takes_nothing_until_reopened_and_flows_on()
    {
        var flow = _store.CreateFlow("Flow");
        _store.AddNode(flow, FlowKind.Work, "Shipped");
        var end = _store.Complete(flow, "Flow 0.1 out");

        var book = _store.Book;
        Assert.True(book.Flow(flow)!.IsDone);
        Assert.Equal(FlowKind.End, book.Node(end)!.Kind);
        Assert.Throws<FlowException>(() => _store.AddNode(flow, FlowKind.Work, "x"));

        _store.ReopenFlow(flow);
        var next = _store.AddNode(flow, FlowKind.Idea, "Android next");
        Assert.Equal([end], _store.Book.Node(next)!.Parents);
    }

    [Fact]
    public void Edits_keep_the_latest_title_and_mark_the_node_edited()
    {
        var flow = _store.CreateFlow("Flow");
        var node = _store.AddNode(flow, FlowKind.Idea, "Lanes");
        _store.EditNode(node, title: "Auto lanes", body: "like git log");

        var n = _store.Book.Node(node)!;
        Assert.Equal("Auto lanes", n.Title);
        Assert.Equal("like git log", n.Body);
        Assert.True(n.IsEdited);
    }

    [Fact]
    public void Who_wrote_it_and_from_which_session_is_kept()
    {
        var flow = _store.CreateFlow("Flow", by: FlowAuthor.Claude, session: "s-1");
        var node = _store.AddNode(flow, FlowKind.Talk, "Read the transcript", by: FlowAuthor.Claude, session: "s-1");

        Assert.Equal(FlowAuthor.Claude, _store.Book.Node(node)!.By);
        Assert.Equal("s-1", _store.Book.Node(node)!.Session);
    }

    [Fact]
    public void Events_that_arrive_before_what_they_are_about_still_read()
    {
        // Another device's clock ran behind: its node sorts before the branch it is on.
        var flow = _store.CreateFlow("Flow");
        var start = _store.Book.Flow(flow)!.Nodes[0].Id;
        var (branch, _) = _store.Branch(flow, start, "B", "first");
        var late = new FlowEvent { Type = FlowEventType.NodeAdded, Flow = flow, Id = "late", Branch = branch, Kind = FlowKind.Work, Title = "From the phone", At = _clock.Next() };
        _log.Insert(1, late);

        var node = _store.Book.Node("late")!;
        Assert.Equal(branch, node.Branch);
        // Unknown references are skipped, never fatal.
        _log.Add(new FlowEvent { Type = FlowEventType.NodeEdited, Flow = flow, Id = "missing", Title = "x", At = _clock.Next() });
        _log.Add(new FlowEvent { Type = "from-a-newer-flow", Flow = flow, Id = "x", At = _clock.Next() });
        Assert.NotNull(_store.Book.Flow(flow));
    }

    [Fact]
    public void Flows_are_listed_most_recently_changed_first()
    {
        var older = _store.CreateFlow("Older");
        var newer = _store.CreateFlow("Newer");
        Assert.Equal([newer, older], _store.Book.Flows.Select(f => f.Id));

        _store.AddNode(older, FlowKind.Work, "Touched");
        Assert.Equal([older, newer], _store.Book.Flows.Select(f => f.Id));
    }
}
