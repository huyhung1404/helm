using Avalonia.Media;

namespace Helm.Tools.Spaces;

/// <summary>Spaces in memory for the Gallery: focusing, editing and adding windows work, nothing touches real windows.</summary>
public sealed class DemoSpacesBackend : ISpacesBackend
{
    private readonly List<SpaceCard> _cards;
    private readonly List<SharedApp> _shared;
    private readonly List<LooseWindow> _loose;
    private readonly Dictionary<string, IImage> _avatars = [];

    public DemoSpacesBackend(SpacesDemoStage stage)
    {
        _cards = [.. SpacesDemo.Spaces(stage)];
        _shared = stage == SpacesDemoStage.FirstRun ? [] : [.. SpacesDemo.Shared()];
        _loose = stage == SpacesDemoStage.FirstRun ? [] : [.. SpacesDemo.Loose()];
    }

    public event Action? Changed;

    public string? Problem => null;

    public bool MuteHidden { get; set; } = true;

    public string HotkeyStyle
    {
        get => _hotkeyStyle;
        set
        {
            _hotkeyStyle = value;
            SpaceText.KeyPrefix = HotkeyStyles.Prefix(value);
            Changed?.Invoke();
        }
    }

    private string _hotkeyStyle = HotkeyStyles.Default;

    public bool ShowOverlay { get; set; } = true;

    public int OverlayScreen { get; set; }

    public bool ClaudeHooks { get; set; } = true;

    public string? ExtensionFolder => @"C:\Users\you\AppData\Local\Helm\tools\spaces\browser-extension";

    public DateTimeOffset? ExtensionSeen => DateTimeOffset.Now.AddSeconds(-20);

    public void OpenFolder(string folder) { }

    public int HiddenCount => _cards.Any(c => c.IsFocused) ? 9 : 0;

    public IReadOnlyList<SpaceCard> Cards() => _cards.OrderByDescending(c => c.IsFocused).ToList();

    public IReadOnlyList<SharedApp> Shared() => _shared;

    private bool _windowsFocused;

    public SpaceCard WindowsCard() => SpaceText.WindowsCard(_windowsFocused,
        _loose.Select(l => new WindowNow(new WindowRule("h" + l.Handle, l.Kind, l.App, l.Title, null), l.Title, Handle: l.Handle)).ToList());

    public IReadOnlyList<SharedApp> SharedCandidates() => _loose.Where(l => l.Exe.Length > 0 && !_shared.Any(s => s.Exe == l.Exe))
        .GroupBy(l => l.Exe, StringComparer.OrdinalIgnoreCase).Select(g => new SharedApp(g.First().Kind, g.First().App, g.Key, g.First().Title)).ToList();

    public IReadOnlyList<LooseWindow> Loose() => _loose;

    public IImage? AvatarOf(string spaceId) => _avatars.GetValueOrDefault(spaceId);

    public async Task<string> ExportAsync(Stream destination)
    {
        await System.Text.Json.JsonSerializer.SerializeAsync(destination, new { version = 1, spaces = _cards.Select(c => c.Name) });
        return $"Đã xuất {_cards.Count} space (demo).";
    }

    public Task<string> ImportAsync(Stream source) => Task.FromResult("Demo: không nhập gì.");

    public void Reopen(string spaceId) { }

    public void CloseAll(string spaceId) => Replace(spaceId, c => Rebuild(c, c.Space,
        [.. c.Windows.Select(r => r.Window with { Title = null, Handle = 0 })], SpaceState.Closed));

    public void Focus(string spaceId)
    {
        _windowsFocused = spaceId == SpacesController.WindowsSpace;
        SetStates(_windowsFocused ? null : spaceId);
    }

    public void Leave()
    {
        _windowsFocused = false;
        SetStates(null);
    }

    public string Create(SpaceDraft draft)
    {
        var id = "s" + _cards.Count;
        _cards.Add(new SpaceCard(new Space(id, draft.Name, draft.Color, draft.Hotkey, [], draft.Icon), SpaceState.Closed, []));
        Changed?.Invoke();
        return id;
    }

    public void Update(string spaceId, SpaceDraft draft) => Replace(spaceId, c =>
        Rebuild(c, c.Space with { Name = draft.Name, Color = draft.Color, Icon = draft.Icon, Hotkey = draft.Hotkey }));

    public void Delete(string spaceId)
    {
        _cards.RemoveAll(c => c.Id == spaceId);
        Changed?.Invoke();
    }

    public void AddWindow(string spaceId, nint handle)
    {
        if (_loose.FirstOrDefault(l => l.Handle == handle) is not { } w) return;
        _loose.Remove(w);
        var rule = new WindowRule("h" + handle, w.Kind, w.App, w.Title, null);
        Replace(spaceId, c => Rebuild(c, c.Space with { Windows = [.. c.Space.Windows, rule] },
            [.. c.Windows.Select(r => r.Window), new WindowNow(rule, w.Title, Handle: handle)]));
    }

    public void RemoveWindow(string spaceId, string ruleId, nint handle) => Replace(spaceId, c =>
        Rebuild(c, c.Space with { Windows = [.. c.Space.Windows.Where(r => r.Id != ruleId)] },
            [.. c.Windows.Select(r => r.Window).Where(w => w.Rule.Id != ruleId)]));

    public Task SetAvatarAsync(string spaceId, byte[] png)
    {
        using var stream = new MemoryStream(png);
        _avatars[spaceId] = new Avalonia.Media.Imaging.Bitmap(stream);
        Replace(spaceId, c => Rebuild(c, c.Space));
        return Task.CompletedTask;
    }

    public void ClearAvatar(string spaceId)
    {
        _avatars.Remove(spaceId);
        Replace(spaceId, c => Rebuild(c, c.Space));
    }

    public void AddShared(string exe)
    {
        if (_loose.FirstOrDefault(l => string.Equals(l.Exe, exe, StringComparison.OrdinalIgnoreCase)) is not { } w) return;
        _shared.Add(new SharedApp(w.Kind, w.App, exe));
        _loose.RemoveAll(l => string.Equals(l.Exe, exe, StringComparison.OrdinalIgnoreCase));
        Changed?.Invoke();
    }

    public void RemoveShared(string exe)
    {
        _shared.RemoveAll(a => a.Exe == exe);
        Changed?.Invoke();
    }

    private SpaceCard Rebuild(SpaceCard c, Space space, IReadOnlyList<WindowNow>? windows = null, SpaceState? state = null) =>
        new(space, state ?? c.State, windows ?? c.Windows.Select(r => r.Window).ToList(), _avatars.GetValueOrDefault(space.Id), c.Layouts);

    private void Replace(string spaceId, Func<SpaceCard, SpaceCard> change)
    {
        var i = _cards.FindIndex(c => c.Id == spaceId);
        if (i < 0) return;
        _cards[i] = change(_cards[i]);
        Changed?.Invoke();
    }

    private void SetStates(string? focused)
    {
        for (var i = 0; i < _cards.Count; i++)
        {
            var c = _cards[i];
            var state = c.Id == focused ? SpaceState.Focused : c.Windows.Any(w => w.IsOpen) ? SpaceState.Running : SpaceState.Closed;
            _cards[i] = Rebuild(c, c.Space, state: state);
        }
        Changed?.Invoke();
    }
}
