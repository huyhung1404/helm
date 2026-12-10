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

    private void Run(long id, string workflow, string tag, string status = "waiting", string sha = Sha, string actor = "hung", string ev = "push", int minutesAfter = 1) =>
        _github.Runs[id] = new
        {
            id, name = "x", path = ".github/workflows/" + workflow, head_branch = tag, head_sha = sha, @event = ev, status, conclusion = (string?)null,
            created_at = _now.AddMinutes(minutesAfter), html_url = "u", actor = new { login = actor }, triggering_actor = new { login = actor },
        };

    [Fact]
    public async Task Approves_a_matching_waiting_run_once_and_closes_when_all_are_approved()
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
        Assert.False(session.IsOpen);
        Assert.Equal(ApprovalState.Closed, (await session.TryApproveAsync("flow", 2)).State);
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
                return Runs.TryGetValue(runId, out var r) ? Json(r) : new HttpResponseMessage(HttpStatusCode.NotFound);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(object value) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Text(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };
    }
}
