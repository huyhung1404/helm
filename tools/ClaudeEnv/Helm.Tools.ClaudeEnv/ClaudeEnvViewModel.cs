using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Helm.Tools.ClaudeEnv;

/// <summary>A project (or the whole PC, <see cref="Folder"/> null) as a card.</summary>
public sealed record TargetRow(string? Folder, string Name, string Line, string ProfileName, string? ProfileId, bool IsProxy, int Sessions, bool VsCodeOpen, RestartMode Restart, int Look, int Folders = 1, int Different = 0, bool IsMade = false)
{
    public bool IsGroup => Folders > 1 || IsMade;
    private string Unit => IsMade ? "dự án" : "thư mục";
    public string FoldersText => Different > 0 ? $"{Folders} {Unit} · {Different} khác" : $"{Folders} {Unit}";
    public IBrush Wash => PlanetArt.Wash(Look);
    public bool IsRunning => Sessions > 0;
    public string SessionsText => $"{Sessions} phiên";
}

public sealed partial class ClaudeEnvViewModel : ObservableObject
{
    public ClaudeEnvViewModel(IClaudeEnvBackend backend)
    {
        Backend = backend;
        Refresh();
    }

    public IClaudeEnvBackend Backend { get; }

    public ObservableCollection<TargetRow> Projects { get; } = [];

    [ObservableProperty] private TargetRow _pc = null!;
    [ObservableProperty] private string _countsLine = "";
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private bool _nothingFound;

    /// <summary>Only the projects on this profile (a tap on its planet); null: all.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasFilter))] private EnvProfile? _filter;

    public bool HasFilter => Filter is not null;

    partial void OnFilterChanged(EnvProfile? value) => Refresh();

    /// <summary>The map's planets and ships, made new by every <see cref="Refresh"/>.</summary>
    public IReadOnlyList<OrbitPlanet> Planets { get; private set; } = [];

    public IReadOnlyList<OrbitShip> Ships { get; private set; } = [];

    public event Action? SceneChanged;

    /// <summary>Filters the projects by name or folder.</summary>
    [ObservableProperty] private string _query = "";

    partial void OnQueryChanged(string value) => Refresh();

    public void Refresh()
    {
        var state = Backend.State;
        EnvProfile Find(string? id) => state.Profiles.FirstOrDefault(p => p.Id == id) ?? EnvProfile.Account;
        var pc = Find(state.PcProfileId);
        Pc = new(null, "Cả máy", "Mọi dự án để “Theo máy” dùng cấu hình này", pc.Name, pc.Id, !pc.IsAccount, state.Projects.Sum(p => p.Sessions), false, RestartMode.None, pc.Look);

        EnvProfile Used(ProjectState p) => p.ProfileId is null ? pc : Find(p.ProfileId);
        var rows = state.Projects
            .Where(p => p.Name.Contains(Query.Trim(), StringComparison.OrdinalIgnoreCase) || p.Folder.Contains(Query.Trim(), StringComparison.OrdinalIgnoreCase)
                || p.Members.Any(m => m.Name.Contains(Query.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Where(p => Filter is null || Used(p).Id == Filter.Id)
            .Select(p => new TargetRow(p.Folder, p.Name, p.IsMade ? string.Join(", ", p.Members.Select(m => m.Name)) : p.Folder, p.ProfileId is null ? $"Theo máy · {pc.Name}" : Used(p).Name, p.ProfileId,
                !Used(p).IsAccount, p.Sessions, p.VsCodeOpen, p.Restart, Used(p).Look, Math.Max(1, p.Members.Count), p.Different, p.IsMade))
            .ToList();
        // Only what changed: a card that stays the same is not made (and does not slide in) again.
        for (var i = 0; i < rows.Count; i++)
        {
            if (i >= Projects.Count) Projects.Add(rows[i]);
            else if (Projects[i] != rows[i]) Projects[i] = rows[i];
        }
        while (Projects.Count > rows.Count) Projects.RemoveAt(Projects.Count - 1);

        // Every project's profile, those in the user's groups too.
        IEnumerable<string> All() => state.Projects.SelectMany(p => p.IsMade ? p.Members.Select(m => m.ProfileId ?? pc.Id) : [Used(p).Id]);
        Planets = state.Profiles.Select(p => new OrbitPlanet(p.Id, p.Name, p.Look, p.Id == pc.Id,
            All().Count(x => x == p.Id) is > 0 and var n ? $"{n} dự án" : "Chưa có dự án")).ToList();
        // The map has room for a few ships round each planet: the first ones (running, then used last).
        Ships = state.Projects.GroupBy(p => Used(p).Id)
            .SelectMany(g => g.Take(OrbitMap.ShipsPerPlanet).Select(p => new OrbitShip(p.Folder, p.Name, g.Key, p.Sessions > 0))).ToList();
        var onProxy = All().Count(id => id != EnvProfile.AccountId);
        CountsLine = $"{All().Count()} dự án · {onProxy} qua proxy · {Pc.Sessions} phiên đang chạy";
        SceneChanged?.Invoke();
        IsEmpty = state.Projects.Count == 0;
        NothingFound = !IsEmpty && Projects.Count == 0;
    }
}

/// <summary>A profile to pick in the switch sheet; <see cref="Id"/> null: follow the PC.</summary>
public sealed record ProfileChoice(string? Id, string Name, string Line, int Look);

/// <summary>What a group's switch reaches: all of it (<see cref="Member"/> null), or one of its folders.</summary>
public sealed record Scope(MemberState? Member, string Text)
{
    public override string ToString() => Text;
}

/// <summary>The switch sheet: which profile, what restarts, then the steps as they happen.</summary>
public sealed partial class SwitchModel : ObservableObject
{
    private readonly IClaudeEnvBackend _backend;
    private readonly TargetRow _target;

    public SwitchModel(IClaudeEnvBackend backend, TargetRow target, string? chosenId = null)
    {
        (_backend, _target) = (backend, target);
        var state = backend.State;
        var pc = state.Profiles.FirstOrDefault(p => p.Id == state.PcProfileId) ?? EnvProfile.Account;
        if (target.Folder is not null) Choices.Add(new(null, "Theo máy", $"Đang là {pc.Name}", pc.Look));
        foreach (var p in state.Profiles)
            Choices.Add(new(p.Id, p.Name, p.IsAccount ? "Đăng nhập trên máy này" : p.Variables.GetValueOrDefault(EnvPlan.BaseUrl, ""), p.Look));
        _chosen = Choices.FirstOrDefault(c => c.Id == (chosenId ?? target.ProfileId)) ?? Choices[0];
        _restart = target.Restart;
        var members = state.Projects.FirstOrDefault(p => p.Folder == target.Folder)?.Members ?? [];
        string Uses(MemberState m) => m.ProfileId is null ? "Theo máy" : state.Profiles.FirstOrDefault(p => p.Id == m.ProfileId)?.Name ?? "";
        Scopes = [new(null, $"Cả nhóm · {members.Count} {(target.IsMade ? "dự án" : "thư mục")}"), .. members.Select(m => new Scope(m, $"{m.Name} · {Uses(m)}"))];
        _scope = Scopes[0];
    }

    public string ShipName => _target.Name;
    public int FromLook => _target.Look;
    public string ActionText => Chosen.Id == CurrentId && (Scope.Member is not null || _target.Different == 0) ? "Áp dụng lại" : $"Bay tới {Chosen.Name}";
    public WarpStage Stage => IsBusy ? WarpStage.Flying : IsDone ? WarpStage.Landed : WarpStage.Ready;
    /// <summary>The user's own group, which can be changed from here; null for anything else.</summary>
    public string? MadeGroupId => _target.IsMade ? _target.Folder : null;
    public bool IsMade => _target.IsMade;
    public string Title => $"Chuyển {_target.Name}";
    public bool IsProject => _target.Folder is not null;
    public List<ProfileChoice> Choices { get; } = [];

    /// <summary>A repository with its worktrees, or a folder of forks: changed as one unless a folder is picked.</summary>
    public bool IsGroup => _target.IsGroup;

    /// <summary>Lower for a group, whose sheet has one more choice: the button stays in sight on a low screen.</summary>
    public double WarpHeight => IsGroup ? 118 : 168;
    public IReadOnlyList<Scope> Scopes { get; }

    /// <summary>More than fit in the open list, so it scrolls.</summary>
    public bool HasLongScopes => Scopes.Count > 7;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(RestartLine), nameof(ActionText), nameof(ScopeLine))]
    private Scope _scope;

    partial void OnScopeChanged(Scope value) => Chosen = Choices.FirstOrDefault(c => c.Id == CurrentId) ?? Choices[0];

    public string ScopeLine => Scope.Member is null
        ? _target.IsMade ? "Mọi dự án trong nhóm, cùng các nhánh của chúng." : "Nhánh tách ra sau này cũng tự dùng cấu hình của nhóm."
        : _target.IsMade ? "Chỉ dự án này đổi, cùng các nhánh của nó." : "Chỉ thư mục này đổi. Lần sau chuyển cả nhóm thì nó đổi theo.";

    private string? CurrentId => Scope.Member is { } m ? m.ProfileId : _target.ProfileId;
    private int Running => Scope.Member?.Sessions ?? _target.Sessions;
    private bool HasWindow => Scope.Member?.VsCodeOpen ?? _target.VsCodeOpen;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActionText))]
    private ProfileChoice _chosen;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(RestartLine))]
    private RestartMode _restart;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit), nameof(Stage))]
    private bool _isBusy;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEdit), nameof(Stage))]
    private bool _isDone;

    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _hasFailed;

    public bool CanEdit => !IsBusy && !IsDone;

    public string RestartLine => Restart switch
    {
        RestartMode.Sessions => Running > 0
            ? $"Dừng {Running} phiên Claude{(IsGroup && Scope.Member is null ? " trong cả nhóm" : "")}. Việc đang làm dở bị ngắt, hội thoại vẫn còn."
            : "Dự án không có phiên Claude nào đang chạy.",
        RestartMode.VsCode => HasWindow
            ? $"Đóng {(IsGroup && Scope.Member is null ? "mọi cửa sổ VS Code của nhóm" : "cửa sổ VS Code của dự án")} rồi mở lại. Terminal đang chạy trong đó sẽ dừng; file chưa lưu thì VS Code hỏi trước."
            : "VS Code của dự án đang đóng, không có gì để mở lại.",
        _ => "Phiên đang chạy tự dùng cấu hình mới từ tin nhắn kế tiếp.",
    };

    public async Task RunAsync()
    {
        (IsBusy, HasFailed) = (true, false);
        try
        {
            Message = await Task.Run(() => _backend.SwitchAsync(Scope.Member?.Folder ?? _target.Folder, Chosen.Id, Restart, s => Dispatcher.UIThread.Post(() => { if (IsBusy) Message = s; }), CancellationToken.None, onlyThis: Scope.Member is not null && !_target.IsMade));
            (IsDone, IsBusy) = (true, false);
        }
        catch (Exception e)
        {
            (Message, HasFailed) = (e.Message, true);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
