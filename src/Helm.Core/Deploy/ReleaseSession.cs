using System.Collections.Concurrent;

namespace Helm.Core.Deploy;

public enum ApprovalState
{
    /// <summary>Helm approved the run's waiting environments just now.</summary>
    Approved,
    /// <summary>The run waits on nobody yet (still building, or already approved): ask again later.</summary>
    NotWaiting,
    /// <summary>The run is not what the batch allows: nothing was approved. <see cref="ApprovalResult.Reason"/> says why.</summary>
    Refused,
    /// <summary>The batch is over (done, stopped or past its time): draw again.</summary>
    Closed,
}

public sealed record ApprovalResult(ApprovalState State, string? Reason = null)
{
    public static readonly ApprovalResult NotWaiting = new(ApprovalState.NotWaiting);
    public static readonly ApprovalResult Closed = new(ApprovalState.Closed, "Lô đã đóng: vẽ lại để duyệt tiếp.");
}

/// <summary>
/// One batch after Hùng drew the pattern: it holds the opened token in memory and approves only the runs its plan
/// names, each once. Once every item is approved the token has nothing left to approve and only reads the runs to
/// their end (without it, 60 reads an hour for the whole PC run out before a release does). It closes when told (the
/// batch is over) or after <see cref="Lifetime"/>; then the token is dropped. Nothing outside it ever sees the token.
/// </summary>
public sealed class ReleaseSession : IDisposable
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);

    /// <summary>A run may be made a little before the batch opened (clocks differ); older ones are never approved.</summary>
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(2);

    private readonly Func<DateTimeOffset> _now;
    private readonly WorkflowApprovals _approvals;
    private GitHubActionsClient? _client;
    private readonly ConcurrentDictionary<string, long> _boundRuns = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _approved = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _dispatched = new(StringComparer.Ordinal);
    /// <summary>For a <see cref="ReleaseItem.RerunOf"/> item once <see cref="RerunAsync"/> ran: the first attempt that is this batch's.</summary>
    private readonly ConcurrentDictionary<string, int> _fromAttempt = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="approver">The token owner's login: the runs must have been started by them.</param>
    public ReleaseSession(ReleasePlan plan, GitHubActionsClient client, string approver, WorkflowApprovals approvals, Func<DateTimeOffset>? clock = null)
    {
        if (plan.Problem() is { } problem) throw new ArgumentException(problem, nameof(plan));
        if (!client.HasToken) throw new ArgumentException("The session needs the token.", nameof(client));
        if (!string.Equals(plan.Repository, client.Repository, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The plan and the token are for different repositories.", nameof(plan));
        Plan = plan;
        _client = client;
        Approver = approver;
        _approvals = approvals;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
        StartedAt = _now();
        ExpiresAt = StartedAt + Lifetime;
        foreach (var item in plan.Items)
            if (item.RerunOf is { } run) _boundRuns[item.Key] = run;
    }

    public ReleasePlan Plan { get; }

    public string Approver { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public bool IsOpen => _client is not null && _now() < ExpiresAt;

    /// <summary>The batch closed (any thread).</summary>
    public event EventHandler? Closed;

    /// <summary>The run bound to an item (the first one that matched), if any.</summary>
    public long? RunOf(string key) => _boundRuns.TryGetValue(key, out var id) ? id : null;

    public bool IsApproved(string key) => _approved.ContainsKey(key);

    /// <summary>Reads through the session's token (5000 calls an hour). Throws <see cref="InvalidOperationException"/> when closed.</summary>
    public GitHubActionsClient Reader => IsOpen ? _client! : throw new InvalidOperationException("The batch is closed.");

    /// <summary>The newest run that may belong to the item (not yet checked: <see cref="TryApproveAsync"/> checks).</summary>
    public async Task<ActionsRun?> FindRunAsync(string key, CancellationToken ct = default)
    {
        var item = Item(key);
        if (RunOf(key) is { } bound)
        {
            var run = await Reader.GetRunAsync(bound, ct).ConfigureAwait(false);
            // A run being run again shows its old, failed attempt for a moment: that is not the batch's.
            return item.RerunOf is null || (_fromAttempt.TryGetValue(key, out var from) && run.Attempt >= from) ? run : null;
        }
        var runs = item.Kind == ReleaseItemKind.ToolPromote
            ? await Reader.ListRunsAsync(item.Workflow, "main", "workflow_dispatch", 5, ct).ConfigureAwait(false)
            : await Reader.ListRunsAsync(item.Workflow, item.Tag, "push", 5, ct).ConfigureAwait(false);
        return runs.FirstOrDefault(r => Mismatch(item, r) is null);
    }

    /// <summary>Starts a promotion item's workflow, once per batch.</summary>
    public async Task DispatchAsync(string key, CancellationToken ct = default)
    {
        var item = Item(key);
        if (item.Kind != ReleaseItemKind.ToolPromote || item.RerunOf is not null) throw new InvalidOperationException($"{item.Title} is started by its tag.");
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsOpen) throw new InvalidOperationException("The batch is closed.");
            if (_dispatched.ContainsKey(key)) return;
            _dispatched[key] = _now();
            await _client!.DispatchAsync(item.Workflow, "main", item.Inputs!, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Goes on with the run a <see cref="ReleaseItem.RerunOf"/> item names, once per batch: a finished run gets its failed
    /// jobs run again; one that still waits for approval (or runs) is left as it is. The run must be the item's, and its
    /// workflow file the one Hùng was shown: the jobs run again without another approval when their approval stands.
    /// </summary>
    public async Task RerunAsync(string key, CancellationToken ct = default)
    {
        var item = Item(key);
        if (item.RerunOf is not { } runId) throw new InvalidOperationException($"{item.Title}: không phải lần chạy lại.");
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsOpen) throw new InvalidOperationException("The batch is closed.");
            if (_fromAttempt.ContainsKey(key)) return;
            var client = _client!;
            var run = await client.GetRunAsync(runId, ct).ConfigureAwait(false);
            if (Mismatch(item, run) is { } why) throw new InvalidOperationException(why);
            if (run.Status != "completed")
            {
                _fromAttempt[key] = run.Attempt;
                return;
            }
            if (run.Conclusion == "success") throw new InvalidOperationException($"{item.Title}: run đã xong, không có phần nào hỏng.");
            var text = System.Text.Encoding.UTF8.GetString(await client.ReadFileAtAsync(run.HeadSha, item.WorkflowPath, ct).ConfigureAwait(false));
            if (WorkflowHashes.Of(text) != item.WorkflowHash) throw new InvalidOperationException($"{item.Title}: workflow trên GitHub khác bản Anh đã xem.");
            _fromAttempt[key] = run.Attempt + 1;
            try
            {
                await client.RerunFailedJobsAsync(runId, ct).ConfigureAwait(false);
            }
            catch (GitHubApiException)
            {
                _fromAttempt.TryRemove(key, out _);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Approves the run for the item when it waits for a reviewer and matches the plan exactly: the workflow, the
    /// commit, the tag, how and by whom it was started, when, and the workflow file's text. An item binds to the first
    /// run approved for it; a different run is refused, and so is a run's old attempt when the item is a re-run.
    /// </summary>
    public async Task<ApprovalResult> TryApproveAsync(string key, long runId, CancellationToken ct = default)
    {
        var item = Item(key);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsOpen) return ApprovalResult.Closed;
            if (_approved.ContainsKey(key)) return ApprovalResult.NotWaiting;
            if (RunOf(key) is { } bound && bound != runId) return new ApprovalResult(ApprovalState.Refused, $"{item.Title}: đã gắn với run khác.");
            var client = _client!;
            var run = await client.GetRunAsync(runId, ct).ConfigureAwait(false);
            if (Mismatch(item, run) is { } why) return new ApprovalResult(ApprovalState.Refused, why);
            if (run.Status != "waiting") return ApprovalResult.NotWaiting;
            if (item.RerunOf is not null && (!_fromAttempt.TryGetValue(key, out var from) || run.Attempt < from)) return ApprovalResult.NotWaiting;

            var text = System.Text.Encoding.UTF8.GetString(await client.ReadFileAtAsync(run.HeadSha, item.WorkflowPath, ct).ConfigureAwait(false));
            if (WorkflowHashes.Of(text) != item.WorkflowHash)
                return new ApprovalResult(ApprovalState.Refused, $"{item.Title}: workflow trên GitHub khác bản Anh đã xem.");

            var pending = await client.PendingAsync(runId, ct).ConfigureAwait(false);
            var mine = pending.Where(p => p.CanApprove).Select(p => p.Environment.Id).ToList();
            if (mine.Count == 0) return pending.Count == 0 ? ApprovalResult.NotWaiting : new ApprovalResult(ApprovalState.Refused, $"{item.Title}: token không có quyền duyệt môi trường này.");

            _boundRuns[key] = runId;
            await client.ApproveAsync(runId, mine, $"Helm: lô {StartedAt.ToLocalTime():dd/MM HH:mm}, {item.Title}", ct).ConfigureAwait(false);
            _approved[key] = true;
            _approvals.Record(item.WorkflowPath, text);
            return new ApprovalResult(ApprovalState.Approved);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Cancels a run of the batch (only a run bound to or matching one of its items).</summary>
    public async Task CancelAsync(string key, long runId, CancellationToken ct = default)
    {
        var item = Item(key);
        // Kept here: stopping a batch cancels its runs and closes it at once, and the cancel must still go out.
        var client = Reader;
        var run = await client.GetRunAsync(runId, ct).ConfigureAwait(false);
        if (Mismatch(item, run) is { } why) throw new InvalidOperationException(why);
        await client.CancelAsync(runId, ct).ConfigureAwait(false);
    }

    /// <summary>Why the run is not one the item allows; null when it is.</summary>
    internal string? Mismatch(ReleaseItem item, ActionsRun run)
    {
        if (!run.Path.StartsWith(".github/workflows/", StringComparison.Ordinal) || run.WorkflowFile != item.Workflow)
            return $"{item.Title}: run của workflow khác ({run.WorkflowFile}).";
        if (!string.Equals(run.HeadSha, item.CommitSha, StringComparison.OrdinalIgnoreCase))
            return $"{item.Title}: run ở commit {GitHubActionsClient.Short(run.HeadSha)}, lô là {GitHubActionsClient.Short(item.CommitSha)}.";
        var starter = run.TriggeringActor?.Login ?? run.Actor?.Login;
        if (!string.Equals(starter, Approver, StringComparison.OrdinalIgnoreCase))
            return $"{item.Title}: run do {starter ?? "?"} chạy, không phải {Approver}.";
        if (item.Kind == ReleaseItemKind.ToolPromote)
        {
            if (run.Event != "workflow_dispatch" || run.HeadBranch != "main") return $"{item.Title}: run không phải lần chạy tay trên main.";
            if (item.RerunOf is null && (!_dispatched.TryGetValue(item.Key, out var at) || run.CreatedAt < at - Skew)) return $"{item.Title}: run có trước khi Helm chạy nó.";
        }
        else
        {
            if (run.Event != "push" || run.HeadBranch != item.Tag) return $"{item.Title}: run không phải từ tag {item.Tag}.";
            if (item.RerunOf is null && run.CreatedAt < StartedAt - Skew) return $"{item.Title}: run có từ trước khi mở lô.";
        }
        if (RunOf(item.Key) is { } bound && bound != run.Id) return $"{item.Title}: đã gắn với run khác.";
        return null;
    }

    /// <summary>Ends the batch: the token is dropped, nothing more is approved.</summary>
    public void Close()
    {
        _gate.Wait();
        try
        {
            CloseLocked();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void CloseLocked()
    {
        if (_client is null) return;
        _client = null;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => Close();

    private ReleaseItem Item(string key) =>
        Plan.Items.FirstOrDefault(i => i.Key == key) ?? throw new ArgumentException($"No item '{key}' in the batch.", nameof(key));
}
