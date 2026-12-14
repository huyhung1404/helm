namespace Helm.Tools.Deploy.Tests;

public class ReleaseFilesTests
{
    [Fact]
    public void Versions_move_on()
    {
        Assert.Equal("0.112.0", ReleaseFiles.NextMinor("0.111.0"));
        Assert.Equal("0.1.5", ReleaseFiles.NextPatch("v0.1.4"));
        Assert.True(ReleaseFiles.Compare("0.10.0", "0.9.9") > 0);
    }

    [Fact]
    public void The_props_version_is_read_and_set()
    {
        var props = "<Project><PropertyGroup>\r\n    <Version>0.111.0</Version>\r\n  </PropertyGroup></Project>";
        Assert.Equal("0.111.0", ReleaseFiles.HelmVersion(props));
        Assert.Contains("<Version>0.112.0</Version>\r\n", ReleaseFiles.SetHelmVersion(props, "0.112.0"));
    }

    [Fact]
    public void Unreleased_bullets_are_read_and_the_section_gets_its_version()
    {
        var log = "# Changelog\n\n## [Unreleased]\n\n### Added\n- One thing\n  wrapped.\n- Two.\n\n## [0.111.0] - 2026-12-10\n\n- Old.\n";
        Assert.Equal(["One thing wrapped.", "Two."], ReleaseFiles.Unreleased(log));
        var closed = ReleaseFiles.CloseUnreleased(log, "0.112.0", new DateOnly(2026, 12, 11))!;
        Assert.Contains("## [0.112.0] - 2026-12-11\n\n### Added", closed);
        Assert.Empty(ReleaseFiles.Unreleased(closed));
        Assert.Null(ReleaseFiles.CloseUnreleased(closed, "0.113.0", new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public void Tool_json_keeps_its_fields_and_order()
    {
        var json = "{\r\n  \"id\": \"flow\",\r\n  \"version\": \"0.1.0\",\r\n  \"channel\": \"stable\",\r\n  \"windows\": \"a.csproj\"\r\n}\r\n";
        var preview = ReleaseFiles.SetToolVersion(json, "0.2.0", stable: false);
        Assert.Equal("{\r\n  \"id\": \"flow\",\r\n  \"version\": \"0.2.0\",\r\n  \"windows\": \"a.csproj\"\r\n}\r\n", preview);
        Assert.Contains("\"version\": \"0.2.0\",\r\n  \"channel\": \"stable\"", ReleaseFiles.SetToolVersion(json, "0.2.0", stable: true));
    }
}

public class ReleasePlannerTests
{
    private static RepoSnapshot Repo(IReadOnlyList<string>? unreleased = null, params ToolSourceInfo[] tools) =>
        new("C:/r", "o/helm", "main", "abc", true, "abc", "abc", "0.111.0", "v0.111.0", unreleased ?? [], tools);

    [Fact]
    public void Offers_helm_new_tool_versions_and_previews_to_promote()
    {
        var repo = Repo(["Deploy. More words."],
            new ToolSourceInfo("flow", "Flow", "0.1.0", true, null, ["feat(flow): waterfall"]),
            new ToolSourceInfo("review", "Review", "0.1.1", true, "tool/review/v0.1.1", ["fix(review): sync"]),
            new ToolSourceInfo("quiet", "Quiet", "0.3.0", true, "tool/quiet/v0.3.0", []),
            new ToolSourceInfo("phone", "Phone", "0.1.0", false, null, ["x"]));
        var list = ReleasePlanner.Candidates(repo, [new PublishedTool("keyboard", "0.1.2", "0.1.4"), new PublishedTool("review", "0.1.1", "0.1.1")]);
        Assert.Collection(list,
            c => Assert.Equal(("helm", "0.112.0", "Deploy"), (c.Key, c.To, c.Changes[0])),
            c => Assert.Equal(("flow", (string?)null, "0.1.0", "waterfall"), (c.Key, c.From, c.To, c.Changes[0])),
            c => Assert.Equal(("review", "0.1.1", "0.1.2"), (c.Key, c.From!, c.To)),
            c => Assert.Equal(("keyboard:stable", ItemKind.Promote), (c.Key, c.Kind)));
    }

    [Fact]
    public void A_dirty_tree_another_branch_or_a_stale_main_blocks()
    {
        var dirty = Repo() with { Clean = false };
        Assert.Contains(ReleasePlanner.Checks(dirty, "o/helm", CiState.Green, true, false), c => c.Name == "On main" && !c.Ok && c.Blocking);
        var behind = Repo() with { OriginMain = "def" };
        Assert.Contains(ReleasePlanner.Checks(behind, "o/helm", CiState.Green, true, false), c => c.Name == "Up to date" && !c.Ok);
        var other = Repo() with { Origin = "x/fork" };
        Assert.Contains(ReleasePlanner.Checks(other, "o/helm", CiState.Green, true, false), c => c.Name == "Repository" && !c.Ok);
        Assert.Contains(ReleasePlanner.Checks(Repo(), "o/helm", CiState.Red, true, false), c => c.Name == "CI green" && c.Blocking && !c.Ok);
        Assert.Contains(ReleasePlanner.Checks(Repo(), "o/helm", CiState.Green, false, false), c => c.Name == "Token" && !c.Ok);
        Assert.All(ReleasePlanner.Checks(Repo(["x"]), "o/helm", CiState.Green, true, true), c => Assert.True(c.Ok));
    }

    [Fact]
    public void A_red_CI_says_which_tests_failed()
    {
        var ci = ReleasePlanner.Checks(Repo(), "o/helm", CiState.Red, true, false, ["A.B.Test_one: boom", "build: bước \"Test\" hỏng"])
            .Single(c => c.Name == "CI green");
        Assert.False(ci.Ok);
        Assert.Contains("• A.B.Test_one: boom", ci.Detail);
        Assert.Contains("• build: bước \"Test\" hỏng", ci.Detail);
    }

    [Fact]
    public void Only_the_failure_annotations_of_a_job_count_and_not_githubs_exit_code_line()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("""
            [
              { "annotation_level": "warning", "message": "Node.js 20 is deprecated." },
              { "annotation_level": "failure", "message": "Helm.Ui.Tests.WalletViewTests.X: The calling thread cannot access this object\n   at ..." },
              { "annotation_level": "failure", "message": "Process completed with exit code 1." }
            ]
            """);
        Assert.Equal(["Helm.Ui.Tests.WalletViewTests.X: The calling thread cannot access this object"], PublicGitHub.FailureNotes(doc.RootElement));
    }

    [Fact]
    public void Github_urls_are_read()
    {
        Assert.Equal("huyhung1404/helm", RepoReader.GitHubRepository("https://github.com/huyhung1404/helm.git"));
        Assert.Equal("huyhung1404/helm", RepoReader.GitHubRepository("git@github.com:huyhung1404/helm.git"));
        Assert.Null(RepoReader.GitHubRepository("C:/tmp/origin.git"));
    }
}

public class ItemTrackerTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private static StepView Step(string name, string status, int startMin, int? endMin = null) =>
        new("build", name, status, status == "completed" ? "success" : null, T.AddMinutes(startMin), endMin is { } e ? T.AddMinutes(e) : null);

    [Fact]
    public void Learned_times_give_time_left_and_spot_a_slow_step()
    {
        var times = new StepTimes();
        times.Learn("release.yml", [Step("Checkout", "completed", 0, 1), Step("Build", "completed", 1, 5), Step("Pack", "completed", 5, 7)]);
        var run = new RunView(1, "in_progress", null, "u");

        var onTime = ItemTracker.Describe("helm", "Helm", ItemKind.Helm, "release.yml", ItemPhase.Approved, run,
            [Step("Checkout", "completed", 10, 11), Step("Build", "in_progress", 11), Step("Pack", "queued", 0)], times, T.AddMinutes(13), null);
        Assert.Equal(ItemStage.Building, onTime.Stage);
        Assert.Equal("Build · 2/3", onTime.StepLine);
        Assert.Equal(TimeSpan.FromMinutes(4), onTime.Remaining); // 2 min left of Build + 2 of Pack
        Assert.False(onTime.Stalled);

        var slow = ItemTracker.Describe("helm", "Helm", ItemKind.Helm, "release.yml", ItemPhase.Approved, run,
            [Step("Checkout", "completed", 10, 11), Step("Build", "in_progress", 11), Step("Pack", "queued", 0)], times, T.AddMinutes(21), null);
        Assert.True(slow.Stalled);
    }

    [Fact]
    public void Phases_map_to_stages()
    {
        var times = new StepTimes();
        Assert.Equal(ItemStage.Waiting, ItemTracker.Describe("f", "Flow", ItemKind.Tool, "tool-release.yml", ItemPhase.HeldForHelm, null, [], times, T, null).Stage);
        Assert.Equal(ItemStage.NeedsLook, ItemTracker.Describe("f", "Flow", ItemKind.Tool, "tool-release.yml", ItemPhase.Refused, null, [], times, T, "x").Stage);
        Assert.Equal(ItemStage.Publishing, ItemTracker.Describe("f", "Flow", ItemKind.Tool, "tool-release.yml", ItemPhase.Approved,
            new RunView(1, "in_progress", null, "u"), [], times, T, null).Stage);
        var done = ItemTracker.Describe("f", "Flow", ItemKind.Tool, "tool-release.yml", ItemPhase.Done, null, [], times, T, null);
        Assert.Equal(1, done.Fraction);
    }

    [Fact]
    public void Step_times_survive_json()
    {
        var times = new StepTimes();
        times.Learn("w", [Step("A", "completed", 0, 3)]);
        var back = StepTimes.FromJson(times.ToJson());
        Assert.Equal(TimeSpan.FromMinutes(3), back.Usual("w", Step("A", "in_progress", 0)));
        Assert.Equal(1, back.StepCount("w"));
    }
}

public class RepoReaderTests
{
    [Fact]
    public async Task Reads_the_repository_these_tests_are_built_from()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "tools", "Deploy", "tool.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var repo = await new RepoReader(new ProcessGit(dir!.FullName)).ReadAsync(fetch: false, TestContext.Current.CancellationToken);
        Assert.Null(repo.Problem);
        Assert.NotNull(repo.HelmVersion);
        Assert.Contains(repo.Tools, t => t.Id == "deploy" && t.Windows);
        Assert.Contains(repo.Tools, t => t.Id == "flow");
        Assert.Equal(40, repo.Head.Length);
    }
}
