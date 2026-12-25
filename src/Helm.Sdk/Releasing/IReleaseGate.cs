namespace Helm.Sdk.Releasing;

public enum ReleaseKind
{
    /// <summary>Helm itself: its tag v&lt;x.y.z&gt; (release.yml waits for approval at its start).</summary>
    Helm,

    /// <summary>A tool version: its tag tool/&lt;id&gt;/v&lt;x.y.z&gt; (tool-release.yml waits after its build).</summary>
    ToolPublish,

    /// <summary>A tool's preview version made stable (tool-promote.yml, started by the batch on main).</summary>
    ToolPromote,
}

/// <summary>One line of a batch: exactly what may be approved for it.</summary>
/// <param name="Kind">Helm, a tool version, or a promotion.</param>
/// <param name="Key">Unique in the batch ("helm", "flow", "flow:stable").</param>
/// <param name="Title">What Hùng reads ("Helm v0.111.0", "Flow 0.2.0 · preview").</param>
/// <param name="Tag">The tag the run builds; null for <see cref="ReleaseKind.ToolPromote"/>.</param>
/// <param name="CommitSha">The full commit the run must be on.</param>
/// <param name="WorkflowText">The workflow file at that commit (git cat-file): Helm shows what changed since its last approval.</param>
/// <param name="Inputs">For a promotion: its inputs ("id", "version").</param>
public sealed record ReleaseLine(string Key, ReleaseKind Kind, string Title, string? Tag, string CommitSha, string WorkflowText,
    IReadOnlyDictionary<string, string>? Inputs = null)
{
    /// <summary>
    /// The line goes on with a run that exists already (from an earlier batch: it failed, was cancelled, or still waits)
    /// instead of a new one: the line is bound to this run id, and <see cref="IReleaseBatch.RerunAsync"/> starts it
    /// again. Null: a new run, as before. Since SDK 1.6.
    /// </summary>
    public long? RerunOf { get; init; }
}

/// <summary>A GitHub Actions run as a batch reads it.</summary>
/// <param name="Id">The run's id.</param>
/// <param name="Status">queued, in_progress, waiting, completed…</param>
/// <param name="Conclusion">success, failure, cancelled…; null until completed.</param>
/// <param name="Url">The run's page on GitHub.</param>
/// <param name="CreatedAt">When the run was made.</param>
/// <param name="StartedAt">When it started running; null while queued.</param>
public sealed record ReleaseRun(long Id, string Status, string? Conclusion, string Url, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt);

/// <summary>One step of a run's job.</summary>
public sealed record ReleaseStep(string Job, string Name, string Status, string? Conclusion, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt);

public enum ReleaseApproval
{
    Approved,
    /// <summary>Nothing waits for approval yet (or it is done): ask again later.</summary>
    NotWaiting,
    /// <summary>The run is not what the batch allows; nothing was approved.</summary>
    Refused,
    /// <summary>The batch is over: a new batch needs a new pattern.</summary>
    Closed,
}

public sealed record ReleaseApprovalResult(ReleaseApproval State, string? Reason);

/// <summary>
/// Releasing Helm and tools from Helm (a PC), for the Deploy tool only: Helm asks for the 9-dot pattern once per batch
/// and then approves each item's run when it waits for a reviewer, if it matches the batch exactly. The token never
/// reaches the tool. A Deploy in developer mode gets a gate on the test repository (<see cref="IsSandbox"/>). Since SDK
/// 1.4; in services as itself for the tool "deploy" only.
/// </summary>
public interface IReleaseGate
{
    /// <summary>This device can show the pattern prompt (a PC).</summary>
    bool IsSupported { get; }

    /// <summary>A token is set up (General → Releases).</summary>
    bool IsConfigured { get; }

    /// <summary>"owner/name" the batches go to.</summary>
    string Repository { get; }

    /// <summary>The test repository (Deploy in developer mode).</summary>
    bool IsSandbox { get; }

    /// <summary>Opens General → Releases.</summary>
    void OpenSettings();

    /// <summary>Shows the batch and waits for the pattern: the open batch, or null when cancelled or not set up.</summary>
    /// <exception cref="ArgumentException">A line is malformed or two share a key.</exception>
    Task<IReleaseBatch?> BeginAsync(IReadOnlyList<ReleaseLine> lines, CancellationToken ct = default);
}

/// <summary>
/// An open batch. Close it when done; it also closes by itself after two hours. Once every line is approved it only
/// reads (until Helm 0.115 it closed then).
/// </summary>
public interface IReleaseBatch : IDisposable
{
    IReadOnlyList<ReleaseLine> Lines { get; }

    DateTimeOffset ExpiresAt { get; }

    bool IsOpen { get; }

    /// <summary>The batch closed (any thread).</summary>
    event EventHandler? Closed;

    /// <summary>Whether the line's run has been approved by this batch.</summary>
    bool IsApproved(string key);

    /// <summary>The run that belongs to the line now (its tag's push run, or the promotion this batch started); null when none yet.</summary>
    Task<ReleaseRun?> FindRunAsync(string key, CancellationToken ct = default);

    /// <summary>The run's jobs and steps, in order.</summary>
    Task<IReadOnlyList<ReleaseStep>> StepsAsync(long runId, CancellationToken ct = default);

    /// <summary>Approves the run for the line when it waits and matches the batch.</summary>
    Task<ReleaseApprovalResult> TryApproveAsync(string key, long runId, CancellationToken ct = default);

    /// <summary>Starts a <see cref="ReleaseKind.ToolPromote"/> line's workflow (once).</summary>
    Task DispatchAsync(string key, CancellationToken ct = default);

    /// <summary>Cancels the line's run.</summary>
    Task CancelAsync(string key, long runId, CancellationToken ct = default);

    /// <summary>
    /// Runs a <see cref="ReleaseLine.RerunOf"/> line's failed jobs again, once; a run that still waits for approval is
    /// left as it is (approve it as usual). Until the new attempt shows, <see cref="FindRunAsync"/> gives null. Since SDK 1.6.
    /// </summary>
    /// <exception cref="InvalidOperationException">The run is not the line's, or the batch is closed.</exception>
    Task RerunAsync(string key, CancellationToken ct = default) => throw new NotSupportedException("This Helm cannot run a release again.");

    /// <summary>
    /// Reads GitHub's API with the batch's token (5000 calls an hour; without one 60, shared by the whole PC): the
    /// answer's JSON. <paramref name="path"/> is under the repository and one of the few a release needs: releases,
    /// workflow runs, a job's annotations ("check-runs/&lt;id&gt;/annotations"), tool-index.json. Since SDK 1.6.
    /// </summary>
    /// <exception cref="ArgumentException">Another path.</exception>
    Task<string> ReadAsync(string path, CancellationToken ct = default) => throw new NotSupportedException("This Helm does not read for a batch.");

    /// <summary>Ends the batch now: nothing more is approved.</summary>
    void Close();
}
