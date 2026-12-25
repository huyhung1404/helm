using Microsoft.Extensions.Logging;
using Helm.Sdk;
using Helm.Sdk.Releasing;
using Helm.Sdk.Shell;

namespace Helm.Tools.Deploy;

/// <summary>One item of the running batch and where it is.</summary>
internal sealed class RunningItem(Candidate candidate, ReleaseLine line, string workflow)
{
    public Candidate Candidate { get; } = candidate;
    public ReleaseLine Line { get; } = line;
    public string Workflow { get; } = workflow;
    public ItemPhase Phase { get; set; } = ItemPhase.Preparing;
    public long? RunId { get; set; }
    public RunView? Run { get; set; }
    public IReadOnlyList<StepView> Steps { get; set; } = [];
    public string? Note { get; set; }

    /// <summary>The run waits for approval, but the batch let it go because its Helm did not come out.</summary>
    public bool Held { get; set; }

    /// <summary>Said about an item that is done: tests that passed only when run again.</summary>
    public string? Unsteady { get; set; }

    /// <summary>
    /// Its run can go on in a new batch: it failed, was cancelled or was never approved. Not one that succeeded (its result
    /// is what is missing), nor one Helm refused to approve (it would again).
    /// </summary>
    public bool CanRerun => RunId is not null && Run?.Conclusion != "success" && (Held || Phase is ItemPhase.Failed or ItemPhase.Cancelled);

    /// <summary>When the run finished and the check of the published result began.</summary>
    public DateTimeOffset? CheckingSince { get; set; }

    /// <summary>The last read of the published result (reads are spaced: GitHub's API has an hourly limit).</summary>
    public DateTimeOffset? CheckedAt { get; set; }

    public bool IsOver => Phase is ItemPhase.Done or ItemPhase.Failed or ItemPhase.Cancelled or ItemPhase.Refused;
}

/// <summary>
/// Runs one batch at a time: the release commit (versions, CHANGELOG, tool.json), the pattern (Helm's prompt through
/// <see cref="IReleaseGate"/>), tags and push, then follows each item's run and lets the batch approve it when it waits.
/// A tool waits for Helm when both are in the batch. While the batch is open its token reads the runs (every 8 s); should
/// it close early (two hours) public reads take over, every 90 s. What failed can run again with a new pattern
/// (<see cref="RerunAsync"/>). Lives as long as the tool is on.
/// </summary>
public sealed class BatchRunner : IToolBackground
{
    private readonly TimeSpan Poll;
    private readonly TimeSpan PublicPoll;

    private readonly IReleaseGate _gate;
    private readonly IToolShell _shell;
    private readonly DeployStore _store;
    private readonly PublicGitHub _github;
    private CancellationTokenSource? _cts;
    private IReleaseBatch? _batch;
    private List<RunningItem> _items = [];
    private DateTimeOffset _started;
    private string _title = "";
    private int _finishing;
    private readonly ILogger _log;
    private volatile BatchProgress? _latest;

    public BatchRunner(IReleaseGate gate, IToolShell shell, DeployStore store, PublicGitHub github, ILogger<BatchRunner> log)
        : this(gate, shell, store, github, null, log)
    {
    }

    /// <param name="poll">How often runs are read while the batch is open (tests: a few ms); public reads wait 11 times as long.</param>
    public BatchRunner(IReleaseGate gate, IToolShell shell, DeployStore store, PublicGitHub github, TimeSpan? poll, ILogger? log = null)
    {
        _log = log ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        Poll = poll ?? TimeSpan.FromSeconds(8);
        PublicPoll = poll is { } p ? p * 11 : TimeSpan.FromSeconds(90);
        _gate = gate;
        _shell = shell;
        _store = store;
        _github = github;
    }

    /// <summary>
    /// The batch as last read, at once (any thread): what agents are told. <see cref="Current"/> follows it on the UI
    /// thread, which can be later than this.
    /// </summary>
    public BatchProgress? Latest => _latest;

    /// <summary>The batch shown on the page and in the overlay; null when none ran since the tool started.</summary>
    public BatchModel? Current { get; private set; }

    public bool IsRunning => _cts is not null;

    /// <summary>Something changed (UI thread).</summary>
    public event EventHandler? Changed;

    /// <summary>A batch just started: the page shows the overlay.</summary>
    public event EventHandler? Started;

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync()
    {
        Stop(cancelRuns: false);
        return Task.CompletedTask;
    }

    /// <summary>Starts a batch of <paramref name="picked"/>; what went wrong (Vietnamese), or null once it runs (or was cancelled: "").</summary>
    public async Task<string?> StartAsync(IGit git, IReadOnlyList<CandidateRow> picked, CancellationToken ct = default)
    {
        if (IsRunning) return "Một lô đang chạy.";
        if (picked.Count == 0) return "Chưa chọn gì.";
        var repo = await new RepoReader(git).ReadAsync(fetch: true, ct).ConfigureAwait(false);
        var helmPicked = picked.Any(p => p.Candidate.Kind == ItemKind.Helm);
        var blocking = ReleasePlanner.Checks(repo, _gate.Repository, CiState.Green, _gate.IsConfigured, helmPicked).FirstOrDefault(c => c is { Ok: false, Blocking: true });
        if (blocking is not null) return $"{blocking.Name}: {blocking.Detail}";

        // 1. The release commit: every version in one commit.
        var changed = new List<string>();
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var row in picked)
        {
            var c = row.Candidate;
            if (c.Kind == ItemKind.Helm)
            {
                var props = Path.Combine(repo.Folder, ReleaseFiles.PropsFile);
                var log = Path.Combine(repo.Folder, ReleaseFiles.ChangelogFile);
                await File.WriteAllTextAsync(props, ReleaseFiles.SetHelmVersion(await File.ReadAllTextAsync(props, ct), c.To), ct);
                var closed = ReleaseFiles.CloseUnreleased(await File.ReadAllTextAsync(log, ct), c.To, today);
                if (closed is null) return "CHANGELOG không có mục [Unreleased].";
                await File.WriteAllTextAsync(log, closed, ct);
                changed.AddRange([ReleaseFiles.PropsFile, ReleaseFiles.ChangelogFile]);
            }
            else if (c.Kind == ItemKind.Tool && repo.Tools.FirstOrDefault(t => t.Id == c.Key) is { } tool)
            {
                var file = Path.Combine(repo.Folder, tool.ToolJsonPath.Replace('/', Path.DirectorySeparatorChar));
                await File.WriteAllTextAsync(file, ReleaseFiles.SetToolVersion(await File.ReadAllTextAsync(file, ct), c.To, row.Stable), ct);
                changed.Add(tool.ToolJsonPath);
            }
        }
        var committed = false;
        if (changed.Count > 0)
        {
            var add = await git.RunAsync(ct, ["add", "--", .. changed]).ConfigureAwait(false);
            var status = await git.RunAsync(ct, "diff", "--cached", "--quiet").ConfigureAwait(false);
            if (!add.Ok) return "git add: " + add.Said;
            if (status.ExitCode == 1)
            {
                var message = "chore: release " + string.Join(", ", picked.Where(p => p.Candidate.Kind != ItemKind.Promote).Select(p => Title(p.Candidate, p.Stable)));
                var commit = await git.RunAsync(ct, "commit", "-m", message).ConfigureAwait(false);
                if (!commit.Ok) return "git commit: " + commit.Said;
                committed = true;
            }
        }
        var sha = (await git.RunAsync(ct, "rev-parse", "HEAD").ConfigureAwait(false)).Text;

        // 2. The lines Helm shows and approves.
        var items = new List<RunningItem>();
        foreach (var row in picked)
        {
            var c = row.Candidate;
            var (kind, workflow, tag) = c.Kind switch
            {
                ItemKind.Helm => (ReleaseKind.Helm, "release.yml", "v" + c.To),
                ItemKind.Tool => (ReleaseKind.ToolPublish, "tool-release.yml", $"tool/{c.Key}/v{c.To}"),
                _ => (ReleaseKind.ToolPromote, "tool-promote.yml", (string?)null),
            };
            var text = await git.RunAsync(ct, "cat-file", "blob", $"{sha}:.github/workflows/{workflow}").ConfigureAwait(false);
            if (!text.Ok) return await Undo($"Không đọc được .github/workflows/{workflow}: {text.Said}");
            var id = c.Key.Split(':')[0];
            var inputs = kind == ReleaseKind.ToolPromote ? new Dictionary<string, string> { ["id"] = id, ["version"] = c.To.Split(' ')[0] } : null;
            items.Add(new RunningItem(c, new ReleaseLine(c.Key, kind, Title(c, row.Stable), tag, sha, text.Output, inputs), workflow));
        }

        // 3. The pattern.
        IReleaseBatch? batch;
        try
        {
            batch = await _gate.BeginAsync(items.Select(i => i.Line).ToList(), ct).ConfigureAwait(false);
        }
        catch (ArgumentException e)
        {
            return await Undo(e.Message);
        }
        if (batch is null) return await Undo("");

        // 4. Tags and push: main, develop and the tags in one push.
        var tags = items.Where(i => i.Line.Tag is not null).ToList();
        foreach (var item in tags)
        {
            var tagged = await git.RunAsync(ct, "tag", "-a", item.Line.Tag!, "-m", item.Line.Title, sha).ConfigureAwait(false);
            if (!tagged.Ok)
            {
                batch.Close();
                return $"git tag {item.Line.Tag}: {tagged.Said}";
            }
        }
        if (committed || tags.Count > 0)
        {
            string[] push = ["push", "origin", "HEAD:main", "HEAD:develop", .. tags.Select(t => t.Line.Tag!)];
            var pushed = await git.RunAsync(ct, push).ConfigureAwait(false);
            if (!pushed.Ok)
            {
                batch.Close();
                return $"Đã tạo commit và tag trên máy nhưng push lỗi: {pushed.Said}. Tự push: git {string.Join(' ', push)}";
            }
        }

        Begin(batch, items, items.Count == 1 ? items[0].Line.Title : $"Lô · {items.Count} mục");
        return null;

        async Task<string> Undo(string why)
        {
            // Back to before the batch: the release commit leaves, the files go back (the tree was clean).
            if (committed) await git.RunAsync(CancellationToken.None, "reset", "--keep", "HEAD~1").ConfigureAwait(false);
            else if (changed.Count > 0) await git.RunAsync(CancellationToken.None, ["checkout", "--", .. changed]).ConfigureAwait(false);
            return why;
        }
    }

    /// <summary>
    /// Runs what failed in the last batch again, in a new batch with a new pattern: the same runs, their failed jobs only
    /// (what passed is kept), with no commit, tag or push. What went wrong, "" when the pattern was cancelled, or null
    /// once it runs.
    /// </summary>
    public async Task<string?> RerunAsync(CancellationToken ct = default)
    {
        if (IsRunning) return "Một lô đang chạy.";
        var again = _items.Where(i => i.CanRerun)
            .Select(i => new RunningItem(i.Candidate, i.Line with { RerunOf = i.RunId }, i.Workflow) { RunId = i.RunId }).ToList();
        if (again.Count == 0) return "Không có phần nào hỏng để chạy lại.";
        IReleaseBatch? batch;
        try
        {
            batch = await _gate.BeginAsync(again.Select(i => i.Line).ToList(), ct).ConfigureAwait(false);
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }
        if (batch is null) return "";
        Begin(batch, again, again.Count == 1 ? "Chạy lại " + again[0].Line.Title : $"Chạy lại · {again.Count} mục");
        return null;
    }

    private void Begin(IReleaseBatch batch, List<RunningItem> items, string title)
    {
        _batch = batch;
        _github.Reader = batch.ReadAsync;
        _items = items;
        _started = DateTimeOffset.Now;
        _title = title;
        _finishing = 0;
        _cts = new CancellationTokenSource();
        foreach (var item in items) item.Phase = ItemPhase.Running;
        Publish();
        _shell.Post(() => Started?.Invoke(this, EventArgs.Empty));
        _ = FollowAsync(_cts.Token);
    }

    /// <summary>Stops the batch: no more approvals; runs still going are cancelled while the batch can.</summary>
    public void Stop(bool cancelRuns = true)
    {
        var batch = _batch;
        if (batch is not null && cancelRuns && batch.IsOpen)
        {
            foreach (var item in _items.Where(i => !i.IsOver && i.RunId is not null))
            {
                _ = batch.CancelAsync(item.Line.Key, item.RunId!.Value);
                item.Phase = ItemPhase.Cancelled;
            }
        }
        foreach (var item in _items.Where(i => !i.IsOver)) item.Phase = ItemPhase.Cancelled;
        batch?.Close();
        _cts?.Cancel();
        Finish();
    }

    private async Task FollowAsync(CancellationToken ct)
    {
        var times = _store.Times();
        // Promotions start now (their workflow runs on main), and so do the runs to run again.
        foreach (var item in _items.Where(i => i.Line.Kind == ReleaseKind.ToolPromote || i.Line.RerunOf is not null))
        {
            var again = item.Line.RerunOf is not null;
            try
            {
                await (again ? _batch!.RerunAsync(item.Line.Key, ct) : _batch!.DispatchAsync(item.Line.Key, ct)).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                item.Phase = ItemPhase.Failed;
                item.Note = (again ? "Không chạy lại được: " : "Không chạy được tool-promote.yml: ") + e.Message;
            }
        }
        while (!ct.IsCancellationRequested && _items.Any(i => !i.IsOver))
        {
            var open = _batch?.IsOpen == true;
            foreach (var item in _items.Where(i => !i.IsOver))
            {
                var before = item.Phase;
                try
                {
                    await StepAsync(item, open, times, ct).ConfigureAwait(false);
                    if (item.Phase != before)
                        _log.LogInformation("Deploy: {Item} {Before} → {After}{Note}", item.Line.Title, before, item.Phase,
                            item.Note is { } note ? " (" + note + ")" : "");
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e)
                {
                    // A read failed (network, rate limit): try again next round.
                    item.Note = "Chưa đọc được trạng thái: " + e.Message;
                }
            }
            Publish();
            try
            {
                await Task.Delay(open || _batch?.IsOpen == true ? Poll : PublicPoll, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        _store.Save(times);
        Finish();
    }

    private async Task StepAsync(RunningItem item, bool open, StepTimes times, CancellationToken ct)
    {
        if (item.Phase == ItemPhase.Checking)
        {
            item.CheckingSince ??= DateTimeOffset.Now;
            if (item.CheckedAt is { } last && DateTimeOffset.Now - last < CheckEvery) return;
            item.CheckedAt = DateTimeOffset.Now;
            var problem = await CheckAsync(item, ct).ConfigureAwait(false);
            // The tool index is a file GitHub serves through a cache: a new version can take minutes to show.
            if (problem is not null && problem.StartsWith(IndexLag, StringComparison.Ordinal)
                && DateTimeOffset.Now - item.CheckingSince < IndexWait)
            {
                item.Note = "Đợi tool-index.json cập nhật (GitHub có thể trễ vài phút)…";
                return;
            }
            item.Note = problem;
            item.Phase = problem is null ? ItemPhase.Done : ItemPhase.Failed;
            return;
        }
        if (open)
        {
            var batch = _batch!;
            if (await batch.FindRunAsync(item.Line.Key, ct).ConfigureAwait(false) is not { } run) return;
            item.RunId = run.Id;
            item.Run = new RunView(run.Id, run.Status, run.Conclusion, run.Url);
            item.Steps = (await batch.StepsAsync(run.Id, ct).ConfigureAwait(false))
                .Select(s => new StepView(s.Job, s.Name, s.Status, s.Conclusion, s.StartedAt, s.CompletedAt)).ToList();
            if (run.Status == "waiting" && !batch.IsApproved(item.Line.Key))
            {
                var helm = _items.FirstOrDefault(i => i.Line.Kind == ReleaseKind.Helm);
                if (item.Line.Kind != ReleaseKind.Helm && helm is not null && helm.Phase != ItemPhase.Done)
                {
                    if (helm.IsOver)
                    {
                        // Its Helm did not come out: the tool's run stays waiting on GitHub, for a re-run of both.
                        item.Held = true;
                        item.Phase = ItemPhase.Refused;
                        item.Note = "Chưa duyệt vì Helm chưa ra. Chạy lại phần hỏng sẽ làm tiếp mục này.";
                        return;
                    }
                    item.Phase = ItemPhase.HeldForHelm;
                    return;
                }
                var answer = await batch.TryApproveAsync(item.Line.Key, run.Id, ct).ConfigureAwait(false);
                switch (answer.State)
                {
                    case ReleaseApproval.Approved:
                        item.Phase = ItemPhase.Approved;
                        item.Note = null;
                        break;
                    case ReleaseApproval.Refused:
                        item.Phase = ItemPhase.Refused;
                        item.Note = "Helm không tự duyệt: " + answer.Reason;
                        break;
                    case ReleaseApproval.Closed:
                        item.Phase = ItemPhase.Failed;
                        item.Note = "Lô đã đóng trước khi mục này được duyệt: tạo lô mới.";
                        break;
                }
                return;
            }
            if (batch.IsApproved(item.Line.Key)) item.Phase = ItemPhase.Approved;
        }
        else if (item.RunId is { } id)
        {
            var (run, steps) = await _github.RunAsync(id, ct).ConfigureAwait(false);
            item.Run = run;
            item.Steps = steps;
        }
        else
        {
            item.Phase = ItemPhase.Failed;
            item.Note = "Lô đã đóng trước khi thấy run của mục này.";
            return;
        }

        if (item.Run is { Status: "completed" } done)
        {
            if (done.Conclusion == "success")
            {
                // GitHub's list of jobs can lag behind the run: a run that ended has every step done.
                item.Steps = [.. item.Steps.Select(s => s.Status == "completed" ? s
                    : s with { Status = "completed", Conclusion = s.Conclusion ?? "success", CompletedAt = s.CompletedAt ?? DateTimeOffset.Now })];
                // A re-run's jobs that passed before keep their old times: nothing to learn twice.
                if (item.Line.RerunOf is null) times.Learn(item.Workflow, item.Steps);
                item.Unsteady = (await NotesAsync(done.Id, ct).ConfigureAwait(false))?.Unsteady;
                item.Phase = ItemPhase.Checking;
            }
            else
            {
                var cancelled = done.Conclusion == "cancelled";
                item.Note = cancelled ? null : (await NotesAsync(done.Id, ct).ConfigureAwait(false))?.Why ?? FailedStep(item.Steps)
                    ?? $"Run kết thúc: {done.Conclusion}. Mở run để xem bước lỗi.";
                item.Phase = cancelled ? ItemPhase.Cancelled : ItemPhase.Failed;
            }
        }
    }

    /// <summary>What the finished run says (failed tests, flaky ones); null when it could not be read: the result stands without it.</summary>
    private async Task<RunNotes?> NotesAsync(long run, CancellationToken ct)
    {
        try
        {
            return await _github.RunNotesAsync(run, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            _log.LogInformation("Deploy: run {Run}'s notes not read: {Why}", run, e.Message);
            return null;
        }
    }

    private static string? FailedStep(IReadOnlyList<StepView> steps) =>
        steps.FirstOrDefault(s => s.Conclusion == "failure") is { } s ? $"Hỏng: {s.Job}, bước \"{s.Name}\"." : null;

    private const string IndexLag = "tool-index.json chưa có";

    /// <summary>How long a new version may take to show in the served tool index before the item fails.</summary>
    public static TimeSpan IndexWait { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>How often a release not seen yet is read again.</summary>
    public static TimeSpan CheckEvery { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>After a successful run: the release is really out (null), or why not.</summary>
    private async Task<string?> CheckAsync(RunningItem item, CancellationToken ct)
    {
        try
        {
            switch (item.Line.Kind)
            {
                case ReleaseKind.Helm:
                    return await _github.CheckHelmReleaseAsync(item.Line.Tag!, ct).ConfigureAwait(false);
                default:
                    var id = item.Line.Key.Split(':')[0];
                    var version = item.Candidate.To.Split(' ')[0];
                    var tool = (await _github.ToolsAsync(ct, fresh: true).ConfigureAwait(false)).FirstOrDefault(t => t.Id == id);
                    var wantStable = item.Line.Kind == ReleaseKind.ToolPromote || item.Line.Title.EndsWith("stable", StringComparison.Ordinal);
                    if (tool?.Preview != version && item.Line.Kind == ReleaseKind.ToolPublish) return $"{IndexLag} {id} {version} (preview).";
                    if (wantStable && tool?.Stable != version) return $"{IndexLag} {id} {version} (stable).";
                    return null;
            }
        }
        catch (HttpRequestException e)
        {
            return "Chưa kiểm tra được bản phát hành: " + e.Message;
        }
    }

    private void Publish()
    {
        var times = _store.Times();
        var now = DateTimeOffset.Now;
        var progress = new BatchProgress(_title, _started, _items.Select(i => ItemTracker.Describe(i.Line.Key, i.Line.Title,
            i.Candidate.Kind, i.Workflow, i.Phase, i.Run, i.Steps, times, now, i.Phase == ItemPhase.Done ? i.Unsteady : i.Note) with
            {
                CanRerun = i.CanRerun,
            }).ToList());
        _latest = progress;
        _shell.Post(() =>
        {
            if (Current is null) Current = new BatchModel(progress);
            else Current.Update(progress);
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void Finish()
    {
        // IsRunning turns false last, once the log and the notification are done.
        if (_cts is null || Interlocked.Exchange(ref _finishing, 1) == 1) return;
        Publish();
        var ok = _items.All(i => i.Phase == ItemPhase.Done);
        var detail = string.Join(" · ", _items.Select(i => $"{i.Line.Title}: {(i.Phase switch { ItemPhase.Done => "xong", ItemPhase.Failed => "lỗi", ItemPhase.Cancelled => "đã hủy", _ => "chưa xong" })}{(i.Phase == ItemPhase.Done && i.Unsteady is not null ? " (có test chập chờn)" : "")}"));
        _store.Add(new HistoryEntry(_started, _title == "" ? "Lô" : _title + " (" + string.Join(", ", _items.Select(i => i.Line.Title)) + ")", ok,
            detail, DateTimeOffset.Now - _started));
        _github.Reader = null;
        _batch?.Close();
        _shell.Notify(ok ? "Deploy: lô đã xong" : "Deploy: lô có mục chưa xong", detail);
        _cts = null;
        _shell.Post(() => Changed?.Invoke(this, EventArgs.Empty));
    }

    private static string Title(Candidate c, bool stable) => c.Kind switch
    {
        ItemKind.Helm => "Helm v" + c.To,
        ItemKind.Tool => $"{c.Title} {c.To}" + (stable ? " · stable" : " · preview"),
        _ => $"{c.Title} {c.To.Split(' ')[0]} → stable",
    };
}
