using Helm.Sdk.Data;

namespace Helm.Tools.Spaces;

/// <summary>A space as it is synced: its look, hotkey, picture and the rules that find its windows.</summary>
public sealed class SpaceRecord
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#22D3EE";
    public string Icon { get; set; } = "Folder";
    public int Hotkey { get; set; }

    /// <summary>A picture of the user's own (a small square PNG), synced with the record.</summary>
    public ToolBlob? Avatar { get; set; }

    public List<WindowRule> Windows { get; set; } = [];

    /// <summary>The saved browser windows' tabs, by rule id (from the Helm browser extension).</summary>
    public Dictionary<string, List<string>> Tabs { get; set; } = [];

    /// <summary>Where it sits in the list (when it was made).</summary>
    public long Order { get; set; }
}

/// <summary>Settings shared by every PC: the apps never hidden.</summary>
public sealed class SpacesPrefs
{
    public List<string> Shared { get; set; } = [];
}

/// <summary>Spaces carried in a file (from developer mode's test data to the real one, or to another Helm).</summary>
public sealed class SpacesExport
{
    public int Version { get; set; } = 1;
    public List<ExportedSpace> Spaces { get; set; } = [];
    public List<string> Shared { get; set; } = [];

    /// <summary>Which open window is in which space (valid on this PC while the windows stay open).</summary>
    public List<Membership> Members { get; set; } = [];
}

public sealed class ExportedSpace
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#22D3EE";
    public string Icon { get; set; } = "Folder";
    public int Hotkey { get; set; }
    public List<WindowRule> Windows { get; set; } = [];

    /// <summary>The picture, a small PNG (null: none).</summary>
    public byte[]? AvatarPng { get; set; }
}

/// <summary>What Spaces keeps on this PC only (not synced).</summary>
public sealed class SpacesSettings
{
    /// <summary>The overlay's top, in screen pixels (null: near the top of the main screen).</summary>
    public int? OverlayY { get; set; }

    public bool ShowOverlay { get; set; } = true;

    /// <summary>Turn off the notifications of apps whose windows are all hidden while a space is in front.</summary>
    public bool MuteHidden { get; set; } = true;

    /// <summary>The keys held with a space's number (<see cref="HotkeyStyles"/>).</summary>
    public string HotkeyStyle { get; set; } = HotkeyStyles.Default;

    /// <summary>The screen the overlay sits on: 0 the main one, 1… the others from left to right.</summary>
    public int OverlayScreen { get; set; }

    /// <summary>Claude Code's hooks tell Spaces when Claude asks something or finished (added to ~/.claude/settings.json).</summary>
    public bool ClaudeHooks { get; set; } = true;

    /// <summary>The secret Claude's hooks send (made once).</summary>
    public string HookToken { get; set; } = "";

    public SpacesLocalState State { get; set; } = new();
}

/// <summary>
/// The synced spaces ("spaces.spaces") and shared apps ("spaces.prefs"). Reads come from a snapshot that any thread
/// may take; writes go to the collections (local and immediate, synced in the background).
/// </summary>
public sealed class SpacesStore : ISpaceDirectory
{
    private const string PrefsId = "prefs";
    private static readonly string[] DefaultShared = ["Slack.exe", "Spotify.exe", "Helm.exe"];

    private readonly IToolCollection<SpaceRecord> _spaces;
    private readonly IToolCollection<SpacesPrefs> _prefs;
    private volatile IReadOnlyList<(string Id, SpaceRecord Record, Space Space)> _snapshot = [];
    private volatile HashSet<string> _shared = new(StringComparer.OrdinalIgnoreCase);

    public SpacesStore(IToolData data)
    {
        _spaces = data.Collection(new ToolCollectionOptions<SpaceRecord>
        {
            Name = "spaces.spaces",
            GuardDeletions = true,
            BlobReferences = r => r.Avatar is { } a ? [a.Id] : [],
        });
        _prefs = data.Collection(new ToolCollectionOptions<SpacesPrefs> { Name = "spaces.prefs" });
        Reload();
        _spaces.Changed += (_, _) => Reload();
        _prefs.Changed += (_, _) => Reload();
    }

    /// <summary>A space or a shared app changed, here or on another PC (any thread).</summary>
    public event Action? Changed;

    public IReadOnlyList<Space> Spaces => _snapshot.Select(s => s.Space).ToList();

    public SpaceRecord? Record(string id) => _snapshot.FirstOrDefault(s => s.Id == id).Record;

    /// <summary>Every space with its record, in the list's order.</summary>
    public IReadOnlyList<(string Id, SpaceRecord Record)> Records() => _snapshot.Select(s => (s.Id, s.Record)).ToList();

    public bool IsShared(string exe) => _shared.Contains(exe);

    public IReadOnlyList<string> Shared => [.. _shared.Order(StringComparer.OrdinalIgnoreCase)];

    public string Create(SpaceDraft draft)
    {
        var record = new SpaceRecord { Order = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        Apply(record, draft);
        var id = _spaces.Add(record);
        FreeHotkey(id, draft.Hotkey);
        return id;
    }

    public void Update(string id, SpaceDraft draft)
    {
        if (_spaces.Get(id) is not { } record) return;
        Apply(record, draft);
        _spaces.Upsert(id, record);
        FreeHotkey(id, draft.Hotkey);
    }

    public void Delete(string id) => _spaces.Delete(id);

    public void AddRule(string spaceId, WindowRule rule) => Change(spaceId, r =>
    {
        if (!r.Windows.Any(w => w.Kind == rule.Kind && string.Equals(w.Match, rule.Match, StringComparison.OrdinalIgnoreCase))) r.Windows.Add(rule);
    });

    public void RemoveRule(string spaceId, string ruleId) => Change(spaceId, r =>
    {
        r.Windows.RemoveAll(w => w.Id == ruleId);
        r.Tabs.Remove(ruleId);
    });

    public IReadOnlyList<string> TabsOf(string spaceId, string ruleId) => Record(spaceId)?.Tabs.GetValueOrDefault(ruleId) ?? [];

    /// <summary>Saves a browser window's tabs; its rule reads "6 tab · github.com" on the page.</summary>
    public void SetTabs(string spaceId, string ruleId, IReadOnlyList<string> urls) => Change(spaceId, r =>
    {
        r.Tabs[ruleId] = [.. urls];
        var i = r.Windows.FindIndex(w => w.Id == ruleId);
        if (i < 0) return;
        var host = urls.Select(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.Host : null).FirstOrDefault(h => !string.IsNullOrEmpty(h));
        r.Windows[i] = r.Windows[i] with { Match = $"{urls.Count} tab" + (host is null ? "" : " · " + host) };
    });

    public void SetAvatar(string spaceId, ToolBlob? avatar) => Change(spaceId, r => r.Avatar = avatar);

    public void AddShared(string exe) => ChangePrefs(p =>
    {
        if (!p.Shared.Contains(exe, StringComparer.OrdinalIgnoreCase)) p.Shared.Add(exe);
    });

    public void RemoveShared(string exe) => ChangePrefs(p => p.Shared.RemoveAll(e => string.Equals(e, exe, StringComparison.OrdinalIgnoreCase)));

    private static void Apply(SpaceRecord r, SpaceDraft d)
    {
        r.Name = d.Name;
        r.Color = d.Color;
        r.Icon = d.Icon;
        r.Hotkey = d.Hotkey;
    }

    /// <summary>One hotkey, one space: another space that had it loses it.</summary>
    private void FreeHotkey(string id, int hotkey)
    {
        if (hotkey <= 0) return;
        foreach (var other in _spaces.All().Where(s => s.Id != id && s.Value.Hotkey == hotkey))
        {
            other.Value.Hotkey = 0;
            _spaces.Upsert(other.Id, other.Value);
        }
    }

    private void Change(string id, Action<SpaceRecord> change)
    {
        if (_spaces.Get(id) is not { } record) return;
        change(record);
        _spaces.Upsert(id, record);
    }

    private void ChangePrefs(Action<SpacesPrefs> change)
    {
        var prefs = _prefs.Get(PrefsId) ?? new SpacesPrefs { Shared = [.. DefaultShared] };
        change(prefs);
        _prefs.Upsert(PrefsId, prefs);
    }

    private void Reload()
    {
        _snapshot = _spaces.All()
            .OrderBy(s => s.Value.Order).ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(s => (s.Id, s.Value, new Space(s.Id, s.Value.Name, s.Value.Color, s.Value.Hotkey, [.. s.Value.Windows], s.Value.Icon)))
            .ToList();
        _shared = new HashSet<string>(_prefs.Get(PrefsId)?.Shared ?? [.. DefaultShared], StringComparer.OrdinalIgnoreCase);
        Changed?.Invoke();
    }
}
