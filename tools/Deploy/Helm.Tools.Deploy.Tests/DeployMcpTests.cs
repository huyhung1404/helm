using System.Text.Json;

namespace Helm.Tools.Deploy.Tests;

/// <summary>deploy_status and deploy_start against a fake backend: what they read, what they pick, what they say.</summary>
public sealed class DeployMcpTests
{
    private sealed class FakeBackend : IDeployBackend
    {
        public List<Candidate> Candidates { get; } =
        [
            new("helm", "Helm", ItemKind.Helm, "0.112.0", "0.113.0", ["Deploy: MCP"]),
            new("spaces", "Spaces", ItemKind.Tool, null, "0.1.0", ["P1"]),
        ];

        public IReadOnlyList<CandidateRow>? Picked { get; private set; }
        public string? Answer { get; set; }
        public int Opened { get; set; }

        public string Repository => "huyhung1404/helm";
        public bool Sandbox => false;
        public bool TokenSet => true;
        public string? RepoFolder { get; set; } = @"C:\Project\Helm";
        public BatchModel? Running { get; private set; }
        public bool IsRunning => Running is not null;
        public event EventHandler? Changed;

        public Task<DeployData> LoadAsync(CancellationToken ct = default) =>
            Task.FromResult(new DeployData(Candidates, [new PreCheck("On main", true, "main")], [], [], [], null));

        public Task<string?> StartAsync(IReadOnlyList<CandidateRow> picked)
        {
            Picked = picked;
            if (Answer is null)
            {
                Running = new BatchModel(new BatchProgress("Helm v0.113.0", DateTimeOffset.Now,
                    [new ItemProgress("helm", "Helm v0.113.0", ItemKind.Helm, ItemStage.Building, 2, 9, "Build Windows", TimeSpan.FromMinutes(6))]));
                Changed?.Invoke(this, EventArgs.Empty);
            }
            return Task.FromResult(Answer);
        }

        public Task<string?> RerunAsync()
        {
            Reruns++;
            return Task.FromResult(Answer);
        }

        public int Reruns { get; private set; }

        /// <summary>A batch that is over, Helm failed.</summary>
        public void Fail() => Last = new BatchProgress("Helm v0.113.0", DateTimeOffset.Now,
            [new ItemProgress("helm", "Helm v0.113.0", ItemKind.Helm, ItemStage.Failed, 2, 9, null, null, Note: "Hỏng: FooTests.Bar", CanRerun: true)]);

        private BatchProgress? Last { get; set; }
        public BatchProgress? Progress => Last ?? Running?.Progress;

        public void Stop() { }
        public void ShowOverlay() { }
        public void OpenTokenSettings() { }
    }

    private static (DeployHolder Holder, FakeBackend Backend) Make()
    {
        var backend = new FakeBackend();
        var holder = new DeployHolder { Backend = backend, Post = a => a() };
        holder.OpenPage = () => backend.Opened++;
        return (holder, backend);
    }

    private static Task<object?> Call(DeployHolder holder, string name, string json) =>
        DeployMcp.Tools(holder).Single(t => t.Name == name).Run(JsonDocument.Parse(json).RootElement, CancellationToken.None);

    private static JsonElement Json(object? value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public async Task Status_lists_candidates_and_checks()
    {
        var (holder, _) = Make();
        var result = Json(await Call(holder, "deploy_status", "{}"));
        Assert.Equal(2, result.GetProperty("candidates").GetArrayLength());
        Assert.Equal("helm", result.GetProperty("candidates")[0].GetProperty("key").GetString());
        Assert.True(result.GetProperty("ready").GetBoolean());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("running").ValueKind);
    }

    [Fact]
    public async Task Start_picks_only_the_named_items_and_opens_deploy()
    {
        var (holder, backend) = Make();
        var result = Json(await Call(holder, "deploy_start", """{"items":["helm"]}"""));
        Assert.True(result.GetProperty("started").GetBoolean());
        Assert.Equal("helm", Assert.Single(backend.Picked!).Candidate.Key);
        Assert.Equal(1, backend.Opened);

        var progress = Json(await Call(holder, "deploy_status", """{"progress_only":true}"""));
        Assert.Equal("Building", progress.GetProperty("running").GetProperty("items")[0].GetProperty("stage").GetString());
    }

    [Fact]
    public async Task A_tool_goes_stable_only_when_asked()
    {
        var (holder, backend) = Make();
        await Call(holder, "deploy_start", """{"items":["helm","spaces"],"stable":["spaces"]}""");
        Assert.True(backend.Picked!.Single(p => p.Candidate.Key == "spaces").Stable);

        var (holder2, backend2) = Make();
        await Call(holder2, "deploy_start", """{"items":["spaces"]}""");
        Assert.False(Assert.Single(backend2.Picked!).Stable);
    }

    [Fact]
    public async Task A_cancelled_pattern_says_nothing_was_pushed()
    {
        var (holder, backend) = Make();
        backend.Answer = "";
        var result = Json(await Call(holder, "deploy_start", """{"items":["helm"]}"""));
        Assert.False(result.GetProperty("started").GetBoolean());
        Assert.Contains("huỷ", result.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Rerun_opens_deploy_and_needs_a_failure()
    {
        var (holder, backend) = Make();
        Assert.False(Json(await Call(holder, "deploy_rerun", "{}")).GetProperty("started").GetBoolean());
        Assert.Equal(0, backend.Reruns);

        backend.Fail();
        var item = Json(await Call(holder, "deploy_status", """{"progress_only":true}""")).GetProperty("running").GetProperty("items")[0];
        Assert.Equal((true, "Hỏng: FooTests.Bar"), (item.GetProperty("can_rerun").GetBoolean(), item.GetProperty("note").GetString()));
        var result = Json(await Call(holder, "deploy_rerun", "{}"));
        Assert.True(result.GetProperty("started").GetBoolean());
        Assert.Equal("helm", result.GetProperty("items")[0].GetString());
        Assert.Equal((1, 1), (backend.Reruns, backend.Opened));

        backend.Answer = "";
        Assert.Contains("huỷ", Json(await Call(holder, "deploy_rerun", "{}")).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task An_unknown_item_is_refused_with_what_can_go()
    {
        var (holder, backend) = Make();
        var result = Json(await Call(holder, "deploy_start", """{"items":["flow"]}"""));
        Assert.False(result.GetProperty("started").GetBoolean());
        Assert.Contains("helm, spaces", result.GetProperty("reason").GetString());
        Assert.Null(backend.Picked);
    }

    [Fact]
    public void Start_is_not_read_only_so_Helm_asks_first()
    {
        var tools = DeployMcp.Tools(new DeployHolder());
        Assert.True(tools.Single(t => t.Name == "deploy_status").ReadOnly);
        Assert.False(tools.Single(t => t.Name == "deploy_start").ReadOnly);
        Assert.False(tools.Single(t => t.Name == "deploy_rerun").ReadOnly);
    }
}
