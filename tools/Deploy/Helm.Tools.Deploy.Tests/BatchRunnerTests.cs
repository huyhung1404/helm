using System.Net;
using System.Text;
using Helm.Sdk.Releasing;
using Helm.Sdk.Shell;

namespace Helm.Tools.Deploy.Tests;

/// <summary>A whole batch against a real git repository whose origin is a local bare repository; GitHub and Helm's gate are fakes.</summary>
public sealed class BatchRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "helm-deploy-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _work;
    private readonly string _origin;
    private readonly ProcessGit _git;
    private readonly FakeShell _shell = new();
    private readonly FakeGate _gate = new();

    public BatchRunnerTests()
    {
        _work = Path.Combine(_root, "work");
        _origin = Path.Combine(_root, "origin.git");
        Directory.CreateDirectory(_work);
        Run(_root, "init", "--bare", "-b", "main", _origin);
        _git = new ProcessGit(_work);
        Git("init", "-b", "main");
        Git("config", "user.name", "Test");
        Git("config", "user.email", "test@example.com");
        Git("config", "commit.gpgsign", "false");
        Git("config", "tag.gpgsign", "false");
        // origin looks like GitHub but goes to the local bare repository.
        Git("remote", "add", "origin", "https://github.com/o/helm.git");
        Git("config", $"url.{_origin.Replace('\\', '/')}.insteadOf", "https://github.com/o/helm.git");
        Write("Directory.Build.props", "<Project><PropertyGroup>\n    <Version>0.111.0</Version>\n  </PropertyGroup></Project>\n");
        Write("CHANGELOG.md", "# Changelog\n\n## [Unreleased]\n\n### Added\n- Deploy.\n\n## [0.111.0] - 2026-12-10\n\n- Old.\n");
        Write(".github/workflows/release.yml", "name: Release\n");
        Write(".github/workflows/tool-release.yml", "name: Tool release\n");
        Write(".github/workflows/tool-promote.yml", "name: Tool promote\n");
        Write("tools/Flow/tool.json", "{\n  \"id\": \"flow\",\n  \"version\": \"0.1.0\",\n  \"windows\": \"a.csproj\"\n}\n");
        Git("add", "-A");
        Git("commit", "-m", "feat(flow): waterfall");
        Git("tag", "v0.111.0");
        Git("push", "origin", "main", "main:develop", "v0.111.0");
        Git("fetch", "origin");
    }

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    static BatchRunnerTests() => BatchRunner.CheckEvery = TimeSpan.Zero;

    private BatchRunner Runner(int indexLag = 0) => new(_gate, _shell, new DeployStore(Path.Combine(_root, "store")),
        new PublicGitHub(new HttpClient(new FakeGitHub(indexLag)), "o/helm"), TimeSpan.FromMilliseconds(20));

    private async Task<IReadOnlyList<CandidateRow>> Picked()
    {
        var repo = await new RepoReader(_git).ReadAsync(fetch: true, TestContext.Current.CancellationToken);
        Assert.Null(repo.Problem);
        return ReleasePlanner.Candidates(repo, []).Select(c => new CandidateRow(c)).ToList();
    }

    [Fact]
    public async Task A_batch_commits_tags_pushes_and_approves_the_tool_only_after_Helm_is_out()
    {
        var runner = Runner();
        var picked = await Picked();
        Assert.Equal(["helm", "flow"], picked.Select(p => p.Candidate.Key));

        Assert.Null(await runner.StartAsync(_git, picked, TestContext.Current.CancellationToken));

        // The release commit is on origin's main and develop, with both tags.
        var head = Git("rev-parse", "HEAD");
        Assert.Equal(head, Run(_root, "--git-dir", _origin, "rev-parse", "main"));
        Assert.Equal(head, Run(_root, "--git-dir", _origin, "rev-parse", "develop"));
        Assert.Equal(head, Run(_root, "--git-dir", _origin, "rev-parse", "v0.112.0^{commit}"));
        Assert.Equal(head, Run(_root, "--git-dir", _origin, "rev-parse", "tool/flow/v0.1.0^{commit}"));
        Assert.Equal("chore: release Helm v0.112.0, Flow 0.1.0 · preview", Git("log", "-1", "--format=%s"));
        Assert.Contains("<Version>0.112.0</Version>", File.ReadAllText(Path.Combine(_work, "Directory.Build.props")));
        Assert.Contains("## [0.112.0] - ", File.ReadAllText(Path.Combine(_work, "CHANGELOG.md")));

        // Helm was shown exactly this commit and these workflow files.
        Assert.All(_gate.Lines, l => Assert.Equal(head, l.CommitSha));
        Assert.Equal("name: Release\n", _gate.Lines.Single(l => l.Kind == ReleaseKind.Helm).WorkflowText);

        await Until(() => !runner.IsRunning);
        Assert.Equal(["helm", "flow"], _gate.Batch!.Approved);
        Assert.True(_gate.Batch.FlowApprovedAfterHelmDone);
        Assert.All(runner.Current!.Progress.Items, i => Assert.Equal(ItemStage.Done, i.Stage));
        Assert.Contains(_shell.Notes, n => n.StartsWith("Deploy: lô đã xong", StringComparison.Ordinal));
        Assert.True(new DeployStore(Path.Combine(_root, "store")).History().Single().Ok);
    }

    [Fact]
    public async Task A_tool_index_served_late_is_waited_for()
    {
        var runner = Runner(indexLag: 3);
        Assert.Null(await runner.StartAsync(_git, await Picked(), TestContext.Current.CancellationToken));
        await Until(() => !runner.IsRunning);
        Assert.All(runner.Current!.Progress.Items, i => Assert.Equal(ItemStage.Done, i.Stage));
    }

    [Fact]
    public async Task Agents_read_the_batch_as_last_read_even_while_the_page_has_not_caught_up()
    {
        // A UI thread that never runs what is posted to it: the page stays behind, agents do not.
        var late = new LateShell();
        var runner = new BatchRunner(_gate, late, new DeployStore(Path.Combine(_root, "store")),
            new PublicGitHub(new HttpClient(new FakeGitHub(0)), "o/helm"), TimeSpan.FromMilliseconds(20));
        Assert.Null(await runner.StartAsync(_git, await Picked(), TestContext.Current.CancellationToken));
        await Until(() => !runner.IsRunning);

        Assert.Null(runner.Current);
        Assert.All(runner.Latest!.Items, i =>
        {
            Assert.Equal(ItemStage.Done, i.Stage);
            Assert.Equal(i.StepsTotal, i.StepsDone);
        });
    }

    private sealed class LateShell : IToolShell
    {
        public void Notify(string title, string message)
        {
        }

        public void Post(Action action)
        {
        }

        public void OpenTool(string id)
        {
        }
    }

    [Fact]
    public async Task A_tool_index_that_never_shows_the_version_fails_after_the_wait()
    {
        var wait = BatchRunner.IndexWait;
        BatchRunner.IndexWait = TimeSpan.FromMilliseconds(200);
        try
        {
            var runner = Runner(indexLag: int.MaxValue);
            Assert.Null(await runner.StartAsync(_git, await Picked(), TestContext.Current.CancellationToken));
            await Until(() => !runner.IsRunning);
            var flow = runner.Current!.Progress.Items.Single(i => i.Key == "flow");
            Assert.Equal(ItemStage.Failed, flow.Stage);
            Assert.Contains("tool-index.json chưa có flow 0.1.0", flow.Note);
        }
        finally
        {
            BatchRunner.IndexWait = wait;
        }
    }

    [Fact]
    public async Task Cancelling_the_pattern_leaves_the_repository_as_it_was()
    {
        _gate.Cancel = true;
        var before = Git("rev-parse", "HEAD");
        var runner = Runner();
        Assert.Equal("", await runner.StartAsync(_git, await Picked(), TestContext.Current.CancellationToken));
        Assert.Equal(before, Git("rev-parse", "HEAD"));
        Assert.Equal("", Git("status", "--porcelain"));
        Assert.Equal("", Git("tag", "--list", "v0.112.0"));
        Assert.Equal(before, Run(_root, "--git-dir", _origin, "rev-parse", "main"));
    }

    [Fact]
    public async Task A_stale_main_is_refused_before_anything_changes()
    {
        Write("x.txt", "local");
        Git("add", "x.txt");
        Git("commit", "-m", "local only");
        var runner = Runner();
        var problem = await runner.StartAsync(_git, await Picked(), TestContext.Current.CancellationToken);
        Assert.StartsWith("Khớp GitHub", problem);
        Assert.Empty(_gate.Lines);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.True(done(), "timed out");
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_work, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string Git(params string[] args) => Run(_work, args);

    private static string Run(string folder, params string[] args)
    {
        var result = new ProcessGit(folder).RunAsync(CancellationToken.None, args).GetAwaiter().GetResult();
        Assert.True(result.Ok, $"git {string.Join(' ', args)}: {result.Said}");
        return result.Text;
    }

    private sealed class FakeShell : IToolShell
    {
        public List<string> Notes { get; } = [];

        public void Notify(string title, string message)
        {
            lock (Notes) Notes.Add(title + ": " + message);
        }

        public void Post(Action action) => action();

        public void OpenTool(string id)
        {
        }
    }

    private sealed class FakeGate : IReleaseGate
    {
        public bool Cancel { get; set; }
        public List<ReleaseLine> Lines { get; } = [];
        public FakeBatch? Batch { get; private set; }
        public bool IsSupported => true;
        public bool IsConfigured => true;
        public string Repository => "o/helm";
        public bool IsSandbox => false;

        public void OpenSettings()
        {
        }

        public Task<IReleaseBatch?> BeginAsync(IReadOnlyList<ReleaseLine> lines, CancellationToken ct = default)
        {
            Lines.AddRange(lines);
            if (Cancel) return Task.FromResult<IReleaseBatch?>(null);
            Batch = new FakeBatch(lines);
            return Task.FromResult<IReleaseBatch?>(Batch);
        }
    }

    /// <summary>
    /// Runs as GitHub would play them: Helm waits for approval at once, then runs and succeeds; a tool builds first,
    /// then waits, then publishes. Each read moves a run one step.
    /// </summary>
    private sealed class FakeBatch(IReadOnlyList<ReleaseLine> lines) : IReleaseBatch
    {
        private readonly Dictionary<string, int> _tick = [];
        private readonly HashSet<string> _approved = [];
        private readonly Dictionary<string, int> _approvedAt = [];
        private bool _helmCompleted;

        public List<string> Approved { get; } = [];
        public bool FlowApprovedAfterHelmDone { get; private set; }
        public IReadOnlyList<ReleaseLine> Lines { get; } = lines;
        public DateTimeOffset ExpiresAt => DateTimeOffset.Now.AddHours(2);
        public bool IsOpen { get; private set; } = true;
        public event EventHandler? Closed;

        public bool IsApproved(string key)
        {
            lock (_approved) return _approved.Contains(key);
        }

        public Task<ReleaseRun?> FindRunAsync(string key, CancellationToken ct = default)
        {
            lock (_approved)
            {
                var t = _tick[key] = _tick.GetValueOrDefault(key) + 1;
                var helm = key == "helm";
                var approved = _approved.Contains(key);
                string status;
                string? conclusion = null;
                if (!approved) status = helm || t > 2 ? "waiting" : "in_progress";
                else if (t - _approvedAt[key] < 3) status = "in_progress";
                else
                {
                    status = "completed";
                    conclusion = "success";
                }
                if (helm && status == "completed") _helmCompleted = true;
                return Task.FromResult<ReleaseRun?>(new ReleaseRun(helm ? 1 : 2, status, conclusion, "u", DateTimeOffset.Now, DateTimeOffset.Now));
            }
        }

        public Task<IReadOnlyList<ReleaseStep>> StepsAsync(long runId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReleaseStep>>([new ReleaseStep("job", "Build", "completed", "success", DateTimeOffset.Now.AddSeconds(-5), DateTimeOffset.Now)]);

        public Task<ReleaseApprovalResult> TryApproveAsync(string key, long runId, CancellationToken ct = default)
        {
            lock (_approved)
            {
                _approved.Add(key);
                _approvedAt[key] = _tick.GetValueOrDefault(key);
                Approved.Add(key);
                if (key == "flow") FlowApprovedAfterHelmDone = _helmCompleted;
                return Task.FromResult(new ReleaseApprovalResult(ReleaseApproval.Approved, null));
            }
        }

        public Task DispatchAsync(string key, CancellationToken ct = default) => Task.CompletedTask;

        public Task CancelAsync(string key, long runId, CancellationToken ct = default) => Task.CompletedTask;

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Closed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose() => Close();
    }

    /// <param name="indexLag">How many reads of the tool index still serve the old one (GitHub's cache).</param>
    private sealed class FakeGitHub(int indexLag = 0) : HttpMessageHandler
    {
        private int _indexReads;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("/tool-index.json", StringComparison.Ordinal) && ++_indexReads <= indexLag)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"tools":{}}""", Encoding.UTF8, "application/json") });
            string? body = url switch
            {
                _ when url.EndsWith("/releases/tags/v0.112.0", StringComparison.Ordinal) =>
                    """{"draft":false,"assets":[{"name":"Helm-win-Setup.exe","digest":"sha256:aa"},{"name":"Helm-android.apk","digest":"sha256:bb"}]}""",
                _ when url.Contains("/tool-index.json", StringComparison.Ordinal) =>
                    """{"tools":{"flow":{"windows":{"preview":{"version":"0.1.0"}}}}}""",
                _ => null,
            };
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
