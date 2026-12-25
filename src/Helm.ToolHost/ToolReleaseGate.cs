using Helm.Core.Deploy;
using Helm.Sdk.Releasing;

namespace Helm.ToolHost;

/// <summary>The platform's release gates (a PC): the real repository's and developer mode's test repository's.</summary>
/// <param name="Sandbox">Null until a test repository is set (General → Releases).</param>
public sealed record ToolReleaseGates(ReleaseGate Real, Func<ReleaseGate?> Sandbox, Action OpenSettings);

/// <summary>
/// <see cref="IReleaseGate"/> for the Deploy tool over Helm's <see cref="ReleaseGate"/>. Only the tool with id
/// <see cref="ToolId"/> gets it; in developer mode it is the sandbox gate, so a build from source never approves a real
/// release.
/// </summary>
internal sealed class ToolReleaseGate(Func<ReleaseGate?> gate, bool sandbox, Action openSettings) : IReleaseGate
{
    public const string ToolId = "deploy";

    public bool IsSupported => gate()?.IsSupported == true;

    public bool IsConfigured => gate()?.IsConfigured == true;

    public string Repository => gate()?.Repository ?? "";

    public bool IsSandbox => sandbox;

    public void OpenSettings() => openSettings();

    public async Task<IReleaseBatch?> BeginAsync(IReadOnlyList<ReleaseLine> lines, CancellationToken ct = default)
    {
        if (gate() is not { } g) return null;
        var plan = new ReleasePlan(g.Repository, lines.Select(ToItem).ToList());
        var session = await g.BeginAsync(plan, ct).ConfigureAwait(false);
        return session is null ? null : new ToolReleaseBatch(session, lines);
    }

    internal static ReleaseItem ToItem(ReleaseLine line) => new(line.Key, line.Kind switch
        {
            ReleaseKind.Helm => ReleaseItemKind.Helm,
            ReleaseKind.ToolPublish => ReleaseItemKind.ToolPublish,
            _ => ReleaseItemKind.ToolPromote,
        }, line.RerunOf is null ? line.Title : line.Title + " · chạy lại", line.Kind switch
        {
            ReleaseKind.Helm => ReleaseItem.HelmWorkflow,
            ReleaseKind.ToolPublish => ReleaseItem.ToolWorkflow,
            _ => ReleaseItem.PromoteWorkflow,
        }, line.Tag, line.CommitSha, line.WorkflowText, line.Inputs, line.RerunOf);
}

internal sealed class ToolReleaseBatch : IReleaseBatch
{
    private readonly ReleaseSession _session;

    public ToolReleaseBatch(ReleaseSession session, IReadOnlyList<ReleaseLine> lines)
    {
        _session = session;
        Lines = lines;
        session.Closed += (_, _) => Closed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<ReleaseLine> Lines { get; }

    public DateTimeOffset ExpiresAt => _session.ExpiresAt;

    public bool IsOpen => _session.IsOpen;

    public event EventHandler? Closed;

    public bool IsApproved(string key) => _session.IsApproved(key);

    public async Task<ReleaseRun?> FindRunAsync(string key, CancellationToken ct = default) =>
        await _session.FindRunAsync(key, ct).ConfigureAwait(false) is { } r ? new ReleaseRun(r.Id, r.Status, r.Conclusion, r.HtmlUrl, r.CreatedAt, r.StartedAt) : null;

    public async Task<IReadOnlyList<ReleaseStep>> StepsAsync(long runId, CancellationToken ct = default)
    {
        var jobs = await _session.Reader.ListJobsAsync(runId, ct).ConfigureAwait(false);
        return jobs.SelectMany(j => (j.Steps ?? []).Count == 0
                ? [new ReleaseStep(j.Name, j.Name, j.Status, j.Conclusion, j.StartedAt, j.CompletedAt)]
                : j.Steps!.Select(s => new ReleaseStep(j.Name, s.Name, s.Status, s.Conclusion, s.StartedAt, s.CompletedAt)))
            .ToList();
    }

    public async Task<ReleaseApprovalResult> TryApproveAsync(string key, long runId, CancellationToken ct = default)
    {
        var result = await _session.TryApproveAsync(key, runId, ct).ConfigureAwait(false);
        return new ReleaseApprovalResult(result.State switch
        {
            ApprovalState.Approved => ReleaseApproval.Approved,
            ApprovalState.NotWaiting => ReleaseApproval.NotWaiting,
            ApprovalState.Refused => ReleaseApproval.Refused,
            _ => ReleaseApproval.Closed,
        }, result.Reason);
    }

    public Task DispatchAsync(string key, CancellationToken ct = default) => _session.DispatchAsync(key, ct);

    public Task CancelAsync(string key, long runId, CancellationToken ct = default) => _session.CancelAsync(key, runId, ct);

    public Task RerunAsync(string key, CancellationToken ct = default) => _session.RerunAsync(key, ct);

    public Task<string> ReadAsync(string path, CancellationToken ct = default) => _session.Reader.ReadAsync(path, ct);

    public void Close() => _session.Close();

    public void Dispose() => _session.Close();
}
