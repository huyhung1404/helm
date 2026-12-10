using CommunityToolkit.Mvvm.ComponentModel;
using Helm.Core.Deploy;

namespace Helm.Deploy.Ui;

/// <summary>One item of the batch as the prompt shows it.</summary>
public sealed class ReleaseApprovalLine(ReleasePromptLine line)
{
    public string Title => line.Item.Title;

    public string Kind => line.Item.Kind switch
    {
        ReleaseItemKind.Helm => "Helm",
        ReleaseItemKind.ToolPublish => "Tool",
        _ => "Promote",
    };

    public string Detail => line.Item.Tag is { } tag
        ? $"{tag} · commit {Short(line.Item.CommitSha)} · {line.Item.Workflow}"
        : $"main · commit {Short(line.Item.CommitSha)} · {line.Item.Workflow}";

    public bool WorkflowChanged => line.WorkflowChanged;

    public string WorkflowNote => line.FirstTime
        ? "Lần đầu Helm duyệt workflow này: chưa có bản cũ để so."
        : line.WorkflowChanged ? "Workflow đã đổi từ lần duyệt trước. Đọc kỹ trước khi vẽ:" : "Workflow giống lần duyệt trước.";

    public string Diff => string.Join('\n', line.Changes);

    private static string Short(string sha) => sha.Length > 7 ? sha[..7] : sha;
}

/// <summary>The prompt's state: the batch's lines and the line under the grid.</summary>
public sealed partial class ReleaseApprovalModel(ReleasePromptRequest request) : ObservableObject
{
    public ReleasePromptRequest Request { get; } = request;

    public IReadOnlyList<ReleaseApprovalLine> Lines { get; } = request.Lines.Select(l => new ReleaseApprovalLine(l)).ToList();

    public string Eyebrow => (Request.Sandbox ? "RELEASE · TEST REPO · " : "RELEASE · ") + Request.Plan.Repository.ToUpperInvariant();

    public string Title => Request.Plan.Items.Count == 1 ? $"Approve {Request.Plan.Items[0].Title}?" : $"Approve batch · {Request.Plan.Items.Count} items";

    public bool Sandbox => Request.Sandbox;

    public bool AnyWorkflowChanged => Request.Lines.Any(l => l.WorkflowChanged);

    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    private bool _messageIsProblem;

    public void Say(string text, bool problem)
    {
        Message = text;
        MessageIsProblem = problem;
    }

    public void SayDefault() => Say(AnyWorkflowChanged ? "Có workflow đổi: đọc phần đỏ ở trên rồi vẽ hình để duyệt." : "Vẽ hình để duyệt cả lô.", false);
}
