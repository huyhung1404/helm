using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Tools.Flow;

/// <summary>What the node sheet is asking for (one form at a time).</summary>
public enum NodeForm
{
    None,
    Edit,
    Branch,
    Drop,
    Merge,
    Reopen,
    Resolve,
    Next,
}

/// <summary>
/// A node opened from the waterfall or Now: all of it (text, answer, the decision's weighed branches, why its branch
/// was dropped or reopened), and what can be done from it. Every change goes through the store; a refusal shows in
/// the sheet.
/// </summary>
public sealed partial class NodeViewModel : ObservableObject
{
    private readonly FlowViewModel _page;
    private readonly FlowStore _store;

    public NodeViewModel(FlowViewModel page, FlowStore store, FlowNode node)
    {
        _page = page;
        _store = store;
        Node = node;
        var flow = store.Book.Flow(node.Flow)!;
        Flow = flow;
        Branch = flow.Branch(node.Branch)!;
        foreach (var id in node.Considered)
        {
            if (flow.Branch(id) is { } b) Considered.Add($"{b.Name}{(b.Reason is { } r ? $" — {r}" : "")}");
        }
        foreach (var b in flow.Branches.Where(b => b.IsLive && b.Id != Branch.Id)) MergeTargets.Add(new BranchOption(b));
        MergeTarget = MergeTargets.FirstOrDefault(t => t.Branch.IsMain) ?? MergeTargets.FirstOrDefault();
    }

    public FlowNode Node { get; }

    public FlowItem Flow { get; }

    public FlowBranch Branch { get; }

    /// <summary>After a change that is done with this node: the sheet closes.</summary>
    public event Action? Done;

    public string KindLabel => FlowKind.Label(Node.Kind);

    public string Title => Node.Title;

    public string? Body => Node.Body;

    public bool HasBody => !string.IsNullOrWhiteSpace(Node.Body);

    public string BranchName => Branch.IsMain ? "Main" : Branch.Name;

    public string Meta
    {
        get
        {
            var parts = new List<string> { BranchName, FlowText.When(Node.At), $"by {FlowText.Author(Node.By)}" };
            if (Node.IsEdited) parts.Add("edited");
            return string.Join(" · ", parts);
        }
    }

    public bool IsOpen => Node.IsOpen;

    public string OpenLine => Node.Kind == FlowKind.Question ? "Waiting for an answer." : "Not picked up yet.";

    public bool HasAnswer => Node.IsResolved;

    public string AnswerLine => Node.Answer is { Length: > 0 } a ? a : "Resolved.";

    public ObservableCollection<string> Considered { get; } = [];

    public bool HasConsidered => Considered.Count > 0;

    public bool IsDropped => Branch.State == BranchState.Dropped;

    public string DroppedLine => $"'{Branch.Name}' was dropped: {Branch.Reason}";

    public bool IsReopened => Branch.Reopens is not null;

    public string ReopenedLine => $"Reopened: {Branch.ReopenReason}";

    public bool IsMerged => Branch.State == BranchState.Merged;

    public string MergedLine => $"'{Branch.Name}' was merged into {(Flow.Branch(Branch.Into ?? "") is { } into ? (into.IsMain ? "Main" : into.Name) : "another branch")}.";

    public bool HasSession => Node.Session is not null;

    public string SessionLine => $"Written in session {Node.Session}";

    // ---- what can be done --------------------------------------------------------------------------------------

    public bool Writable => !Flow.IsDone;

    public bool CanEdit => Writable;

    public bool CanBranch => Writable && Node.Kind != FlowKind.End;

    public bool CanDrop => Writable && Branch.IsLive && !Branch.IsMain;

    public bool CanMerge => Writable && Branch.IsLive && !Branch.IsMain && MergeTargets.Count > 0;

    public bool CanReopen => Writable && IsDropped;

    public bool CanResolve => Writable && Node.IsOpen;

    public bool CanSetNext => Writable && Branch.IsLive;

    public ObservableCollection<BranchOption> MergeTargets { get; } = [];

    [ObservableProperty]
    private BranchOption? _mergeTarget;

    // ---- the form ----------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasForm), nameof(ShowActions), nameof(IsEditing), nameof(IsBranching), nameof(IsDropping), nameof(IsMerging),
        nameof(IsReopening), nameof(IsResolving), nameof(IsSettingNext), nameof(FormPlaceholder), nameof(FormAction))]
    private NodeForm _form;

    public bool HasForm => Form != NodeForm.None;

    public bool ShowActions => Form == NodeForm.None;

    public bool IsEditing => Form == NodeForm.Edit;

    public bool IsBranching => Form == NodeForm.Branch;

    public bool IsDropping => Form == NodeForm.Drop;

    public bool IsMerging => Form == NodeForm.Merge;

    public bool IsReopening => Form == NodeForm.Reopen;

    public bool IsResolving => Form == NodeForm.Resolve;

    public bool IsSettingNext => Form == NodeForm.Next;

    /// <summary>The form's one line (a name, a reason, an answer, the next step).</summary>
    [ObservableProperty]
    private string _formText = "";

    /// <summary>A second line: the branch's first node, a merge's title.</summary>
    [ObservableProperty]
    private string _formText2 = "";

    [ObservableProperty]
    private string _editTitle = "";

    [ObservableProperty]
    private string _editBody = "";

    [ObservableProperty]
    private string? _message;

    public string FormPlaceholder => Form switch
    {
        NodeForm.Branch => "The direction it tries (its name)",
        NodeForm.Drop => "Why it is dropped",
        NodeForm.Reopen => "What changed since it was dropped",
        NodeForm.Resolve => Node.Kind == FlowKind.Question ? "The answer" : "What became of it",
        NodeForm.Next => "The next step on this branch",
        NodeForm.Merge => "What the merge brings together",
        _ => "",
    };

    public string FormAction => Form switch
    {
        NodeForm.Edit => "Save",
        NodeForm.Branch => "Start the branch",
        NodeForm.Drop => "Drop it",
        NodeForm.Merge => "Merge",
        NodeForm.Reopen => "Reopen",
        NodeForm.Resolve => "Resolve",
        NodeForm.Next => "Save",
        _ => "",
    };

    [RelayCommand]
    private void Begin(string form)
    {
        Message = null;
        FormText = "";
        FormText2 = "";
        Form = Enum.Parse<NodeForm>(form);
        if (Form == NodeForm.Edit)
        {
            EditTitle = Node.Title;
            EditBody = Node.Body ?? "";
        }
        if (Form == NodeForm.Next) FormText = Branch.Next ?? "";
        if (Form == NodeForm.Merge) FormText = $"Merged '{Branch.Name}'";
    }

    [RelayCommand]
    private void Cancel()
    {
        Form = NodeForm.None;
        Message = null;
    }

    [RelayCommand]
    private void Submit()
    {
        try
        {
            switch (Form)
            {
                case NodeForm.Edit:
                    _store.EditNode(Node.Id, EditTitle, EditBody);
                    break;
                case NodeForm.Branch:
                    _store.Branch(Flow.Id, Node.Id, FormText, string.IsNullOrWhiteSpace(FormText2) ? FormText : FormText2);
                    break;
                case NodeForm.Drop:
                    _store.Drop(Branch.Id, FormText);
                    break;
                case NodeForm.Merge:
                    if (MergeTarget is null) throw new FlowException("Pick the branch it joins.");
                    _store.Merge(Branch.Id, MergeTarget.Branch.Id, FormText, string.IsNullOrWhiteSpace(FormText2) ? null : FormText2);
                    break;
                case NodeForm.Reopen:
                    _store.Reopen(Branch.Id, FormText);
                    break;
                case NodeForm.Resolve:
                    _store.Resolve(Node.Id, FormText);
                    break;
                case NodeForm.Next:
                    _store.EditBranch(Branch.Id, next: FormText);
                    break;
                default:
                    return;
            }
            Form = NodeForm.None;
            Done?.Invoke();
        }
        catch (FlowException ex)
        {
            Message = ex.Message;
        }
    }

    /// <summary>Lights the way to this node in the waterfall (the rest fades) and closes the sheet.</summary>
    [RelayCommand]
    private void ShowWay()
    {
        _page.Focus(Node);
        _page.Path = FlowViews.PathTo(Flow, Node.Id);
        Done?.Invoke();
    }
}
