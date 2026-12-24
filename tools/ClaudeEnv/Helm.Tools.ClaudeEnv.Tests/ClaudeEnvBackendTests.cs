using System.Text.Json;
using Helm.Sdk.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Helm.Tools.ClaudeEnv.Tests;

/// <summary>The engine on a made-up user folder: never the real ~/.claude.</summary>
public sealed class ClaudeEnvBackendTests : IDisposable
{
    private static readonly EnvProfile One = EnvProfile.Proxy("one", "One", "http://one.test", "token-one");
    private static readonly EnvProfile Two = EnvProfile.Proxy("two", "Two", "http://two.test", "token-two", 2);

    private readonly string _root = Directory.CreateTempSubdirectory("helm-claude-env").FullName;
    private readonly string _home;
    private readonly string _project;
    private readonly FakeApps _apps = new();
    private readonly FakeSettings _settings = new();
    private readonly ProfileStore _store;
    private readonly ClaudeEnvBackend _backend;

    public ClaudeEnvBackendTests()
    {
        _home = Directory.CreateDirectory(Path.Combine(_root, "home")).FullName;
        _project = Directory.CreateDirectory(Path.Combine(_root, "game")).FullName;
        Directory.CreateDirectory(Path.Combine(_home, ".claude", "sessions"));
        _store = new(_settings);
        _store.Save(One);
        _store.Save(Two);
        _store.Update(s => s.Added.Add(_project));
        _backend = new(_store, _apps, _home, NullLogger.Instance) { Settle = TimeSpan.Zero };
    }

    public void Dispose()
    {
        // Git makes its objects read-only.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    private IReadOnlyDictionary<string, string> ProjectEnv => ClaudeSettingsFile.ForProject(_project).ReadEnv();
    private IReadOnlyDictionary<string, string> PcEnv => new ClaudeSettingsFile(Path.Combine(_home, ".claude", "settings.json")).ReadEnv();

    private Task<string> Switch(string? folder, string? profile, RestartMode restart = RestartMode.None) => _backend.SwitchAsync(folder, profile, restart, _ => { }, default);

    private void Run(int pid, string folder) =>
        File.WriteAllText(Path.Combine(_home, ".claude", "sessions", pid + ".json"), JsonSerializer.Serialize(new { pid, cwd = folder, entrypoint = "claude-vscode", procStart = "1" }));

    [Fact]
    public async Task A_project_gets_its_own_proxy_and_the_PC_keeps_its()
    {
        await Switch(null, "one");
        await Switch(_project, "two");
        Assert.Equal("http://one.test", PcEnv[EnvPlan.BaseUrl]);
        Assert.Equal("token-two", ProjectEnv[EnvPlan.AuthToken]);
        Assert.Equal("one", _backend.State.PcProfileId);
        Assert.Equal("two", Assert.Single(_backend.State.Projects).ProfileId);
    }

    [Fact]
    public async Task Following_the_PC_with_nothing_running_leaves_nothing_behind()
    {
        await Switch(_project, "two");
        await Switch(_project, null);
        Assert.Empty(ProjectEnv);
        Assert.Null(_backend.State.Projects[0].ProfileId);
    }

    [Fact]
    public async Task Following_the_PC_with_a_session_running_keeps_the_values_until_it_ends()
    {
        await Switch(null, "one");
        await Switch(_project, "two");
        Run(41, _project);
        await Switch(_project, null);
        // The session would keep "two" if the variables went away now.
        Assert.Equal("http://one.test", ProjectEnv[EnvPlan.BaseUrl]);
        Assert.Null(_backend.State.Projects[0].ProfileId);

        // The PC changes meanwhile: the project follows.
        await Switch(null, "account");
        Assert.Equal("", ProjectEnv[EnvPlan.BaseUrl]);
        await _backend.RefreshAsync();
        Assert.Equal("", ProjectEnv[EnvPlan.BaseUrl]);

        _apps.Gone.Add(41);
        await _backend.RefreshAsync();
        Assert.Empty(ProjectEnv);
        Assert.Empty(_settings.Current.Leaving);
    }

    [Fact]
    public async Task Restarting_sessions_stops_only_those_of_the_project()
    {
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        var inside = Directory.CreateDirectory(Path.Combine(_project, "sub")).FullName;
        Run(1, _project);
        Run(2, other);
        Run(3, inside);
        await Switch(_project, "one", RestartMode.Sessions);
        Assert.Equal([1], _apps.Stopped);
        await Switch(_project, "two");
        Assert.Equal([1], _apps.Stopped);
    }

    [Fact]
    public async Task Restarting_VS_Code_reopens_only_windows_with_the_project()
    {
        _apps.Windows.Add(new(10, "code.exe", new(@"C:\x\a.code-workspace", [_project, @"C:\else"])));
        _apps.Windows.Add(new(11, "code.exe", new(@"C:\else", [@"C:\else"])));
        await Switch(_project, "one", RestartMode.VsCode);
        Assert.Equal([10], _apps.Reopened);
        Assert.True(_backend.State.Projects[0].VsCodeOpen);

        _apps.Windows.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Switch(_project, "two", RestartMode.VsCode));
        // The switch itself is made, and shown.
        Assert.Equal("two", _backend.State.Projects[0].ProfileId);
    }

    [Fact]
    public async Task A_proxy_set_by_hand_becomes_a_profile()
    {
        File.WriteAllText(Path.Combine(_home, ".claude", "settings.json"), """{"model":"x","env":{"ANTHROPIC_BASE_URL":"http://hand.test:9","ANTHROPIC_AUTH_TOKEN":"t"}}""");
        // Also when the switch is the first thing that happens.
        await Switch(null, "one");
        var hand = Assert.Single(_backend.State.Profiles, p => p.Name == "hand.test");
        await Switch(null, hand.Id);
        Assert.Equal("t", PcEnv[EnvPlan.AuthToken]);
        await _backend.RefreshAsync();
        Assert.Equal(4, _backend.State.Profiles.Count);
        Assert.Contains("\"model\"", File.ReadAllText(Path.Combine(_home, ".claude", "settings.json")));
    }

    [Fact]
    public async Task Editing_and_deleting_a_profile_reach_the_files_that_use_it()
    {
        await Switch(null, "one");
        await Switch(_project, "one");
        Assert.Null(await _backend.SaveProfileAsync(EnvProfile.Proxy("one", "One", "http://one.test", "new")));
        Assert.Equal("new", PcEnv[EnvPlan.AuthToken]);
        Assert.Equal("new", ProjectEnv[EnvPlan.AuthToken]);
        Assert.Null(await _backend.DeleteProfileAsync("one"));
        Assert.Equal("", PcEnv[EnvPlan.AuthToken]);
        Assert.Empty(ProjectEnv);
        Assert.Equal(["account", "two"], _backend.State.Profiles.Select(p => p.Id));
    }

    [Fact]
    public void Tokens_are_not_readable_in_the_settings()
    {
        var json = JsonSerializer.Serialize(_settings.Current);
        Assert.DoesNotContain("token-one", json);
        Assert.DoesNotContain("one.test", json);
        Assert.Equal("token-one", _store.Profiles().Single(p => p.Id == "one").Variables[EnvPlan.AuthToken]);
    }

    [Fact]
    public async Task Git_never_takes_the_token()
    {
        Git("init -q");
        await Switch(_project, "one");
        Git("add -A");
        Assert.Equal("", Git("ls-files"));
        await Switch(_project, "two");
        Assert.Single(File.ReadAllLines(Path.Combine(_project, ".git", "info", "exclude")), l => l.StartsWith("**/", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_project, ".claude", "settings.local.json.bak")));
        Assert.Equal("", Git("status --porcelain"));
    }

    [Fact]
    public async Task A_file_git_tracks_is_hidden_from_it_and_comes_back_as_it_was()
    {
        Git("init -q");
        Directory.CreateDirectory(Path.Combine(_project, ".claude"));
        var file = Path.Combine(_project, ".claude", "settings.local.json");
        const string ours = "{ \"permissions\": {\"allow\": [\"a\"]} }\n";
        File.WriteAllText(file, ours);
        Git("add -f .claude/settings.local.json");
        Commit();

        await Switch(_project, "one");
        Assert.Contains("token-one", File.ReadAllText(file));
        Assert.Contains("permissions", File.ReadAllText(file));
        Assert.Equal("", Git("status --porcelain"));
        Git("add -A");
        Commit();
        Assert.DoesNotContain("token-one", Git("show HEAD:.claude/settings.local.json"));

        await Switch(_project, null);
        Assert.Equal(ours, File.ReadAllText(file).ReplaceLineEndings("\n"));
        Assert.Equal("", Git("status --porcelain"));
        Assert.StartsWith("H ", Git("ls-files -v .claude/settings.local.json"));
    }

    /// <summary>game (a repository) with two branches checked out: one beside it, one somewhere else.</summary>
    private (string Beside, string Away) Fork()
    {
        Git("init -q");
        Commit();
        var (beside, away) = (Path.Combine(_root, "game-fix"), Path.Combine(_root, "tmp", "gfeat"));
        Git($"worktree add -q \"{beside}\"");
        Git($"worktree add -q \"{away}\"");
        return (beside, away);
    }

    private void Commit() => Git("-c user.name=t -c user.email=t@t.test commit -q --allow-empty -m x");

    private static string? UrlOf(string folder) => ClaudeSettingsFile.ForProject(folder).ReadEnv().GetValueOrDefault(EnvPlan.BaseUrl);

    [Fact]
    public async Task A_repository_changes_with_its_worktrees_wherever_they_are()
    {
        var (beside, away) = Fork();
        Run(1, away);
        Run(2, _root);
        await Switch(_project, "one", RestartMode.Sessions);
        Assert.All([_project, beside, away], f => Assert.Equal("http://one.test", UrlOf(f)));
        Assert.All([_project, beside, away], f => Assert.Equal("", Git("status --porcelain", f)));
        Assert.Equal([1], _apps.Stopped);
        var group = Assert.Single(_backend.State.Projects);
        Assert.Equal(3, group.Members.Count);
        Assert.Equal(0, group.Different);
    }

    [Fact]
    public async Task One_folder_of_a_group_can_differ_and_new_branches_join()
    {
        var (beside, away) = Fork();
        await Switch(_project, "one");
        await _backend.SwitchAsync(beside, "two", RestartMode.None, _ => { }, TestContext.Current.CancellationToken, onlyThis: true);
        Assert.Equal(1, _backend.State.Projects[0].Different);

        var later = Path.Combine(_root, "later");
        Git($"worktree add -q \"{later}\"");
        await _backend.RefreshAsync();
        Assert.Equal("http://one.test", UrlOf(later));
        Assert.Equal("http://two.test", UrlOf(beside));
        // The repository alone, not its group.
        await _backend.SwitchAsync(_project, "two", RestartMode.None, _ => { }, TestContext.Current.CancellationToken, onlyThis: true);
        Assert.Equal("http://one.test", UrlOf(away));

        await Switch(_project, null);
        Assert.All([_project, beside, away, later], f => Assert.Null(UrlOf(f)));
    }

    [Fact]
    public async Task A_made_group_switches_all_its_projects_with_their_branches()
    {
        var (beside, away) = Fork();
        var tool = Directory.CreateDirectory(Path.Combine(_root, "tool")).FullName;
        var alone = Directory.CreateDirectory(Path.Combine(_root, "alone")).FullName;
        _store.Update(s => s.Added.AddRange([tool, alone]));
        await Switch(tool, "two");
        await _backend.SaveGroupAsync(null, "Mine", [_project, tool]);
        var group = _backend.State.Projects[0];
        Assert.True(group.IsMade);
        Assert.Equal(["Mine", "alone"], _backend.State.Projects.Select(p => p.Name));
        // Making it changed nothing.
        Assert.Equal("http://two.test", UrlOf(tool));
        Assert.Null(UrlOf(_project));

        Run(1, away);
        Run(2, alone);
        await Switch(group.Folder, "one", RestartMode.Sessions);
        Assert.All([_project, beside, away, tool], f => Assert.Equal("http://one.test", UrlOf(f)));
        Assert.Null(UrlOf(alone));
        Assert.Equal([1], _apps.Stopped);
        Assert.Equal(("one", 0), (_backend.State.Projects[0].ProfileId, _backend.State.Projects[0].Different));

        // One project of it, with its branches.
        await Switch(_project, "two");
        Assert.All([_project, beside, away], f => Assert.Equal("http://two.test", UrlOf(f)));
        Assert.Equal("http://one.test", UrlOf(tool));
        await Switch(group.Folder, "one");

        // A project put in later keeps its profile; a branch checked out later joins.
        await _backend.SaveGroupAsync(group.Folder, "Mine", [_project, tool, alone]);
        await _backend.RefreshAsync();
        Assert.Null(UrlOf(alone));
        Assert.Equal(1, Assert.Single(_backend.State.Projects).Different);
        var later = Path.Combine(_root, "later");
        Git($"worktree add -q \"{later}\"");
        await _backend.RefreshAsync();
        Assert.Equal("http://one.test", UrlOf(later));

        // In one group at most; an empty one goes; ungrouping changes no file.
        await _backend.SaveGroupAsync(null, "Other", [_project, tool, alone]);
        Assert.Equal("Other", Assert.Single(_backend.State.Projects).Name);
        await _backend.DeleteGroupAsync(_backend.State.Projects[0].Folder);
        Assert.Equal(3, _backend.State.Projects.Count);
        Assert.Equal("http://one.test", UrlOf(tool));
        Assert.DoesNotContain(_settings.Current.Groups.Keys, k => k.StartsWith("group:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_folder_of_forks_is_one_group_and_a_folder_of_everything_is_not()
    {
        var (beside, away) = Fork();
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        Git("init -q", other);
        // game, game-fix, other: a third of them is a worktree.
        Assert.Equal([_root, _project, other], ProjectGroup.Of([_root, _project, other], []).Select(g => g.Folder));
        // Added by hand: its owner means what is in it.
        var added = Assert.Single(ProjectGroup.Of([_root, _project, other], [_root]));
        Assert.Equal([_root, _project, beside, away, other], added.Members.Order(Comparer<string>.Create((a, b) => Array.IndexOf([_root, _project, beside, away, other], a) - Array.IndexOf([_root, _project, beside, away, other], b))));

        Git($"worktree add -q \"{Path.Combine(_root, "game-two")}\"");
        // Half of them now: a folder of forks.
        Assert.Equal(6, Assert.Single(ProjectGroup.Of([_project, _root, other], [])).Members.Count);
    }

    [Fact]
    public async Task The_sheet_switches_the_group_or_one_folder_of_it()
    {
        var demo = new DemoClaudeEnvBackend();
        var page = new ClaudeEnvViewModel(demo);
        var row = page.Projects[0];
        Assert.Equal("5 thư mục · 1 khác", row.FoldersText);
        var sheet = new SwitchModel(demo, row);
        Assert.True(sheet.IsGroup);
        Assert.Equal(6, sheet.Scopes.Count);
        // One folder differs, so the group's own profile is still something to apply to all.
        Assert.StartsWith("Bay tới", sheet.ActionText);
        sheet.Scope = sheet.Scopes.Single(s => s.Member?.Name == "wt-autoplay");
        Assert.Equal("test", sheet.Chosen.Id);
        Assert.Equal("Áp dụng lại", sheet.ActionText);
        sheet.Chosen = sheet.Choices.Single(c => c.Id == "home");
        await sheet.RunAsync();
        Assert.Equal("home", demo.State.Projects[0].Members[^1].ProfileId);
        Assert.Equal("work", demo.State.Projects[0].Members[1].ProfileId);

        sheet = new SwitchModel(demo, page.Projects[0], "home");
        await sheet.RunAsync();
        Assert.All(demo.State.Projects[0].Members, m => Assert.Equal("home", m.ProfileId));
        page.Query = "hotfix";
        Assert.Equal("Racing", Assert.Single(page.Projects).Name);
    }

    [Fact]
    public void Window_titles_name_their_workspace()
    {
        var user = Path.Combine(_root, "User");
        var work = Path.Combine(_root, "helm-rig-alpha.code-workspace");
        File.WriteAllText(work, """{ "folders": [ { "path": "game" }, ], /* loose */ }""");
        void Store(string id, string key, string path)
        {
            Directory.CreateDirectory(Path.Combine(user, "workspaceStorage", id));
            File.WriteAllText(Path.Combine(user, "workspaceStorage", id, "workspace.json"),
                JsonSerializer.Serialize(new Dictionary<string, string> { [key] = "file:///" + path.Replace('\\', '/').Replace(":", "%3A") }));
        }
        Store("a", "workspace", work);
        Store("b", "folder", _project);
        Store("c", "folder", Path.Combine(_root, "missing"));

        var known = VsCodeWorkspaces.Read(user);
        Assert.Equal(2, known.Count);
        Assert.True(VsCodeWorkspaces.Named("● a - b.cs - helm-rig-alpha (Workspace) - Visual Studio Code", known)!.Holds(_project));
        Assert.Equal(ProjectFolders.Normal(_project), VsCodeWorkspaces.Named("game - Visual Studio Code", known)!.Path);
        Assert.Null(VsCodeWorkspaces.Named("endgame - Visual Studio Code", known));
        Assert.Null(VsCodeWorkspaces.Named("Welcome - Visual Studio Code", known));
    }

    private string Git(string arguments, string? folder = null)
    {
        using var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = folder ?? _project, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        })!;
        var text = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
        return text;
    }

    private sealed class FakeApps : IRunningApps
    {
        public List<int> Stopped { get; } = [];
        public List<int> Gone { get; } = [];
        public List<VsCodeWindow> Windows { get; } = [];
        public List<nint> Reopened { get; } = [];

        public bool IsRunning(ClaudeSession session) => !Gone.Contains(session.ProcessId);

        public void Stop(ClaudeSession session)
        {
            Stopped.Add(session.ProcessId);
            Gone.Add(session.ProcessId);
        }

        public IReadOnlyList<VsCodeWindow> VsCodeWindows() => Windows;

        public Task ReopenAsync(VsCodeWindow window, Action<string> step, CancellationToken ct)
        {
            Reopened.Add(window.Handle);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSettings : IToolSettingsStore<ClaudeEnvSettings>
    {
        public ClaudeEnvSettings Current { get; } = new();

        public void Update(Action<ClaudeEnvSettings> change)
        {
            change(Current);
            Changed?.Invoke(this, Current);
        }

        public event EventHandler<ClaudeEnvSettings>? Changed;
    }
}
