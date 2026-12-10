namespace Helm.Core.Deploy;

/// <summary>One line of the prompt: an item and how its workflow differs from Helm's last approval.</summary>
/// <param name="FirstTime">Helm never approved this workflow: there is nothing to compare with.</param>
/// <param name="Changes">The changed lines with a little context ("+ ", "- ", "  ", "…"); empty when unchanged.</param>
public sealed record ReleasePromptLine(ReleaseItem Item, bool FirstTime, IReadOnlyList<string> Changes)
{
    public bool WorkflowChanged => !FirstTime && Changes.Count > 0;
}

/// <summary>What a try with a drawn pattern gave.</summary>
/// <param name="Message">What to show under the grid (Vietnamese); null when opened.</param>
public sealed record ReleasePromptAnswer(UnlockOutcome Outcome, string? Message, ReleaseSession? Session = null);

/// <summary>What the prompt shows and the one thing it can do: try a pattern.</summary>
public sealed class ReleasePromptRequest(ReleasePlan plan, IReadOnlyList<ReleasePromptLine> lines, bool sandbox,
    Func<IReadOnlyList<int>, CancellationToken, Task<ReleasePromptAnswer>> tryPattern)
{
    public ReleasePlan Plan { get; } = plan;

    public IReadOnlyList<ReleasePromptLine> Lines { get; } = lines;

    /// <summary>A developer-mode Deploy: the batch goes to the test repository.</summary>
    public bool Sandbox { get; } = sandbox;

    /// <summary>Opens the token with the pattern and, when it works, opens the batch (<see cref="ReleasePromptAnswer.Session"/>).</summary>
    public Task<ReleasePromptAnswer> TryAsync(IReadOnlyList<int> dots, CancellationToken ct = default) => tryPattern(dots, ct);
}

/// <summary>The platform's window that shows a batch and takes the pattern; null result = cancelled.</summary>
public interface IReleasePrompt
{
    Task<ReleaseSession?> AskAsync(ReleasePromptRequest request, CancellationToken ct = default);
}

/// <summary>
/// Releases on this PC: the sealed token (<see cref="ReleaseTokenStore"/>), the workflows last approved, and the
/// batches open now. A batch opens only through <see cref="IReleasePrompt"/> after a drawn pattern; the token stays
/// inside the batch's session and never leaves this class's sessions.
/// </summary>
public sealed class ReleaseGate(ReleaseTokenStore store, WorkflowApprovals approvals, Func<HttpClient> http, string repository, IReleasePrompt? prompt, bool sandbox = false)
{
    private readonly List<ReleaseSession> _open = [];

    /// <summary>"owner/name" this gate releases to.</summary>
    public string Repository { get; } = repository;

    /// <summary>The test repository of a developer-mode Deploy, never the real one.</summary>
    public bool Sandbox { get; } = sandbox;

    /// <summary>This device can show the prompt (a PC).</summary>
    public bool IsSupported => prompt is not null;

    public bool IsConfigured => store.Exists && store.Info()?.Repository == Repository;

    public ReleaseTokenStore Store => store;

    public IReadOnlyList<ReleaseSession> OpenSessions
    {
        get
        {
            lock (_open) return _open.Where(s => s.IsOpen).ToList();
        }
    }

    /// <summary>Shows the batch and waits for the pattern; the open batch, or null when cancelled or not set up.</summary>
    public async Task<ReleaseSession?> BeginAsync(ReleasePlan plan, CancellationToken ct = default)
    {
        if (prompt is null || !IsConfigured) return null;
        if (!string.Equals(plan.Repository, Repository, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"This Helm releases to {Repository}, not {plan.Repository}.", nameof(plan));
        if (plan.Problem() is { } problem) throw new ArgumentException(problem, nameof(plan));
        var lines = plan.Items.Select(item =>
        {
            var last = approvals.Last(item.WorkflowPath);
            return last is null
                ? new ReleasePromptLine(item, true, [])
                : new ReleasePromptLine(item, false, WorkflowHashes.Of(last) == item.WorkflowHash ? [] : WorkflowDiff.Changes(last, item.WorkflowText));
        }).ToList();
        var request = new ReleasePromptRequest(plan, lines, Sandbox, (dots, token) => TryPatternAsync(plan, dots, token));
        var session = await prompt.AskAsync(request, ct).ConfigureAwait(false);
        if (session is null) return null;
        lock (_open)
        {
            _open.RemoveAll(s => !s.IsOpen);
            _open.Add(session);
        }
        _ = CloseWhenDueAsync(session);
        return session;
    }

    private async Task<ReleasePromptAnswer> TryPatternAsync(ReleasePlan plan, IReadOnlyList<int> dots, CancellationToken ct)
    {
        var opened = await store.UnlockAsync(dots).ConfigureAwait(false);
        switch (opened.Outcome)
        {
            case UnlockOutcome.Wrong:
                return new ReleasePromptAnswer(opened.Outcome, $"Sai hình. Còn {opened.TriesLeft} lần, hết thì token bị xoá.");
            case UnlockOutcome.Waiting:
                return new ReleasePromptAnswer(opened.Outcome, $"Sai nhiều lần: đợi tới {opened.WaitUntil!.Value.ToLocalTime():HH:mm:ss}. Còn {opened.TriesLeft} lần.");
            case UnlockOutcome.Wiped:
                return new ReleasePromptAnswer(opened.Outcome, "Sai 5 lần: token đã bị xoá. Dán lại token trong General → Phát hành.");
            case UnlockOutcome.Missing:
                return new ReleasePromptAnswer(opened.Outcome, "Chưa có token. Đặt trong General → Phát hành.");
        }
        var client = new GitHubActionsClient(http(), Repository, opened.Token);
        try
        {
            var who = await client.CheckTokenAsync(ct).ConfigureAwait(false);
            return new ReleasePromptAnswer(UnlockOutcome.Opened, null, new ReleaseSession(plan, client, who.Login, approvals));
        }
        catch (Exception e) when (e is GitHubApiException or HttpRequestException or TaskCanceledException)
        {
            return new ReleasePromptAnswer(UnlockOutcome.Wrong, "Đúng hình, nhưng GitHub không nhận: " + e.Message);
        }
    }

    /// <summary>Checks a pasted token against GitHub and seals it under the pattern; what went wrong, or null.</summary>
    public async Task<string?> SetUpAsync(string token, IReadOnlyList<int> dots, CancellationToken ct = default)
    {
        if (UnlockPattern.Weakness(dots) is { } weak) return weak;
        token = token.Trim();
        if (token.Length == 0) return "Dán token vào trước.";
        if (!token.StartsWith("github_pat_", StringComparison.Ordinal))
            return "Cần fine-grained token (bắt đầu bằng github_pat_), chỉ cho repo này.";
        TokenCheck check;
        try
        {
            check = await new GitHubActionsClient(http(), Repository, token).CheckTokenAsync(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is GitHubApiException or HttpRequestException or TaskCanceledException)
        {
            return e.Message;
        }
        await store.SaveAsync(token, dots, Repository, check.ExpiresAt).ConfigureAwait(false);
        return null;
    }

    /// <summary>Ends every open batch and forgets the token.</summary>
    public void Forget()
    {
        CloseAll();
        store.Delete();
    }

    public void CloseAll()
    {
        List<ReleaseSession> open;
        lock (_open)
        {
            open = [.. _open];
            _open.Clear();
        }
        foreach (var s in open) s.Close();
    }

    private static async Task CloseWhenDueAsync(ReleaseSession session)
    {
        var left = session.ExpiresAt - DateTimeOffset.UtcNow;
        if (left > TimeSpan.Zero) await Task.Delay(left).ConfigureAwait(false);
        session.Close();
    }
}
