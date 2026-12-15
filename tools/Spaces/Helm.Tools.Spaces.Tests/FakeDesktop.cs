namespace Helm.Tools.Spaces.Tests;

/// <summary>A desktop of made-up windows: what Spaces did to each is recorded, no real window is touched.</summary>
public sealed class FakeDesktop : IDesktop
{
    private readonly List<FakeWindow> _windows = [];

    public sealed class FakeWindow
    {
        public required WindowInfo Info { get; set; }
        public bool HasButton { get; set; } = true;
        public Placement Placement { get; set; } = new(0, 0, 800, 600, false);
    }

    /// <summary>The screen set now (tests change it to plug in a second screen).</summary>
    public string ScreenKey { get; set; } = "0,0,1920,1080@96";

    /// <summary>What was started; <see cref="OnLaunch"/> may open the window it would make.</summary>
    public List<LaunchCommand> Launched { get; } = [];
    public Func<LaunchCommand, nint?>? OnLaunch { get; set; }

    public void MoveTo(nint handle, Placement placement) => Find(handle)!.Placement = placement;

    public Placement PlacementNow(nint handle) => Find(handle)!.Placement;

    public List<string> Log { get; } = [];
    public nint Front { get; set; }

    public nint Open(string exe, string title, int pid = 100, bool minimized = false, string cls = "Win", string? path = null)
    {
        var handle = (nint)(1000 + _windows.Count);
        _windows.Insert(0, new FakeWindow { Info = new WindowInfo(handle, pid, exe, cls, title, minimized, path) });
        return handle;
    }

    public void Rename(nint handle, string title) => Find(handle)!.Info = Find(handle)!.Info with { Title = title };

    public FakeWindow? Find(nint handle) => _windows.FirstOrDefault(w => w.Info.Handle == handle);

    public bool IsMinimized(nint handle) => Find(handle)!.Info.IsMinimized;

    public bool HasButton(nint handle) => Find(handle)!.HasButton;

    /// <summary>On screen: not minimized and with its button.</summary>
    public bool IsShown(nint handle) => !IsMinimized(handle) && HasButton(handle);

    public IReadOnlyList<WindowInfo> Windows() => _windows.Select(w => w.Info).ToList();

    public WindowInfo? Get(nint handle) => Find(handle)?.Info;

    public void Minimize(nint handle)
    {
        Log.Add($"min {handle}");
        Find(handle)!.Info = Find(handle)!.Info with { IsMinimized = true };
    }

    public void Restore(nint handle)
    {
        Log.Add($"restore {handle}");
        Find(handle)!.Info = Find(handle)!.Info with { IsMinimized = false };
    }

    public void RemoveTaskbarButton(nint handle)
    {
        Log.Add($"untab {handle}");
        Find(handle)!.HasButton = false;
    }

    public void AddTaskbarButton(nint handle)
    {
        Log.Add($"tab {handle}");
        Find(handle)!.HasButton = true;
    }

    public bool Activate(nint handle)
    {
        Log.Add($"activate {handle}");
        Front = handle;
        return true;
    }

    public nint Foreground() => Front;

    public Placement? PlacementOf(nint handle) => Find(handle)?.Placement;

    public void Place(nint handle, Placement placement)
    {
        Log.Add($"place {handle}");
        Find(handle)!.Placement = placement;
    }

    public string Screens() => ScreenKey;

    /// <summary>Opens again what has a key in its title: "<exe> <key>".</summary>
    public LaunchCommand? LaunchFor(WindowRule rule, WindowInfo? window) =>
        window is null ? RuleLaunches.GetValueOrDefault(rule.Match) : WindowRules.KeyOf(window) is { } key ? new(window.Exe, key) : null;

    /// <summary>What the rule alone opens (a window never seen open on this PC), by the rule's match.</summary>
    public Dictionary<string, LaunchCommand> RuleLaunches { get; } = [];

    public bool Launch(LaunchCommand command)
    {
        Launched.Add(command);
        OnLaunch?.Invoke(command);
        return true;
    }

    /// <summary>Apps known to Windows' notification settings (by exe), and their stored setting.</summary>
    public Dictionary<string, string> NotificationApps { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, int?> NotificationSettings { get; } = [];

    public string? NotificationApp(WindowInfo window) => NotificationApps.GetValueOrDefault(window.Exe);

    public int? NotificationSetting(string app) => NotificationSettings.GetValueOrDefault(app);

    public void SetNotificationSetting(string app, int? value)
    {
        Log.Add($"notify {app}={value?.ToString() ?? "default"}");
        NotificationSettings[app] = value;
    }

    /// <summary>Folders a launch command works in (tests set them for a workspace file).</summary>
    public Dictionary<string, string[]> Folders { get; } = [];

    public IReadOnlyList<string> ProjectFolders(LaunchCommand command) => Folders.GetValueOrDefault(command.Arguments) ?? [command.Arguments];

    public LaunchCommand? BrowserWindow(IReadOnlyList<string> urls) => new("msedge.exe", "--new-window " + string.Join(' ', urls));

    /// <summary>Parent process of each pid (tests set it), and each pid's exe.</summary>
    public Dictionary<int, (int Parent, string Exe)> Processes { get; } = [];

    public (int Parent, string Exe)? ProcessInfo(int processId) =>
        Processes.TryGetValue(processId, out var p) ? p : _windows.FirstOrDefault(w => w.Info.ProcessId == processId) is { } w ? (0, w.Info.Exe) : null;

    public void Close(nint handle)
    {
        Log.Add($"close {handle}");
        _windows.RemoveAll(w => w.Info.Handle == handle);
    }
}

/// <summary>Spaces in memory.</summary>
public sealed class FakeDirectory : ISpaceDirectory
{
    public List<Space> List { get; } = [];
    public HashSet<string> Shared { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Space> Spaces => List;

    public bool IsShared(string exe) => Shared.Contains(exe);

    public void AddRule(string spaceId, WindowRule rule)
    {
        var i = List.FindIndex(s => s.Id == spaceId);
        List[i] = List[i] with { Windows = [.. List[i].Windows, rule] };
    }

    public void Add(string id, int hotkey, params WindowRule[] rules) => List.Add(new Space(id, id, "#22D3EE", hotkey, rules));

    public Dictionary<string, IReadOnlyList<string>> Tabs { get; } = [];

    public IReadOnlyList<string> TabsOf(string spaceId, string ruleId) => Tabs.GetValueOrDefault(ruleId) ?? [];

    public void SetTabs(string spaceId, string ruleId, IReadOnlyList<string> urls) => Tabs[ruleId] = urls;
}
