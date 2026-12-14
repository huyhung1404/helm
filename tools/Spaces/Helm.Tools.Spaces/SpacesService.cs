using Avalonia.Media;
using Avalonia.Media.Imaging;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.Spaces;

/// <summary>
/// The real <see cref="ISpacesBackend"/>: the synced spaces (<see cref="SpacesStore"/>) and the engine's snapshot made
/// into cards for the page and the overlay; commands go to the engine thread. <see cref="Changed"/> on the UI thread.
/// </summary>
internal sealed class SpacesService : ISpacesBackend, IDisposable
{
    private readonly SpacesStore _store;
    private readonly IToolBlobs _blobs;
    private readonly IToolShell _shell;
    private readonly IToolSettingsStore<SpacesSettings> _settings;
    private readonly ILogger _logger;
    private readonly Dictionary<string, IImage> _avatars = [];
    private readonly HashSet<string> _loading = [];
    private EngineSnapshot _snapshot = EngineSnapshot.Empty;
    private SpacesEngine? _engine;

    public SpacesService(SpacesStore store, IToolBlobs blobs, IToolShell shell, IToolSettingsStore<SpacesSettings> settings, ILogger logger)
    {
        _store = store;
        _blobs = blobs;
        _shell = shell;
        _settings = settings;
        _logger = logger;
        _store.Changed += () =>
        {
            _engine?.Refresh();
            _shell.Post(Raise);
        };
    }

    public event Action? Changed;

    /// <summary>A window started being dragged (title) or stopped (null); UI thread.</summary>
    public event Action<nint, string?>? WindowDrag;

    public int HiddenCount => _snapshot.Hidden;

    /// <summary>Something the page should say (hotkeys another app holds), or null.</summary>
    public string? Problem { get; private set; }

    public async Task StartAsync()
    {
        if (_engine is not null) return;
        var engine = new SpacesEngine(_store, () => _settings.Current.State, state => _settings.Update(s => s.State = state), _logger);
        engine.SnapshotChanged += s => _shell.Post(() =>
        {
            _snapshot = s;
            Raise();
        });
        engine.WindowDrag += (h, title) => _shell.Post(() => WindowDrag?.Invoke(h, title));
        _engine = engine;
        await engine.StartAsync();
        Problem = engine.RefusedHotkeys.Count == 0 ? null
            : $"Phím Ctrl+Alt+{string.Join(", Ctrl+Alt+", engine.RefusedHotkeys)} đang bị app khác giữ (Window Zones?): các space dùng phím đó chỉ mở được từ trang này.";
        _shell.Post(Raise);
    }

    public void Dispose()
    {
        _engine?.Dispose();
        _engine = null;
    }

    public IReadOnlyList<SpaceCard> Cards()
    {
        var cards = new List<SpaceCard>();
        foreach (var space in _store.Spaces)
        {
            var open = _snapshot.BySpace.GetValueOrDefault(space.Id) ?? [];
            var windows = new List<WindowNow>();
            var claimed = new HashSet<nint>();
            foreach (var rule in space.Windows)
            {
                var match = open.FirstOrDefault(w => !claimed.Contains(w.Handle) && WindowRules.Matches(rule, w.Info));
                if (match is not null) claimed.Add(match.Handle);
                windows.Add(new WindowNow(rule, match?.Info.Title, Handle: match?.Handle ?? 0));
            }
            foreach (var w in open.Where(w => !claimed.Contains(w.Handle)))
            {
                var rule = new WindowRule("h" + (long)w.Handle, WindowRules.KindOf(w.Info.Exe), WindowRules.AppName(w.Info.Exe), w.Info.Title, null);
                windows.Add(new WindowNow(rule, w.Info.Title, Handle: w.Handle));
            }
            var state = _snapshot.Focused == space.Id ? SpaceState.Focused : open.Count > 0 ? SpaceState.Running : SpaceState.Closed;
            cards.Add(new SpaceCard(space, state, windows, AvatarOf(space.Id)));
        }
        return cards;
    }

    public SpaceCard WindowsCard()
    {
        var open = _snapshot.BySpace.GetValueOrDefault(SpacesController.WindowsSpace) ?? [];
        var windows = open.Select(w => new WindowNow(new WindowRule("h" + (long)w.Handle, WindowRules.KindOf(w.Info.Exe), WindowRules.AppName(w.Info.Exe), w.Info.Title, null),
            w.Info.Title, Handle: w.Handle)).ToList();
        return SpaceText.WindowsCard(_snapshot.Focused == SpacesController.WindowsSpace, windows);
    }

    public IReadOnlyList<SharedApp> SharedCandidates() =>
        _snapshot.BySpace.Values.SelectMany(w => w).Select(w => w.Info).Concat(_snapshot.Loose)
            .Where(w => w.Exe.Length > 0 && w.ProcessId != Environment.ProcessId && !_store.IsShared(w.Exe))
            .GroupBy(w => w.Exe, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SharedApp(WindowRules.KindOf(g.Key), WindowRules.AppName(g.Key), g.Key))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<SharedApp> Shared() =>
        _store.Shared.Select(exe => new SharedApp(WindowRules.KindOf(exe), WindowRules.AppName(exe), exe)).ToList();

    public IReadOnlyList<LooseWindow> Loose() =>
        _snapshot.Loose.Select(w => new LooseWindow(WindowRules.KindOf(w.Exe), WindowRules.AppName(w.Exe), w.Title, w.Handle, w.Exe)).ToList();

    public void Focus(string spaceId) => _engine?.Post(c => c.Focus(spaceId));

    public void Leave() => _engine?.Post(c => c.Leave());

    public string Create(SpaceDraft draft) => _store.Create(draft);

    public void Update(string spaceId, SpaceDraft draft) => _store.Update(spaceId, draft);

    public void Delete(string spaceId) => _store.Delete(spaceId);

    public void AddWindow(string spaceId, nint handle) => _engine?.Post(c => c.AddWindow(spaceId, handle));

    /// <summary>A window dropped on a space in the overlay: it goes back where it was dragged from and joins the space.</summary>
    public void Drop(nint handle, string spaceId) => _engine?.Drop(handle, spaceId);

    public void RemoveWindow(string spaceId, string ruleId, nint handle)
    {
        var rule = _store.Record(spaceId)?.Windows.FirstOrDefault(r => r.Id == ruleId);
        if (rule is not null) _store.RemoveRule(spaceId, ruleId);
        // Every open window that rule found leaves the space too.
        var handles = (_snapshot.BySpace.GetValueOrDefault(spaceId) ?? [])
            .Where(w => w.Handle == handle || (rule is not null && WindowRules.Matches(rule, w.Info))).Select(w => w.Handle).ToList();
        if (handles.Count > 0) _engine?.Post(c => handles.ForEach(c.RemoveWindow));
    }

    public async Task SetAvatarAsync(string spaceId, byte[] png)
    {
        using var source = new MemoryStream(png);
        var blob = await _blobs.PutAsync(source);
        using var image = new MemoryStream(png);
        _avatars[blob.Id] = new Bitmap(image);
        _store.SetAvatar(spaceId, blob);
    }

    public void ClearAvatar(string spaceId) => _store.SetAvatar(spaceId, null);

    public void AddShared(string exe) => _store.AddShared(exe);

    public void RemoveShared(string exe) => _store.RemoveShared(exe);

    public IImage? AvatarOf(string spaceId)
    {
        if (_store.Record(spaceId)?.Avatar is not { } blob) return null;
        if (_avatars.TryGetValue(blob.Id, out var image)) return image;
        if (_loading.Add(blob.Id)) _ = LoadAsync(blob);
        return null;
    }

    /// <summary>Reads a picture (from another PC: downloads it first), then shows it.</summary>
    private async Task LoadAsync(ToolBlob blob)
    {
        try
        {
            var bytes = new MemoryStream();
            await _blobs.ReadAsync(blob, bytes);
            bytes.Position = 0;
            _shell.Post(() =>
            {
                _avatars[blob.Id] = new Bitmap(bytes);
                Raise();
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Spaces: a space's picture could not be read");
        }
        finally
        {
            _shell.Post(() => _loading.Remove(blob.Id));
        }
    }

    private void Raise() => Changed?.Invoke();
}
