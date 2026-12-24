using System.Text.Json;
using Helm.Sdk;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// The real thing: Claude Code's settings files on this PC are the truth (what a project uses is read from them, so a change
/// made by hand shows too); the profiles are Helm's. Works off the UI thread, one change at a time.
/// </summary>
/// <param name="home">The user's folder (.claude and .claude.json are in it).</param>
public sealed class ClaudeEnvBackend(ProfileStore store, IRunningApps apps, string home, ILogger log) : IClaudeEnvBackend, IToolBackground
{
    private static readonly TimeSpan WatchEvery = TimeSpan.FromSeconds(4), TidyEvery = TimeSpan.FromMinutes(5), JoinEvery = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long running sessions get to see a changed file: a message sent within about 2 seconds of the change still went
    /// the old way (measured in the VS Code panel, Claude Code 2.1.357).
    /// </summary>
    internal TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(4);

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private int _watchers;
    private volatile ClaudeEnvState _state = new(EnvProfile.AccountId, [EnvProfile.Account], []);

    public event Action? Changed;

    public ClaudeEnvState State => _state;

    private string ClaudeFolder => Path.Combine(home, ".claude");
    private ClaudeSettingsFile PcFile => new(Path.Combine(ClaudeFolder, "settings.json"));

    public Task StartAsync(CancellationToken ct)
    {
        _loop = Task.Run(async () =>
        {
            var (tidied, joined) = (DateTime.MinValue, DateTime.UtcNow);
            while (!_stop.IsCancellationRequested)
            {
                // Looking at windows and processes is for an open page; otherwise only the tidying, now and then.
                var tidy = DateTime.UtcNow - tidied > TidyEvery;
                if (tidy || _watchers > 0)
                {
                    if (tidy) tidied = DateTime.UtcNow;
                    await RefreshAsync().ConfigureAwait(false);
                }
                else if (DateTime.UtcNow - joined > JoinEvery)
                {
                    // A branch checked out a moment ago is likely to be worked in at once.
                    joined = DateTime.UtcNow;
                    await OneAsync(Join).ConfigureAwait(false);
                }
                try
                {
                    await Task.Delay(WatchEvery, _stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }, CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is { } loop) await loop.ConfigureAwait(false);
    }

    public IDisposable Watch()
    {
        Interlocked.Increment(ref _watchers);
        _ = Task.Run(RefreshAsync);
        return new Watcher(this);
    }

    private sealed class Watcher(ClaudeEnvBackend owner) : IDisposable
    {
        private ClaudeEnvBackend? _owner = owner;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _owner, null) is { } o) Interlocked.Decrement(ref o._watchers);
        }
    }

    /// <summary>Reads everything again; <see cref="Changed"/> when something is different.</summary>
    public Task RefreshAsync() => OneAsync(() =>
    {
        var sessions = Sessions();
        Tidy(sessions);
        Join();
        Publish(sessions);
    });

    private async Task OneAsync(Action work)
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            work();
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Env Switch could not read Claude Code's settings");
        }
        finally
        {
            _one.Release();
        }
    }

    public async Task<string> SwitchAsync(string? folder, string? profileId, RestartMode restart, Action<string> step, CancellationToken ct, bool onlyThis = false)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            step("Đang ghi cấu hình…");
            // A proxy set by hand since the last look would be lost under what is written now.
            Adopt(AllFolders());
            var profiles = store.Profiles();
            var profile = profileId is null ? null : profiles.FirstOrDefault(p => p.Id == profileId) ?? throw new InvalidOperationException("Cấu hình này đã bị xoá.");
            string done;
            var folders = folder is null ? [] : onlyThis ? [folder] : MembersOf(folder);
            if (folder is null)
            {
                WritePc(profile ?? EnvProfile.Account, profiles);
                done = "Đã chuyển cả máy.";
            }
            else
            {
                var problems = new List<string>();
                for (var i = 0; i < folders.Count; i++)
                {
                    if (folders.Count > 1) step($"Đang ghi cấu hình {i + 1}/{folders.Count}: {Path.GetFileName(folders[i])}…");
                    try
                    {
                        WriteProject(folders[i], profile, profiles);
                    }
                    catch (Exception e) when (folders.Count > 1 && IsFileProblem(e))
                    {
                        // One folder does not keep the others from changing; it is told at the end.
                        problems.Add($"{Path.GetFileName(folders[i])}: {e.Message}");
                    }
                }
                store.Update(s =>
                {
                    s.Restart[folder] = restart;
                    if (folders.Count > 1) s.Groups[folder] = [.. folders];
                });
                if (problems.Count > 0)
                {
                    Publish(Sessions());
                    throw new InvalidOperationException($"Đã chuyển {folders.Count - problems.Count}/{folders.Count} thư mục. Chưa khởi động lại gì. Còn lỗi:\n" + string.Join("\n", problems));
                }
                done = folders.Count > 1 ? $"Đã chuyển {folders.Count} thư mục." : "Đã chuyển.";
            }
            log.LogInformation("Env Switch: {Target} now uses {Profile}", folder ?? "the PC", profile?.Id ?? "the PC's");

            var running = Sessions().Where(s => folder is null || folders.Any(s.IsIn)).ToList();
            try
            {
                if (running.Count > 0 && (folder is null || restart == RestartMode.None))
                {
                    step($"Đang đợi {running.Count} phiên đang chạy nhận cấu hình mới…");
                    await Task.Delay(Settle, ct).ConfigureAwait(false);
                }
                if (folder is not null) await RestartAsync(folders, restart, running, step, ct).ConfigureAwait(false);
            }
            finally
            {
                // Also when the restart did not work out: the switch itself is made.
                Publish(Sessions());
            }
            return (folder is null ? RestartMode.None : restart) switch
            {
                RestartMode.VsCode => done + " VS Code đã mở lại.",
                RestartMode.Sessions when running.Count > 0 => done + $" Đã dừng {running.Count} phiên. Gửi tin nhắn tiếp để chạy lại.",
                _ when running.Count > 0 => done + " Phiên đang chạy dùng cấu hình mới từ tin nhắn kế tiếp.",
                _ => done,
            };
        }
        finally
        {
            _one.Release();
        }
    }

    private async Task RestartAsync(IReadOnlyList<string> folders, RestartMode restart, List<ClaudeSession> running, Action<string> step, CancellationToken ct)
    {
        if (restart == RestartMode.Sessions && running.Count > 0)
        {
            step($"Đang dừng {running.Count} phiên Claude…");
            foreach (var session in running) apps.Stop(session);
        }
        if (restart != RestartMode.VsCode) return;
        var windows = apps.VsCodeWindows().Where(w => folders.Any(w.Workspace.Holds)).ToList();
        if (windows.Count == 0) throw new InvalidOperationException("Đã chuyển cấu hình, nhưng không thấy cửa sổ VS Code nào của dự án để mở lại.");
        foreach (var window in windows) await apps.ReopenAsync(window, step, ct).ConfigureAwait(false);
    }

    private void WritePc(EnvProfile profile, IReadOnlyList<EnvProfile> profiles)
    {
        var managed = EnvPlan.Managed(profiles);
        PcFile.Apply(EnvPlan.For(profile, managed), managed);
        // Projects on their way back to the PC hold its values for a while: the new ones now.
        foreach (var folder in store.Settings.Leaving.ToList())
            if (Directory.Exists(folder)) Write(folder, profile, managed);
    }

    private void WriteProject(string folder, EnvProfile? profile, IReadOnlyList<EnvProfile> profiles)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException($"Không còn thư mục {folder}.");
        var managed = EnvPlan.Managed(profiles);
        if (profile is not null) Write(folder, profile, managed);
        else if (Sessions().Any(s => s.IsIn(folder))) Write(folder, PcProfile(profiles), managed);
        else
        {
            Clear(folder, managed);
            store.Update(s => s.Leaving.RemoveAll(f => ProjectFolders.Same(f, folder)));
            return;
        }
        store.Update(s =>
        {
            s.Leaving.RemoveAll(f => ProjectFolders.Same(f, folder));
            if (profile is null) s.Leaving.Add(folder);
        });
    }

    private static void Write(string folder, EnvProfile profile, IReadOnlySet<string> managed)
    {
        if (!profile.IsAccount) GitGuard.Protect(folder);
        ClaudeSettingsFile.ForProject(folder).Apply(EnvPlan.For(profile, managed), managed);
    }

    private static void Clear(string folder, IReadOnlySet<string> managed)
    {
        ClaudeSettingsFile.ForProject(folder).Apply(EnvPlan.Nothing, managed);
        GitGuard.Release(folder);
    }

    /// <summary>A folder new in a group that was switched as a whole (a branch checked out since) gets the group's profile.</summary>
    private void Join()
    {
        if (store.Settings.Groups.Count == 0) return;
        var profiles = store.Profiles();
        foreach (var (folder, had) in store.Settings.Groups.ToList())
        {
            var made = store.Settings.Together.Find(g => g.Id == folder);
            if (made is null && !Directory.Exists(folder)) continue;
            var members = MembersOf(folder);
            if (members.Count == had.Count && members.All(m => had.Contains(m, StringComparer.OrdinalIgnoreCase))) continue;
            var profile = made is null ? Uses(folder) : profiles.FirstOrDefault(p => p.Id == MostUsed(made.Projects.Where(Directory.Exists).Select(f => Uses(f)?.Id)));
            EnvProfile? Uses(string f) => IsLeaving(f) ? null : ProjectProfile(f, profiles);
            foreach (var added in members.Where(m => profile is not null && !had.Contains(m, StringComparer.OrdinalIgnoreCase)))
            {
                try
                {
                    WriteProject(added, profile, profiles);
                    log.LogInformation("Env Switch: {Folder} joined {Group}", added, folder);
                }
                catch (Exception e) when (IsFileProblem(e))
                {
                    log.LogWarning("Env Switch could not switch {Folder} with its group: {Message}", added, e.Message);
                }
            }
            store.Update(s => s.Groups[folder] = [.. members]);
        }
    }

    /// <summary>Takes the values out that were only left in for sessions that ran.</summary>
    private void Tidy(IReadOnlyList<ClaudeSession> sessions)
    {
        foreach (var folder in store.Settings.Leaving.Where(f => !sessions.Any(s => s.IsIn(f))).ToList())
        {
            if (Directory.Exists(folder)) Clear(folder, EnvPlan.Managed(store.Profiles()));
            store.Update(s => s.Leaving.Remove(folder));
        }
    }

    public Task<string?> SaveProfileAsync(EnvProfile profile) => ChangeProfilesAsync(profile.Id, () => store.Save(profile), delete: false);

    public Task<string?> DeleteProfileAsync(string id) => ChangeProfilesAsync(id, () => store.Delete(id), delete: true);

    /// <summary>Changes the profiles, then every file that used the one changed. The answer is what went wrong, or null.</summary>
    private async Task<string?> ChangeProfilesAsync(string id, Action change, bool delete) => await Task.Run(async () =>
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            Adopt(AllFolders());
            var before = store.Profiles();
            var pcUsed = PcProfile(before).Id == id;
            var used = AllFolders().Where(f => !IsLeaving(f) && ProjectProfile(f, before)?.Id == id).ToList();
            change();
            var after = store.Profiles();
            var now = after.FirstOrDefault(p => p.Id == id);
            if (pcUsed) WritePc(now ?? EnvProfile.Account, after);
            var problems = new List<string>();
            foreach (var folder in used)
            {
                try
                {
                    WriteProject(folder, delete ? null : now, after);
                }
                catch (Exception e) when (IsFileProblem(e))
                {
                    problems.Add($"{Path.GetFileName(folder)}: {e.Message}");
                }
            }
            Publish(Sessions());
            return problems.Count > 0 ? string.Join("\n", problems) : null;
        }
        catch (Exception e) when (IsFileProblem(e))
        {
            return e.Message;
        }
        finally
        {
            _one.Release();
        }
    }).ConfigureAwait(false);

    private static bool IsFileProblem(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException;

    public void AddProject(string folder)
    {
        folder = ProjectFolders.Normal(folder);
        store.Update(s =>
        {
            s.Added.RemoveAll(f => ProjectFolders.Same(f, folder));
            s.Added.Insert(0, folder);
        });
        _ = Task.Run(RefreshAsync);
    }

    // ---- reading ----

    private bool IsLeaving(string folder) => store.Settings.Leaving.Any(f => ProjectFolders.Same(f, folder));

    private EnvProfile PcProfile(IReadOnlyList<EnvProfile> profiles) => EnvPlan.ProfileOf(PcFile.ReadEnv(), profiles, out _) ?? EnvProfile.Account;

    private static EnvProfile? ProjectProfile(string folder, IReadOnlyList<EnvProfile> profiles) =>
        EnvPlan.ProfileOf(ClaudeSettingsFile.ForProject(folder).ReadEnv(), profiles, out _);

    private List<ClaudeSession> Sessions()
    {
        var folder = Path.Combine(ClaudeFolder, "sessions");
        if (!Directory.Exists(folder)) return [];
        var found = new List<ClaudeSession>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try
            {
                if (ClaudeSession.Parse(File.ReadAllText(file)) is { } session && apps.IsRunning(session)) found.Add(session);
            }
            catch (IOException)
            {
                // Being written or just gone: the next look sees it.
            }
        }
        return found;
    }

    /// <summary>The projects: added by hand, and those Claude Code knows (without system, temporary and home folders).</summary>
    private List<string> Folders()
    {
        var file = Path.Combine(home, ".claude.json");
        var known = File.Exists(file) ? ProjectFolders.Known(File.ReadAllText(file)) : [];
        string[] outside = [Environment.GetFolderPath(Environment.SpecialFolder.Windows), Path.GetTempPath(), Path.Combine(home, ".local"), Path.Combine(home, "AppData")];
        var projects = known.Where(f => !ProjectFolders.Same(f, home)
            && !outside.Any(o => o.Length > 0 && (f + "\\").StartsWith(ProjectFolders.Normal(o) + "\\", StringComparison.OrdinalIgnoreCase)));
        return store.Settings.Added.Concat(projects).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
    }

    private IReadOnlyList<ProjectGroup> Groups() => ProjectGroup.Of(Folders(), store.Settings.Added);

    /// <summary>Every folder of every group.</summary>
    private List<string> AllFolders() => Groups().SelectMany(g => g.Members).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The folders to write for a card: a project's, or those of every project in a group the user made.</summary>
    private IReadOnlyList<string> MembersOf(string folder)
    {
        var groups = Groups();
        return store.Settings.Together.Find(g => g.Id == folder) is { } made
            ? ProjectsOf(made, groups).SelectMany(g => g.Members).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : groups.FirstOrDefault(g => ProjectFolders.Same(g.Folder, folder))?.Members ?? [folder];
    }

    private static List<ProjectGroup> ProjectsOf(SavedGroup made, IReadOnlyList<ProjectGroup> groups) =>
        made.Projects.Select(p => groups.FirstOrDefault(g => ProjectFolders.Same(g.Folder, p))).OfType<ProjectGroup>().ToList();

    /// <summary>What most of a group's projects use: the group's own profile (null: they follow the PC).</summary>
    private static string? MostUsed(IEnumerable<string?> ids) => ids.GroupBy(id => id).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;

    public Task SaveGroupAsync(string? id, string name, IReadOnlyList<string> projects) => ChangeGroupsAsync(s =>
    {
        foreach (var other in s.Together.Where(g => g.Id != id)) other.Projects.RemoveAll(p => projects.Any(n => ProjectFolders.Same(n, p)));
        var group = new SavedGroup(id ?? SavedGroup.Prefix + Guid.NewGuid().ToString("n"), name, [.. projects]);
        var i = s.Together.FindIndex(g => g.Id == id);
        if (i < 0) s.Together.Add(group);
        else s.Together[i] = group;
        s.Together.RemoveAll(g => g.Projects.Count == 0);
    });

    public Task DeleteGroupAsync(string id) => ChangeGroupsAsync(s => s.Together.RemoveAll(g => g.Id == id));

    private Task ChangeGroupsAsync(Action<ClaudeEnvSettings> change) => Task.Run(() => OneAsync(() =>
    {
        store.Update(change);
        // The folders a group has now are not "new" in it: only branches checked out later join by themselves.
        var folders = store.Settings.Together.Where(g => store.Settings.Groups.ContainsKey(g.Id)).ToDictionary(g => g.Id, g => MembersOf(g.Id).ToList());
        store.Update(s =>
        {
            foreach (var gone in s.Groups.Keys.Where(k => k.StartsWith(SavedGroup.Prefix, StringComparison.Ordinal) && !folders.ContainsKey(k)).ToList()) s.Groups.Remove(gone);
            foreach (var (id, now) in folders) s.Groups[id] = now;
        });
        Publish(Sessions());
    }));

    private void Publish(IReadOnlyList<ClaudeSession> sessions)
    {
        var groups = Groups();
        Adopt(groups.SelectMany(g => g.Members).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        var profiles = store.Profiles();
        var windows = apps.VsCodeWindows();
        MemberState Look(string folder)
        {
            string? id = null;
            try
            {
                if (!IsLeaving(folder)) id = ProjectProfile(folder, profiles)?.Id;
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                log.LogWarning("Env Switch cannot read the settings of {Folder}: {Message}", folder, e.Message);
            }
            return new(folder, Path.GetFileName(folder), id, sessions.Count(s => s.IsIn(folder)), windows.Any(w => w.Workspace.Holds(folder)));
        }
        var projects = groups.Select(group =>
        {
            var members = group.Members.Select(Look).ToList();
            var own = members[0];
            var state = new ProjectState(own.Folder, own.Name, own.ProfileId, members.Sum(m => m.Sessions), members.Any(m => m.VsCodeOpen), store.Settings.Restart.GetValueOrDefault(own.Folder))
            {
                Members = members.Count > 1 ? members : [],
            };
            return (State: state, Used: group.Members.Max(LastUsed));
        }).ToList();
        foreach (var made in store.Settings.Together)
        {
            var own = projects.Where(p => made.Projects.Any(f => ProjectFolders.Same(f, p.State.Folder))).ToList();
            if (own.Count == 0) continue;
            projects.RemoveAll(own.Contains);
            var members = own.Select(p => new MemberState(p.State.Folder, p.State.Name, p.State.ProfileId, p.State.Sessions, p.State.VsCodeOpen)).ToList();
            projects.Add((new ProjectState(made.Id, made.Name, MostUsed(members.Select(m => m.ProfileId)), members.Sum(m => m.Sessions), members.Any(m => m.VsCodeOpen),
                store.Settings.Restart.GetValueOrDefault(made.Id)) { Members = members, IsMade = true }, own.Max(p => p.Used)));
        }
        var shown = projects.OrderByDescending(p => p.State.IsMade).ThenByDescending(p => p.State.Sessions > 0).ThenByDescending(p => p.State.VsCodeOpen).ThenByDescending(p => p.Used).Select(p => p.State).ToList();

        var next = new ClaudeEnvState(PcProfile(profiles).Id, profiles, shown);
        var before = _state;
        _state = next;
        if (JsonSerializer.Serialize(before) != JsonSerializer.Serialize(next)) Changed?.Invoke();
    }

    /// <summary>A proxy set by hand or by a script becomes a profile, so the page can show it and switch back to it.</summary>
    private void Adopt(IReadOnlyList<string> folders)
    {
        foreach (var file in folders.Select(ClaudeSettingsFile.ForProject).Prepend(PcFile))
        {
            IReadOnlyDictionary<string, string> env;
            try
            {
                env = file.ReadEnv();
            }
            catch (Exception e) when (IsFileProblem(e))
            {
                continue;
            }
            var profiles = store.Profiles();
            EnvPlan.ProfileOf(env, profiles, out var known);
            var url = env.GetValueOrDefault(EnvPlan.BaseUrl, "");
            if (known || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) continue;
            // The same address with another token is most likely the same proxy: told apart by a number.
            var same = profiles.Count(p => p.Variables.GetValueOrDefault(EnvPlan.BaseUrl) == url);
            var look = Enumerable.Range(1, PlanetArt.Count - 1).FirstOrDefault(i => profiles.All(p => p.Look != i), 1);
            store.Save(EnvProfile.Proxy(Guid.NewGuid().ToString("n"), same > 0 ? $"{uri.Host} {same + 1}" : uri.Host, url, env.GetValueOrDefault(EnvPlan.AuthToken, ""), look));
        }
    }

    private DateTime LastUsed(string folder)
    {
        var history = Path.Combine(ClaudeFolder, "projects", ProjectFolders.HistoryName(folder));
        return Directory.Exists(history) ? Directory.GetLastWriteTimeUtc(history) : DateTime.MinValue;
    }
}
