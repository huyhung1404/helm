using System.Net;
using System.Text;
using System.Text.Json;
using Helm.Core.Deploy;
using Helm.Core.Sync;

namespace Helm.Tests.Deploy;

public class UnlockPatternTests
{
    [Fact]
    public void A_straight_stroke_over_a_free_dot_takes_it()
    {
        Assert.Equal([0, 1, 2], UnlockPattern.Normalize([0, 2]));
        Assert.Equal([0, 4, 8], UnlockPattern.Normalize([0, 8]));
        // Used already: the stroke passes over it.
        Assert.Equal([1, 0, 2], UnlockPattern.Normalize([1, 0, 2]));
        // A knight's move has no dot between.
        Assert.Equal([0, 5], UnlockPattern.Normalize([0, 5]));
    }

    [Fact]
    public void Short_and_well_known_shapes_are_refused()
    {
        Assert.NotNull(UnlockPattern.Weakness([0, 1, 2, 5, 8]));
        Assert.NotNull(UnlockPattern.Weakness([0, 1, 2, 5, 8, 7, 6, 3])); // the border
        Assert.NotNull(UnlockPattern.Weakness([2, 5, 8, 7, 6, 3, 0, 1])); // the border turned
        Assert.NotNull(UnlockPattern.Weakness([8, 7, 6, 4, 2, 1, 0])); // Z backwards
        Assert.Null(UnlockPattern.Weakness([3, 1, 5, 7, 4, 2]));
    }
}

public class ReleaseTokenStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-release-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly int[] Good = [3, 1, 5, 7, 4, 2];
    private static readonly int[] Other = [6, 4, 2, 5, 1, 3];

    private ReleaseTokenStore Store() => new(Path.Combine(_dir, "token.bin"), new PlainSecretProtector(), () => _now,
        () => new PatternKdf(8 * 1024, 1, 1, new byte[16]));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task The_right_pattern_opens_the_token_and_the_file_does_not_hold_it_in_clear()
    {
        var store = Store();
        await store.SaveAsync("github_pat_SECRET", Good, "o/r", null);
        Assert.DoesNotContain("SECRET", Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(_dir, "token.bin"))));
        var opened = await store.UnlockAsync(Good);
        Assert.Equal(UnlockOutcome.Opened, opened.Outcome);
        Assert.Equal("github_pat_SECRET", opened.Token);
    }

    [Fact]
    public async Task Wrong_patterns_wait_then_wipe()
    {
        var store = Store();
        await store.SaveAsync("t", Good, "o/r", null);
        Assert.Equal(UnlockOutcome.Wrong, (await store.UnlockAsync(Other)).Outcome);
        Assert.Equal(UnlockOutcome.Wrong, (await store.UnlockAsync(Other)).Outcome);
        var third = await store.UnlockAsync(Other);
        Assert.Equal(UnlockOutcome.Waiting, third.Outcome);
        Assert.Equal(2, third.TriesLeft);
        // While waiting even the right pattern is not tried.
        Assert.Equal(UnlockOutcome.Waiting, (await store.UnlockAsync(Good)).Outcome);
        _now = _now.AddSeconds(31);
        Assert.Equal(UnlockOutcome.Waiting, (await store.UnlockAsync(Other)).Outcome);
        _now = _now.AddMinutes(6);
        Assert.Equal(UnlockOutcome.Wiped, (await store.UnlockAsync(Other)).Outcome);
        Assert.False(store.Exists);
        Assert.Equal(UnlockOutcome.Missing, (await store.UnlockAsync(Good)).Outcome);
    }

    [Fact]
    public async Task A_right_pattern_resets_the_count()
    {
        var store = Store();
        await store.SaveAsync("t", Good, "o/r", null);
        await store.UnlockAsync(Other);
        await store.UnlockAsync(Other);
        Assert.Equal(UnlockOutcome.Opened, (await store.UnlockAsync(Good)).Outcome);
        Assert.Equal(0, store.Info()!.Failures);
    }

    [Fact]
    public async Task A_weak_pattern_cannot_seal()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Store().SaveAsync("t", [0, 1, 2, 5, 8, 7, 6, 3], "o/r", null));
    }

    [Fact]
    public async Task Changing_the_pattern_keeps_the_token()
    {
        var store = Store();
        await store.SaveAsync("tok", Good, "o/r", null);
        Assert.Equal(UnlockOutcome.Opened, (await store.ChangePatternAsync(Good, Other)).Outcome);
        Assert.Equal(UnlockOutcome.Wrong, (await store.UnlockAsync(Good)).Outcome);
        Assert.Equal("tok", (await store.UnlockAsync(Other)).Token);
    }
}

public class ReleaseSessionTests : IDisposable
{
    private const string Repo = "o/helm";
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";
    private const string Workflow = "name: Release\non: push\n";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-session-" + Guid.NewGuid().ToString("N"));
    private readonly FakeGitHub _github = new();
    private DateTimeOffset _now = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static ReleaseItem HelmItem(string sha = Sha) => new("helm", ReleaseItemKind.Helm, "Helm v1.2.3", ReleaseItem.HelmWorkflow, "v1.2.3", sha, Workflow);

    private static ReleaseItem ToolItem() => new("flow", ReleaseItemKind.ToolPublish, "Flow 0.2.0", ReleaseItem.ToolWorkflow, "tool/flow/v0.2.0", Sha, Workflow);

    private ReleaseSession Session(params ReleaseItem[] items) =>
        new(new ReleasePlan(Repo, items), new GitHubActionsClient(new HttpClient(_github), Repo, "tok"), "hung", new WorkflowApprovals(Path.Combine(_dir, "wf.json")), () => _now);

    private void Run(long id, string workflow, string tag, string status = "waiting", string sha = Sha, string actor = "hung", string ev = "push", int minutesAfter = 1, string? conclusion = null, int attempt = 1) =>
        _github.Runs[id] = new
        {
            id, name = "x", path = ".github/workflows/" + workflow, head_branch = tag, head_sha = sha, @event = ev, status, conclusion, run_attempt = attempt,
            created_at = _now.AddMinutes(minutesAfter), html_url = "u", actor = new { login = actor }, triggering_actor = new { login = actor },
        };

    [Fact]
    public async Task Approves_a_matching_waiting_run_once_and_keeps_reading_until_it_is_closed()
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = Workflow;
        _github.Files[$"{Sha}/.github/workflows/tool-release.yml"] = Workflow.Replace("\n", "\r\n");
        Run(1, "release.yml", "v1.2.3");
        Run(2, "tool-release.yml", "tool/flow/v0.2.0", status: "in_progress");
        using var session = Session(HelmItem(), ToolItem());

        Assert.Equal(ApprovalState.Approved, (await session.TryApproveAsync("helm", 1)).State);
        Assert.Equal([1L], _github.Approved);
        Assert.Equal(ApprovalState.NotWaiting, (await session.TryApproveAsync("helm", 1)).State);
        Assert.Equal(ApprovalState.NotWaiting, (await session.TryApproveAsync("flow", 2)).State);

        Run(2, "tool-release.yml", "tool/flow/v0.2.0");
        Assert.Equal(ApprovalState.Approved, (await session.TryApproveAsync("flow", 2)).State);
        // Nothing is left to approve: the token only reads the runs to their end.
        Assert.True(session.IsOpen);
        Assert.Equal(ApprovalState.NotWaiting, (await session.TryApproveAsync("flow", 2)).State);
        Assert.Equal([1L, 2L], _github.Approved);
        Assert.Equal(2, (await session.FindRunAsync("flow"))!.Id);

        session.Close();
        Assert.False(session.IsOpen);
        Assert.Equal(ApprovalState.Closed, (await session.TryApproveAsync("flow", 2)).State);
        Assert.Throws<InvalidOperationException>(() => session.Reader);
    }

    [Theory]
    [InlineData("other-sha")]
    [InlineData("other-actor")]
    [InlineData("other-tag")]
    [InlineData("other-workflow")]
    [InlineData("old-run")]
    [InlineData("changed-file")]
    public async Task Refuses_anything_the_plan_does_not_name(string what)
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = what == "changed-file" ? Workflow + "  evil: true\n" : Workflow;
        _github.Files[$"{new string('f', 40)}/.github/workflows/release.yml"] = Workflow;
        switch (what)
        {
            case "other-sha": Run(1, "release.yml", "v1.2.3", sha: new string('f', 40)); break;
            case "other-actor": Run(1, "release.yml", "v1.2.3", actor: "mallory"); break;
            case "other-tag": Run(1, "release.yml", "v9.9.9"); break;
            case "other-workflow": Run(1, "ci.yml", "v1.2.3"); break;
            case "old-run": Run(1, "release.yml", "v1.2.3", minutesAfter: -30); break;
            default: Run(1, "release.yml", "v1.2.3"); break;
        }
        using var session = Session(HelmItem());
        var result = await session.TryApproveAsync("helm", 1);
        Assert.Equal(ApprovalState.Refused, result.State);
        Assert.Empty(_github.Approved);
    }

    [Fact]
    public async Task An_item_stays_bound_to_its_first_run()
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = Workflow;
        _github.Files[$"{Sha}/.github/workflows/tool-release.yml"] = Workflow;
        Run(1, "release.yml", "v1.2.3");
        Run(3, "tool-release.yml", "tool/flow/v0.2.0", status: "in_progress");
        using var session = Session(HelmItem(), ToolItem());
        await session.TryApproveAsync("helm", 1);
        Run(2, "release.yml", "v1.2.3");
        // "helm" is done; a second run of the same tag (a re-run, say) is never approved by this batch.
        Assert.NotEqual(ApprovalState.Approved, (await session.TryApproveAsync("helm", 2)).State);
        Assert.Equal([1L], _github.Approved);
    }

    [Fact]
    public async Task Closes_after_its_lifetime()
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = Workflow;
        Run(1, "release.yml", "v1.2.3");
        using var session = Session(HelmItem());
        _now += ReleaseSession.Lifetime;
        Assert.Equal(ApprovalState.Closed, (await session.TryApproveAsync("helm", 1)).State);
        Assert.Empty(_github.Approved);
    }

    [Fact]
    public async Task A_re_run_runs_the_named_run_again_once_and_waits_for_its_new_attempt()
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = Workflow;
        Run(1, "release.yml", "v1.2.3", status: "completed", minutesAfter: -300, conclusion: "failure");
        using var session = Session(HelmItem() with { RerunOf = 1 });
        Assert.Null(await session.FindRunAsync("helm"));
        await session.RerunAsync("helm");
        await session.RerunAsync("helm");
        Assert.Equal([1L], _github.Reruns);
        // GitHub still shows the failed attempt for a moment: not this batch's.
        Assert.Null(await session.FindRunAsync("helm"));
        Run(1, "release.yml", "v1.2.3", minutesAfter: -300, attempt: 2);
        Assert.Equal(2, (await session.FindRunAsync("helm"))!.Attempt);
        Assert.Equal(ApprovalState.Approved, (await session.TryApproveAsync("helm", 1)).State);
        Assert.Equal(ApprovalState.NotWaiting, (await session.TryApproveAsync("helm", 1)).State);
        Assert.Equal([1L], _github.Approved);
    }

    [Fact]
    public async Task A_run_that_still_waits_goes_on_without_being_run_again()
    {
        _github.Files[$"{Sha}/.github/workflows/tool-release.yml"] = Workflow;
        Run(2, "tool-release.yml", "tool/flow/v0.2.0", minutesAfter: -300);
        using var session = Session(ToolItem() with { RerunOf = 2 });
        // Not before the batch asked to go on with it.
        Assert.Equal(ApprovalState.NotWaiting, (await session.TryApproveAsync("flow", 2)).State);
        await session.RerunAsync("flow");
        Assert.Empty(_github.Reruns);
        Assert.Equal(ApprovalState.Approved, (await session.TryApproveAsync("flow", 2)).State);
    }

    [Theory]
    [InlineData("other-sha")]
    [InlineData("other-actor")]
    [InlineData("other-tag")]
    [InlineData("other-workflow")]
    [InlineData("changed-file")]
    [InlineData("succeeded")]
    [InlineData("not-a-re-run")]
    public async Task Never_runs_anything_else_again(string what)
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = what == "changed-file" ? Workflow + "  evil: true\n" : Workflow;
        Run(1, what == "other-workflow" ? "ci.yml" : "release.yml", what == "other-tag" ? "v9.9.9" : "v1.2.3", status: "completed",
            sha: what == "other-sha" ? new string('f', 40) : Sha, actor: what == "other-actor" ? "mallory" : "hung", minutesAfter: -300,
            conclusion: what == "succeeded" ? "success" : "failure");
        using var session = Session(HelmItem() with { RerunOf = what == "not-a-re-run" ? null : 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RerunAsync("helm"));
        Assert.Empty(_github.Reruns);
    }

    [Fact]
    public async Task A_re_run_is_bound_to_its_run()
    {
        _github.Files[$"{Sha}/.github/workflows/release.yml"] = Workflow;
        Run(1, "release.yml", "v1.2.3", status: "completed", minutesAfter: -300, conclusion: "failure");
        Run(9, "release.yml", "v1.2.3");
        using var session = Session(HelmItem() with { RerunOf = 1 });
        await session.RerunAsync("helm");
        Assert.Equal(ApprovalState.Refused, (await session.TryApproveAsync("helm", 9)).State);
        Assert.Empty(_github.Approved);
    }

    [Fact]
    public async Task Stopping_a_batch_still_cancels_its_run_though_it_closes_at_once()
    {
        Run(1, "release.yml", "v1.2.3", status: "in_progress");
        var session = Session(HelmItem());
        _github.Hold = new TaskCompletionSource();
        var cancel = session.CancelAsync("helm", 1);
        session.Close();
        _github.Hold.SetResult();
        await cancel;
        Assert.Equal([1L], _github.Cancelled);
    }

    [Theory]
    [InlineData("releases?per_page=8", true)]
    [InlineData("releases/tags/v1.2.3", true)]
    [InlineData("actions/runs/12", true)]
    [InlineData("actions/runs/12/jobs?per_page=50", true)]
    [InlineData("actions/workflows/ci.yml/runs?head_sha=ab&per_page=5", true)]
    [InlineData("check-runs/7/annotations?per_page=50", true)]
    [InlineData("contents/tool-index.json?ref=tool-packages", true)]
    [InlineData("actions/secrets", false)]
    [InlineData("actions/runs/12/logs", false)]
    [InlineData("contents/other.json", false)]
    [InlineData("../../user", false)]
    [InlineData("releases/../actions/secrets", false)]
    [InlineData("releases#/../x", false)]
    [InlineData("", false)]
    public async Task Reads_only_the_paths_a_release_needs(string path, bool allowed)
    {
        using var session = Session(HelmItem());
        if (allowed) Assert.Equal("read " + path, await session.Reader.ReadAsync(path));
        else await Assert.ThrowsAsync<ArgumentException>(() => session.Reader.ReadAsync(path));
    }

    [Fact]
    public async Task A_promotion_is_approved_only_after_Helm_started_it()
    {
        _github.Files[$"{Sha}/.github/workflows/tool-promote.yml"] = Workflow;
        var item = new ReleaseItem("flow:stable", ReleaseItemKind.ToolPromote, "Flow 0.1.4 · stable", ReleaseItem.PromoteWorkflow, null, Sha, Workflow,
            new Dictionary<string, string> { ["id"] = "flow", ["version"] = "0.1.4" });
        Run(5, "tool-promote.yml", "main", ev: "workflow_dispatch");
        using var session = Session(item);
        Assert.Equal(ApprovalState.Refused, (await session.TryApproveAsync("flow:stable", 5)).State);
        await session.DispatchAsync("flow:stable");
        Assert.Single(_github.Dispatches);
        Assert.Equal(ApprovalState.Approved, (await session.TryApproveAsync("flow:stable", 5)).State);
    }

    [Fact]
    public void The_diff_shows_only_what_changed()
    {
        var lines = WorkflowDiff.Changes("a\nb\nc\nd\ne\nf\ng\n", "a\nb\nc\nd\nX\nf\ng\n", context: 1);
        Assert.Equal(["  d", "- e", "+ X", "  f"], lines);
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public readonly Dictionary<long, object> Runs = [];
        public readonly Dictionary<string, string> Files = [];
        public readonly List<long> Approved = [];
        public readonly List<string> Dispatches = [];
        public readonly List<long> Reruns = [];
        public readonly List<long> Cancelled = [];
        public TaskCompletionSource? Hold;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!;
            if (url.Host == "raw.githubusercontent.com")
            {
                var key = string.Join('/', url.AbsolutePath.Split('/').Skip(3));
                return Files.TryGetValue(key, out var text) ? Text(text) : new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            Assert.Equal("Bearer tok", request.Headers.Authorization?.ToString());
            var path = url.AbsolutePath;
            var parts = path.Split('/');
            if (Hold is { } hold) await hold.Task;
            if (path.EndsWith("/rerun-failed-jobs"))
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Reruns.Add(long.Parse(parts[^2]));
                return new HttpResponseMessage(HttpStatusCode.Created);
            }
            if (path.EndsWith("/cancel"))
            {
                Cancelled.Add(long.Parse(parts[^2]));
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }
            if (path.EndsWith("/pending_deployments"))
            {
                var id = long.Parse(parts[^2]);
                if (request.Method == HttpMethod.Post)
                {
                    Approved.Add(id);
                    var run = JsonSerializer.SerializeToElement(Runs[id]);
                    return Json(new { });
                }
                var waiting = JsonSerializer.SerializeToElement(Runs[id]).GetProperty("status").GetString() == "waiting";
                return Json(waiting ? new object[] { new { environment = new { id = 7, name = "release" }, current_user_can_approve = true } } : []);
            }
            if (path.EndsWith("/dispatches"))
            {
                Dispatches.Add(await request.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            if (parts[^2] == "runs" && long.TryParse(parts[^1], out var runId))
                return Runs.TryGetValue(runId, out var r) ? Json(r) : Text("read " + url.PathAndQuery["/repos/o/helm/".Length..]);
            return Text("read " + url.PathAndQuery["/repos/o/helm/".Length..]);
        }

        private static HttpResponseMessage Json(object value) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Text(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };
    }
}
