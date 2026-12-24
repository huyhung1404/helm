namespace Helm.Tools.ClaudeEnv;

/// <summary>Made-up projects and profiles for the Gallery and the view tests (no file, no process is touched).</summary>
public sealed class DemoClaudeEnvBackend : IClaudeEnvBackend
{
    public event Action? Changed;

    public ClaudeEnvState State { get; internal set; } = new(EnvProfile.AccountId,
        [
            EnvProfile.Account,
            EnvProfile.Proxy("work", "Proxy công ty", "https://proxy.example.com/llm", "demo-token"),
            EnvProfile.Proxy("test", "Proxy thử nghiệm", "http://localhost:8080", "demo-token", 3),
            EnvProfile.Proxy("home", "Proxy ở nhà", "https://home.example.com", "demo-token", 2),
        ],
        [
            new(@"C:\Project\Racing", "Racing", "work", 2, true, RestartMode.None)
            {
                Members =
                [
                    new(@"C:\Project\Racing", "Racing", "work", 0, true),
                    new(@"C:\Project\Racing\Racing_Android", "Racing_Android", "work", 1, true),
                    new(@"C:\Project\Racing\Racing_iOS", "Racing_iOS", "work", 0, false),
                    new(@"C:\Project\Racing\wt-hotfix", "wt-hotfix", "work", 1, false),
                    new(@"C:\Project\Racing\wt-autoplay", "wt-autoplay", "test", 0, false),
                ],
            },
            new(@"C:\Project\Helm", "Helm", null, 1, true, RestartMode.None),
            new(@"C:\Project\GameStudio", "GameStudio", "work", 0, true, RestartMode.VsCode),
            new(@"C:\Project\WebAdmin", "WebAdmin", EnvProfile.AccountId, 0, false, RestartMode.None),
            new(@"C:\Project\FishJam", "FishJam", "test", 1, true, RestartMode.None),
            new(@"C:\Project\BeeSmooth", "BeeSmooth", "home", 0, false, RestartMode.None),
            new(@"C:\Project\IKit", "IKit", "work", 0, false, RestartMode.None),
        ]);

    public async Task<string> SwitchAsync(string? folder, string? profileId, RestartMode restart, Action<string> step, CancellationToken ct, bool onlyThis = false)
    {
        step("Đang ghi cấu hình…");
        await Task.Delay(900, ct);
        if (restart != RestartMode.None)
        {
            step(restart == RestartMode.VsCode ? "Đang mở lại VS Code…" : "Đang khởi động lại phiên Claude…");
            await Task.Delay(900, ct);
        }
        State = folder is null
            ? State with { PcProfileId = profileId ?? EnvProfile.AccountId }
            : State with { Projects = State.Projects.Select(Switched).ToList() };

        ProjectState Switched(ProjectState p)
        {
            var whole = p.Folder == folder && !onlyThis;
            if (!whole && p.Members.All(m => m.Folder != folder)) return p.Folder == folder ? p with { ProfileId = profileId, Restart = restart } : p;
            var members = p.Members.Select(m => whole || m.Folder == folder ? m with { ProfileId = profileId } : m).ToList();
            return p with { ProfileId = p.Folder == folder ? profileId : p.ProfileId, Members = members, Restart = whole ? restart : p.Restart };
        }

        Changed?.Invoke();
        return restart == RestartMode.None ? "Đã chuyển. Phiên đang chạy dùng cấu hình mới từ tin nhắn kế tiếp." : "Đã chuyển và khởi động lại.";
    }

    public Task<string?> SaveProfileAsync(EnvProfile profile)
    {
        var known = State.Profiles.Any(p => p.Id == profile.Id);
        State = State with { Profiles = known ? State.Profiles.Select(p => p.Id == profile.Id ? profile : p).ToList() : [.. State.Profiles, profile] };
        Changed?.Invoke();
        return Task.FromResult<string?>(null);
    }

    public Task<string?> DeleteProfileAsync(string id)
    {
        State = State with
        {
            PcProfileId = State.PcProfileId == id ? EnvProfile.AccountId : State.PcProfileId,
            Profiles = State.Profiles.Where(p => p.Id != id).ToList(),
            Projects = State.Projects.Select(p => p.ProfileId == id ? p with { ProfileId = null } : p).ToList(),
        };
        Changed?.Invoke();
        return Task.FromResult<string?>(null);
    }

    public void AddProject(string folder)
    {
        if (State.Projects.Any(p => string.Equals(p.Folder, folder, StringComparison.OrdinalIgnoreCase))) return;
        State = State with { Projects = [new(folder, Path.GetFileName(folder.TrimEnd('\\', '/')), null, 0, false, RestartMode.None), .. State.Projects] };
        Changed?.Invoke();
    }

    public Task SaveGroupAsync(string? id, string name, IReadOnlyList<string> projects)
    {
        var alone = State.Projects.SelectMany(p => p.IsMade && p.Folder != id
            ? p.Members.All(m => projects.Contains(m.Folder)) ? [] : [p with { Members = p.Members.Where(m => !projects.Contains(m.Folder)).ToList() }]
            : p.IsMade ? p.Members.Select(Alone) : [p]).ToList();
        var known = State.Projects.SelectMany(p => p.IsMade ? p.Members : [new MemberState(p.Folder, p.Name, p.ProfileId, p.Sessions, p.VsCodeOpen)]).ToList();
        var members = projects.Select(f => known.First(m => m.Folder == f)).ToList();
        var most = members.GroupBy(m => m.ProfileId).OrderByDescending(g => g.Count()).First().Key;
        var group = new ProjectState(id ?? SavedGroup.Prefix + Guid.NewGuid().ToString("n"), name, most, members.Sum(m => m.Sessions), members.Any(m => m.VsCodeOpen), RestartMode.None)
        {
            Members = members, IsMade = true,
        };
        State = State with { Projects = [group, .. alone.Where(p => !projects.Contains(p.Folder))] };
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task DeleteGroupAsync(string id)
    {
        State = State with { Projects = State.Projects.SelectMany(p => p.Folder == id ? p.Members.Select(Alone) : [p]).ToList() };
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    private static ProjectState Alone(MemberState m) => new(m.Folder, m.Name, m.ProfileId, m.Sessions, m.VsCodeOpen, RestartMode.None);

    public IDisposable Watch() => new Nothing();

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
