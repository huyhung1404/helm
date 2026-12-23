using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Sdk;
using Helm.ToolHost;
using Helm.ToolHost.Dev;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tests.Tools;

/// <summary>Developer mode: the test data fork, the list of tools in developer mode, and reading builds.</summary>
public sealed class ToolDevelopmentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-tool-dev-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _owned = [];

    private static readonly ToolInfo Flow = new("flow", "Flow", "A waterfall of work", ToolGroup.Planning);

    public void Dispose()
    {
        foreach (var owned in Enumerable.Reverse(_owned)) owned.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private T Own<T>(T value) where T : IDisposable
    {
        _owned.Add(value);
        return value;
    }

    private SyncEngine RealEngine()
    {
        var db = Own(new SyncDatabase(Path.Combine(_dir, "real", "replica.db"), TestKeys.Local));
        return Own(new SyncEngine(db, new NullSyncTransport(), new InMemoryMasterKeyStore(), []));
    }

    private sealed record Note(string Text);

    private static SyncedCollectionOptions<Note> Notes(string name = "flow.notes") => new() { Name = name };

    [Fact]
    public void A_fork_copies_only_the_tools_live_records()
    {
        var real = RealEngine();
        var notes = Own(new SyncedCollection<Note>(real, Notes()));
        notes.Upsert("a", new Note("kept"));
        notes.Upsert("b", new Note("deleted"));
        notes.Delete("b");
        Own(new SyncedCollection<Note>(real, Notes("flowers.notes"))).Upsert("c", new Note("another tool"));

        var fork = Own(SyncFork.Open(Path.Combine(_dir, "fork"), new PlainSecretProtector()));
        Assert.Null(fork.CopiedAt);
        Assert.Equal(1, fork.CopyFrom(real, "flow."));

        var copy = Own(new SyncedCollection<Note>(fork.Engine, Notes()));
        Assert.Equal(["a"], copy.All().Select(i => i.Id));
        Assert.Equal("kept", copy.Get("a")!.Text);
        Assert.Empty(Own(new SyncedCollection<Note>(fork.Engine, Notes("flowers.notes"))).All());
        Assert.NotNull(fork.CopiedAt);
    }

    [Fact]
    public void Writing_the_fork_never_changes_the_real_data_and_never_syncs()
    {
        var real = RealEngine();
        var notes = Own(new SyncedCollection<Note>(real, Notes()));
        notes.Upsert("a", new Note("real"));
        var fork = Own(SyncFork.Open(Path.Combine(_dir, "fork"), new PlainSecretProtector()));
        fork.CopyFrom(real, "flow.");

        var copy = Own(new SyncedCollection<Note>(fork.Engine, Notes()));
        copy.Upsert("a", new Note("changed in developer mode"));
        copy.Add(new Note("new in developer mode"));
        copy.Delete("a");

        Assert.Equal("real", notes.Get("a")!.Text);
        Assert.Single(notes.All());
        Assert.Equal(SyncState.NotConfigured, fork.Engine.Status.State);
    }

    [Fact]
    public void Copying_again_throws_the_forks_changes_away()
    {
        var real = RealEngine();
        var notes = Own(new SyncedCollection<Note>(real, Notes()));
        notes.Upsert("a", new Note("one"));
        var fork = Own(SyncFork.Open(Path.Combine(_dir, "fork"), new PlainSecretProtector()));
        fork.CopyFrom(real, "flow.");
        var copy = Own(new SyncedCollection<Note>(fork.Engine, Notes()));
        copy.Upsert("x", new Note("test only"));
        copy.Delete("a");
        notes.Upsert("b", new Note("two"));

        Assert.Equal(2, fork.CopyFrom(real, "flow."));

        Assert.Equal(["a", "b"], copy.All().Select(i => i.Id).Order());
    }

    [Fact]
    public void A_fork_keeps_its_data_between_runs()
    {
        var real = RealEngine();
        Own(new SyncedCollection<Note>(real, Notes())).Upsert("a", new Note("one"));
        var directory = Path.Combine(_dir, "fork");
        using (var fork = SyncFork.Open(directory, new PlainSecretProtector()))
        {
            fork.CopyFrom(real, "flow.");
            using var copy = new SyncedCollection<Note>(fork.Engine, Notes());
            copy.Upsert("t", new Note("test"));
        }

        var again = Own(SyncFork.Open(directory, new PlainSecretProtector()));
        Assert.NotNull(again.CopiedAt);
        Assert.Equal(["a", "t"], Own(new SyncedCollection<Note>(again.Engine, Notes())).All().Select(i => i.Id).Order());
    }

    [Fact]
    public void Tool_forks_copy_the_device_settings_and_fill_once()
    {
        var paths = new HelmPaths(Path.Combine(_dir, "data"));
        var real = RealEngine();
        var notes = Own(new SyncedCollection<Note>(real, Notes()));
        notes.Upsert("a", new Note("one"));
        Directory.CreateDirectory(paths.ModuleDataDirectory("flow"));
        File.WriteAllText(Path.Combine(paths.ModuleDataDirectory("flow"), "view.json"), "{\"zoom\":2}");
        var forks = Own(new ToolForks(paths, real, new PlainSecretProtector(), NullLoggerFactory.Instance));

        var fork = forks.Get(Flow);
        Assert.Equal("{\"zoom\":2}", File.ReadAllText(Path.Combine(forks.SettingsDirectory("flow"), "view.json")));
        notes.Upsert("b", new Note("after"));
        Assert.Same(fork, forks.Get(Flow));
        Assert.Single(Own(new SyncedCollection<Note>(fork.Engine, Notes())).All());

        string? refreshed = null;
        forks.Refreshed += (_, id) => refreshed = id;
        Assert.Equal(2, forks.Refresh(Flow));
        Assert.Equal("flow", refreshed);
    }

    [Fact]
    public void Deleting_a_fork_removes_its_folder()
    {
        var paths = new HelmPaths(Path.Combine(_dir, "data"));
        var forks = Own(new ToolForks(paths, RealEngine(), new PlainSecretProtector(), NullLoggerFactory.Instance));
        forks.Get(Flow);
        Assert.True(Directory.Exists(forks.Directory("flow")));

        forks.Delete("flow");

        Assert.False(Directory.Exists(forks.Directory("flow")));
    }

    [Fact]
    public void The_registry_remembers_tools_and_forgets_left_ones_after_a_week()
    {
        var registry = new ToolDevRegistry(Path.Combine(_dir, "dev"));
        var now = DateTimeOffset.Parse("2026-12-08T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        registry.Add(new ToolDevEntry("flow", "C:/src/Flow", "C:/src/Flow/Flow.csproj", now));
        registry.Add(new ToolDevEntry("hello", "C:/src/Hello", "C:/src/Hello/Hello.csproj", now));

        var again = new ToolDevRegistry(Path.Combine(_dir, "dev"));
        Assert.Equal(["flow", "hello"], again.Tools.Select(t => t.Id));
        Assert.Equal("C:/src/Flow/Flow.csproj", again.Find("flow")!.Project);

        again.Remove("flow", now);
        Assert.Equal(["hello"], again.Tools.Select(t => t.Id));
        Assert.Empty(again.Expired(now.AddDays(6)));
        Assert.Equal(["flow"], again.Expired(now.AddDays(8)));
        Assert.Empty(again.Expired(now.AddDays(9)));
    }

    [Fact]
    public void The_registry_remembers_a_tool_that_runs_on_its_real_data()
    {
        var registry = new ToolDevRegistry(Path.Combine(_dir, "real"));
        registry.Add(new ToolDevEntry("novel", @"C:\src\tools\NovelReader", @"C:\src\tools\NovelReader\n.csproj", DateTimeOffset.UnixEpoch, RealData: true));
        registry.Add(new ToolDevEntry("flow", @"C:\src\tools\Flow", @"C:\src\tools\Flow\f.csproj", DateTimeOffset.UnixEpoch));

        var again = new ToolDevRegistry(Path.Combine(_dir, "real"));
        Assert.True(again.Tools.Single(t => t.Id == "novel").RealData);
        Assert.False(again.Tools.Single(t => t.Id == "flow").RealData);
    }

    [Fact]
    public void Turning_on_again_cancels_the_pending_deletion()
    {
        var registry = new ToolDevRegistry(Path.Combine(_dir, "dev"));
        var now = DateTimeOffset.UnixEpoch;
        registry.Add(new ToolDevEntry("flow", "s", "p", now));
        registry.Remove("flow", now);
        registry.Add(new ToolDevEntry("flow", "s", "p", now));

        Assert.Empty(registry.Expired(now.AddDays(30)));
        Assert.NotNull(registry.Find("flow"));
    }

    [Fact]
    public void Finds_the_project_at_the_top_or_the_windows_one_below()
    {
        var single = Directory.CreateDirectory(Path.Combine(_dir, "Hello")).FullName;
        File.WriteAllText(Path.Combine(single, "Hello.csproj"), "<Project/>");
        Assert.Equal(Path.Combine(single, "Hello.csproj"), ToolBuilder.FindProject(single, out _));

        var tool = Directory.CreateDirectory(Path.Combine(_dir, "Flow")).FullName;
        foreach (var part in new[] { "Flow.Core", "Flow.UI", "Flow.Windows", "Flow.Android" })
        {
            Directory.CreateDirectory(Path.Combine(tool, part));
            File.WriteAllText(Path.Combine(tool, part, part + ".csproj"), "<Project/>");
        }
        Assert.Equal(Path.Combine(tool, "Flow.Windows", "Flow.Windows.csproj"), ToolBuilder.FindProject(tool, out _));

        var packaged = Directory.CreateDirectory(Path.Combine(_dir, "Notebook")).FullName;
        foreach (var part in new[] { "Notebook.Core", "Notebook" })
        {
            Directory.CreateDirectory(Path.Combine(packaged, part));
            File.WriteAllText(Path.Combine(packaged, part, part + ".csproj"), "<Project/>");
        }
        File.WriteAllText(Path.Combine(packaged, "tool.json"), """{ "id": "notebook", "version": "0.1.0", "windows": "Notebook/Notebook.csproj" }""");
        Assert.Equal(Path.Combine(packaged, "Notebook", "Notebook.csproj"), ToolBuilder.FindProject(packaged, out _));
        File.WriteAllText(Path.Combine(packaged, "tool.json"), """{ "id": "notebook", "version": "0.1.0", "windows": "Gone/Gone.csproj" }""");
        Assert.Null(ToolBuilder.FindProject(packaged, out var missing));
        Assert.Contains("not there", missing);

        var empty = Directory.CreateDirectory(Path.Combine(_dir, "Empty")).FullName;
        Assert.Null(ToolBuilder.FindProject(empty, out var problem));
        Assert.Contains("No project", problem);
    }

    [Fact]
    public void Reads_the_assembly_name_of_a_project()
    {
        var project = Path.Combine(Directory.CreateDirectory(_dir).FullName, "Flow.Windows.csproj");
        File.WriteAllText(project, "<Project><PropertyGroup><AssemblyName>Helm.Tools.Flow</AssemblyName></PropertyGroup></Project>");
        Assert.Equal("Helm.Tools.Flow", ToolBuilder.AssemblyNameOf(project));
        File.WriteAllText(project, "<Project/>");
        Assert.Equal("Flow.Windows", ToolBuilder.AssemblyNameOf(project));
    }

    [Theory]
    [InlineData("C:/src/Flow/FlowView.axaml", true)]
    [InlineData("C:/src/Flow/Model.cs", true)]
    [InlineData("C:/src/Flow/Flow.csproj", true)]
    [InlineData("C:/src/Flow/obj/Debug/Flow.AssemblyInfo.cs", false)]
    [InlineData("C:/src/Flow/bin/Debug/Flow.dll", false)]
    [InlineData("C:/src/Flow/notes.md", false)]
    public void Only_source_changes_start_a_build(string path, bool source) => Assert.Equal(source, ToolBuilder.IsSource(path));

    [Fact]
    public void Build_errors_are_short_and_distinct()
    {
        string[] output =
        [
            @"C:\src\Flow\FlowView.axaml.cs(12,5): error CS1002: ; expected [C:\src\Flow\Flow.csproj]",
            @"C:\src\Flow\FlowView.axaml.cs(12,5): error CS1002: ; expected [C:\src\Flow\Flow.csproj]",
            @"C:\src\Flow\FlowView.axaml(3,1): error AVLN2000: Unable to resolve type Foo [C:\src\Flow\Flow.csproj]",
            "  Determining projects to restore...",
        ];

        var errors = ToolBuilder.Errors(output, 1, "Flow.dll");

        Assert.Equal(["FlowView.axaml.cs(12,5): error CS1002: ; expected", "FlowView.axaml(3,1): error AVLN2000: Unable to resolve type Foo"], errors);
    }

    [Fact]
    public void A_failed_build_without_error_lines_shows_its_last_lines()
    {
        var errors = ToolBuilder.Errors(["one", "two"], 1, "Flow.dll");
        Assert.Equal(["one", "two"], errors);
        Assert.Contains("Flow.dll", Assert.Single(ToolBuilder.Errors([], 0, "Flow.dll")));
    }
}
