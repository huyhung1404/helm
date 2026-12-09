using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Tools.Flow;

/// <summary>A flow in the switcher row.</summary>
public sealed partial class FlowCard(FlowItem flow) : ObservableObject
{
    public FlowItem Flow { get; } = flow;

    public string Id => Flow.Id;

    public string Title => Flow.Title;

    public string Initial => Flow.Title.Length > 0 ? char.ToUpperInvariant(Flow.Title[0]).ToString() : "?";

    public string Summary
    {
        get
        {
            var live = Flow.Branches.Count(b => b.IsLive);
            var open = Flow.Nodes.Count(n => n.IsOpen);
            var parts = new List<string> { Flow.IsDone ? $"xong {FlowText.When(Flow.Updated)}" : $"{live} nhánh" };
            if (open > 0) parts.Add($"{open} đang mở");
            return string.Join(" · ", parts);
        }
    }

    public bool HasOpen => Flow.Nodes.Any(n => n.IsOpen);

    public bool IsDone => Flow.IsDone;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>A live branch on Now.</summary>
public sealed record NowBranch(FlowNowBranch Item)
{
    public string Name => Item.Branch.IsMain ? FlowText.MainBranch : Item.Branch.Name;

    public string State => Item.Branch.State == BranchState.Paused ? "Tạm dừng" : $"{Item.Nodes} mốc";

    public string Last => Item.Tail is { } t ? $"{FlowKind.Label(t.Kind)}: {t.Title}" : "";

    public string? Next => Item.Branch.Next;

    public bool HasNext => !string.IsNullOrWhiteSpace(Item.Branch.Next);

    public string When => Item.Tail is { } t ? FlowText.When(t.At) : "";

    public bool IsPaused => Item.Branch.State == BranchState.Paused;
}

/// <summary>A node listed on Now (open, new, a recent decision).</summary>
public sealed record NowNode(FlowNode Node, string BranchName)
{
    public string Kind => FlowKind.Label(Node.Kind);

    public string Title => Node.Title;

    public string Meta => $"{Kind} · {BranchName} · {FlowText.When(Node.At)}{(Node.By == FlowAuthor.Me ? "" : $" · {FlowText.Author(Node.By)}")}";
}

/// <summary>A node kind to pick when adding by hand.</summary>
public sealed partial class KindOption(string kind) : ObservableObject
{
    public string Kind { get; } = kind;

    public string Label => FlowKind.Label(Kind);

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>A branch to pick (where a node goes, what a branch merges into).</summary>
public sealed record BranchOption(FlowBranch Branch)
{
    public string Name => Branch.IsMain ? FlowText.MainBranch : Branch.Name;

    public override string ToString() => Name;
}

/// <summary>
/// Flow's page: which flow, its "Now" and its waterfall side by side (one under the other on a phone), adding by hand.
/// Rebuilt from the store after every change, wherever it came from (this page, a sync, an agent).
/// </summary>
public sealed partial class FlowViewModel : ObservableObject
{
    private readonly FlowStore _store;
    private readonly IFlowSeen _seen;
    private readonly Action<Action> _post;
    private DateTimeOffset? _seenBefore;
    private string? _flowId;
    private bool _refreshQueued;

    private readonly Action? _seed;

    /// <param name="seed">Developer mode only: fills the (test) data with made-up flows.</param>
    public FlowViewModel(FlowStore store, IFlowSeen seen, Action<Action> post, Action? seed = null)
    {
        _store = store;
        _seen = seen;
        _post = post;
        _seed = seed;
        foreach (var kind in FlowKind.Addable) Kinds.Add(new KindOption(kind) { IsSelected = kind == FlowKind.Work });
        _store.Changed += (_, _) => QueueRefresh();
        Refresh();
        if (Flows.FirstOrDefault() is { } first) Open(first.Id);
    }

    public FlowStore Store => _store;

    public ObservableCollection<FlowCard> Flows { get; } = [];

    public ObservableCollection<KindOption> Kinds { get; } = [];

    public ObservableCollection<BranchOption> LiveBranches { get; } = [];

    public ObservableCollection<NowBranch> NowBranches { get; } = [];

    public ObservableCollection<NowNode> NowOpen { get; } = [];

    public ObservableCollection<NowNode> NowNew { get; } = [];

    public ObservableCollection<NowNode> NowDecisions { get; } = [];

    /// <summary>The open flow (null: none yet, or none in this tab).</summary>
    public FlowItem? Flow { get; private set; }

    public bool HasFlow => Flow is not null;

    public bool HasNoFlows => _store.Book.Flows.Count == 0;

    public bool HasFlows => !HasNoFlows;

    /// <summary>Developer mode: the first-run card offers made-up flows to try the tool on.</summary>
    public bool CanSeed => _seed is not null;

    [RelayCommand]
    private void Seed()
    {
        _seed?.Invoke();
        // The page may have opened the first flow as it arrived (one that ends later): start on one in progress.
        Refresh();
        if (_store.Book.Flows.FirstOrDefault(f => !f.IsDone) is { } first) Open(first.Id);
    }

    public string Title => Flow?.Title ?? "";

    public string Summary
    {
        get
        {
            if (Flow is not { } f) return "";
            var parts = new List<string>();
            if (f.Tags.Count > 0) parts.Add(string.Join(", ", f.Tags));
            parts.Add($"{f.Nodes.Count} mốc");
            parts.Add($"bắt đầu {FlowText.When(f.Created)}");
            if (f.IsDone) parts.Add("đã xong");
            return string.Join(" · ", parts);
        }
    }

    public string CountsLine
    {
        get
        {
            var active = _store.Book.Flows.Count(f => !f.IsDone);
            var open = _store.Book.Flows.Where(f => !f.IsDone).Sum(f => f.Nodes.Count(n => n.IsOpen));
            if (active == 0) return "";
            var line = $"{active} luồng";
            return open == 0 ? line : $"{line} · {open} chờ trả lời";
        }
    }

    public bool IsDone => Flow?.IsDone == true;

    public bool CanWrite => Flow is { IsDone: false };

    // ---- the waterfall -----------------------------------------------------------------------------------------

    [ObservableProperty]
    private FlowLayout _layout = FlowLayout.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSkeleton))]
    private FlowLevel _level = FlowLevel.Full;

    public bool IsSkeleton
    {
        get => Level == FlowLevel.Skeleton;
        set => Level = value ? FlowLevel.Skeleton : FlowLevel.Full;
    }

    [ObservableProperty]
    private FlowFilter _filter = FlowFilter.None;

    /// <summary>What the search box holds; the waterfall rings the nodes that match.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchLine))]
    private string _query = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchLine))]
    private IReadOnlyList<FlowNode> _hits = [];

    private int _hit = -1;

    public string SearchLine => Query.Trim().Length == 0 ? "" : Hits.Count == 0 ? "Không thấy" : $"{_hit + 1}/{Hits.Count}";

    /// <summary>The nodes on the way to the chosen one (the rest is faded); null: nothing chosen.</summary>
    [ObservableProperty]
    private IReadOnlySet<string>? _path;

    /// <summary>The node in front (chosen, or the current search hit).</summary>
    [ObservableProperty]
    private string? _focusNode;

    /// <summary>Since when nodes are marked new (what others wrote since this device last looked).</summary>
    public DateTimeOffset? NewSince => _seenBefore;

    /// <summary>Asks the view to scroll the waterfall to a node.</summary>
    public event Action<string>? ScrollRequested;

    /// <summary>Asks the view to open a node's sheet.</summary>
    public event Action<FlowNode>? NodeRequested;

    public bool HasNew => NowNew.Count > 0;

    public bool HasOpen => NowOpen.Count > 0;

    public bool HasDecisions => NowDecisions.Count > 0;

    public string NewLine => $"{NowNew.Count} mục mới từ lần xem trước";

    // ---- adding by hand ----------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _newText = "";

    [ObservableProperty]
    private BranchOption? _newBranch;

    public bool HasManyBranches => LiveBranches.Count > 1;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private string _newFlowTitle = "";

    [ObservableProperty]
    private string _newFlowStart = "";

    [ObservableProperty]
    private string _newFlowTags = "";

    public string NewKindLabel => Kinds.FirstOrDefault(k => k.IsSelected)?.Label ?? "Đã làm";

    // ---- what the waterfall shows: one choice instead of a level and three filters ---------------------------

    /// <summary>The choices of "Hiển thị", in order: (key, label).</summary>
    public static IReadOnlyList<(string Key, string Label, string Tip)> ShowChoices { get; } =
    [
        ("all", "Tất cả", "Mọi mốc"),
        ("skeleton", "Bộ khung", "Chỉ rẽ nhánh, gộp, quyết định, nhánh đã bỏ"),
        ("decisions", "Quyết định", "Chỉ các quyết định"),
        ("dropped", "Nhánh đã bỏ", "Các nhánh đã gác lại, kèm lý do"),
        ("open", "Còn mở", "Câu hỏi còn mở và chỗ đang dở"),
    ];

    public string ShowKey => Filter switch
    {
        FlowFilter.Decisions => "decisions",
        FlowFilter.Dropped => "dropped",
        FlowFilter.Open => "open",
        _ => Level == FlowLevel.Skeleton ? "skeleton" : "all",
    };

    public string ShowLabel => ShowChoices.First(c => c.Key == ShowKey).Label;

    public void SetShow(string key)
    {
        Filter = key switch
        {
            "decisions" => FlowFilter.Decisions,
            "dropped" => FlowFilter.Dropped,
            "open" => FlowFilter.Open,
            _ => FlowFilter.None,
        };
        Level = key == "skeleton" ? FlowLevel.Skeleton : FlowLevel.Full;
    }

    public string AddPlaceholder => (Kinds.FirstOrDefault(k => k.IsSelected)?.Kind ?? FlowKind.Work) switch
    {
        FlowKind.Idea => "Một ý tưởng — nhấn Enter",
        FlowKind.Talk => "Đã bàn những gì — nhấn Enter",
        FlowKind.Decision => "Đã chốt điều gì — nhấn Enter",
        FlowKind.Question => "Một câu hỏi còn bỏ ngỏ — nhấn Enter",
        FlowKind.LeftOff => "Đầu óc đang ở đâu: đang nghĩ X, sắp thử Y — nhấn Enter",
        _ => "Đã làm được gì — nhấn Enter",
    };

    [RelayCommand]
    private void PickKind(KindOption option)
    {
        foreach (var k in Kinds) k.IsSelected = k == option;
        OnPropertyChanged(nameof(AddPlaceholder));
        OnPropertyChanged(nameof(NewKindLabel));
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (Flow is not { } flow) return;
        var kind = Kinds.FirstOrDefault(k => k.IsSelected)?.Kind ?? FlowKind.Work;
        Try(() =>
        {
            var id = kind == FlowKind.Decision
                ? _store.Decide(flow.Id, NewText, branchId: NewBranch?.Branch.Id)
                : _store.AddNode(flow.Id, kind, NewText, branchId: NewBranch?.Branch.Id);
            NewText = "";
            RequestScroll(id);
        });
    }

    private bool CanAdd() => NewText.Trim().Length > 0;

    [RelayCommand]
    private void CreateFlow()
    {
        Try(() =>
        {
            var tags = NewFlowTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var id = _store.CreateFlow(NewFlowTitle, NewFlowStart, tags);
            NewFlowTitle = NewFlowStart = NewFlowTags = "";
            Refresh();
            Open(id);
        });
    }

    // ---- choosing ----------------------------------------------------------------------------------------------

    public void Open(string flowId)
    {
        var flow = _store.Book.Flow(flowId);
        if (flow is null) return;
        if (_flowId != flowId)
        {
            _flowId = flowId;
            // What is new is measured from the last look before this one, and the look is now.
            _seenBefore = _seen.LastSeen(flowId);
            _seen.Seen(flowId, DateTimeOffset.Now);
            Path = null;
            FocusNode = null;
            Query = "";
        }
        Show(flow);
    }

    partial void OnLevelChanged(FlowLevel value)
    {
        Relayout();
        OnPropertyChanged(nameof(ShowKey));
        OnPropertyChanged(nameof(ShowLabel));
    }

    partial void OnFilterChanged(FlowFilter value)
    {
        Relayout();
        OnPropertyChanged(nameof(ShowKey));
        OnPropertyChanged(nameof(ShowLabel));
    }

    partial void OnQueryChanged(string value)
    {
        Hits = Flow is null ? [] : FlowViews.Search(Flow, value);
        _hit = Hits.Count > 0 ? 0 : -1;
        if (_hit >= 0) Focus(Hits[0]);
        OnPropertyChanged(nameof(SearchLine));
    }

    [RelayCommand]
    private void NextHit() => StepHit(1);

    [RelayCommand]
    private void PreviousHit() => StepHit(-1);

    private void StepHit(int step)
    {
        if (Hits.Count == 0) return;
        _hit = (_hit + step + Hits.Count) % Hits.Count;
        Focus(Hits[_hit]);
        OnPropertyChanged(nameof(SearchLine));
    }

    public void SetFilter(FlowFilter filter) => Filter = Filter == filter ? FlowFilter.None : filter;

    /// <summary>Puts a node in front: shown (the level and filter let go if they hide it) and scrolled to.</summary>
    public void Focus(FlowNode node)
    {
        if (!Layout.ById.ContainsKey(node.Id))
        {
            Filter = FlowFilter.None;
            Level = FlowLevel.Full;
        }
        FocusNode = node.Id;
        RequestScroll(node.Id);
    }

    /// <summary>A tap on a node: it is chosen, the way to it lights up, and its sheet opens.</summary>
    public void Choose(FlowNode node)
    {
        if (Flow is null) return;
        FocusNode = node.Id;
        Path = FlowViews.PathTo(Flow, node.Id);
        NodeRequested?.Invoke(node);
    }

    /// <summary>From Now: show the node in the waterfall and open it.</summary>
    public void Reveal(FlowNode node)
    {
        Focus(node);
        Choose(node);
    }

    [RelayCommand]
    private void ClearPath()
    {
        Path = null;
        FocusNode = null;
    }

    public NodeViewModel NodeModel(FlowNode node) => new(this, _store, node);

    // ---- refresh -----------------------------------------------------------------------------------------------

    private void QueueRefresh()
    {
        lock (Flows)
        {
            if (_refreshQueued) return;
            _refreshQueued = true;
        }
        _post(() =>
        {
            lock (Flows) _refreshQueued = false;
            Refresh();
        });
    }

    /// <summary>Everything again from the store (after any change).</summary>
    public void Refresh()
    {
        var book = _store.Book;
        // One row: the flows being worked on, then the finished ones (faded), latest first.
        var wanted = book.Flows.Where(f => !f.IsDone).Concat(book.Flows.Where(f => f.IsDone).OrderByDescending(f => f.Updated)).ToList();
        Flows.Clear();
        foreach (var f in wanted) Flows.Add(new FlowCard(f) { IsSelected = f.Id == _flowId });
        Show(_flowId is null ? null : book.Flow(_flowId));
        // Nothing open yet and a flow arrived (an agent, another device): open it.
        if (Flow is null && wanted.FirstOrDefault() is { } first) Open(first.Id);
        OnPropertyChanged(nameof(HasNoFlows));
        OnPropertyChanged(nameof(HasFlows));
        OnPropertyChanged(nameof(CountsLine));
    }

    private void Show(FlowItem? flow)
    {
        Flow = flow;
        foreach (var card in Flows) card.IsSelected = card.Id == flow?.Id;
        LiveBranches.Clear();
        NowBranches.Clear();
        NowOpen.Clear();
        NowNew.Clear();
        NowDecisions.Clear();
        if (flow is not null)
        {
            string Name(FlowNode n) => flow.Branch(n.Branch) is { } b ? (b.IsMain ? FlowText.MainBranch : b.Name) : "";
            var now = FlowNow.Of(flow, _seenBefore);
            foreach (var b in now.Branches) NowBranches.Add(new NowBranch(b));
            foreach (var n in now.Open) NowOpen.Add(new NowNode(n, Name(n)));
            foreach (var n in now.New.AsEnumerable().Reverse().Take(8)) NowNew.Add(new NowNode(n, Name(n)));
            foreach (var n in now.RecentDecisions) NowDecisions.Add(new NowNode(n, Name(n)));
            foreach (var b in flow.Branches.Where(b => b.IsLive)) LiveBranches.Add(new BranchOption(b));
            NewBranch = LiveBranches.FirstOrDefault(o => o.Branch.Id == NewBranch?.Branch.Id) ?? LiveBranches.FirstOrDefault();
            if (Query.Trim().Length > 0) Hits = FlowViews.Search(flow, Query);
        }
        Relayout();
        foreach (var name in new[]
                 {
                     nameof(Flow), nameof(HasFlow), nameof(Title), nameof(Summary), nameof(IsDone), nameof(CanWrite), nameof(HasNew), nameof(HasOpen),
                     nameof(HasDecisions), nameof(NewLine), nameof(NewSince), nameof(HasManyBranches),
                 })
        {
            OnPropertyChanged(name);
        }
    }

    private void Relayout() => Layout = Flow is null ? FlowLayout.Empty : FlowLayout.Build(Flow, FlowViews.Shows(Flow, Level, Filter));

    private void RequestScroll(string nodeId) => _post(() => ScrollRequested?.Invoke(nodeId));

    /// <summary>Runs a change; a refusal shows as the page's message instead of being thrown.</summary>
    public bool Try(Action change)
    {
        try
        {
            change();
            Message = null;
            return true;
        }
        catch (FlowException ex)
        {
            Message = ex.Message;
            return false;
        }
    }

    [RelayCommand]
    private void CompleteFlow()
    {
        if (Flow is { } f) Try(() => _store.Complete(f.Id));
    }

    [RelayCommand]
    private void ReopenFlow()
    {
        if (Flow is not { } f) return;
        if (Try(() => _store.ReopenFlow(f.Id))) Open(f.Id);
    }
}

/// <summary>Short words for times and authors.</summary>
public static class FlowText
{
    /// <summary>What the main branch is called on screen (its stored name stays "Main").</summary>
    public const string MainBranch = "Nhánh chính";

    public static string When(DateTimeOffset at, DateTimeOffset? now = null)
    {
        var today = (now ?? DateTimeOffset.Now).Date;
        var day = at.ToLocalTime().Date;
        var time = at.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        if (day == today) return $"hôm nay {time}";
        if (day == today.AddDays(-1)) return $"hôm qua {time}";
        return at.ToLocalTime().ToString(day.Year == today.Year ? "d/M" : "d/M/yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string Author(string by) => by switch
    {
        FlowAuthor.Me => "bạn",
        FlowAuthor.Claude => "Claude",
        _ => by,
    };
}
