namespace Helm.Tools.Spaces.Tests;

/// <summary>A desktop of made-up windows: what Spaces did to each is recorded, no real window is touched.</summary>
public sealed class FakeDesktop : IDesktop
{
    private readonly List<FakeWindow> _windows = [];

    public sealed class FakeWindow
    {
        public required WindowInfo Info { get; set; }
        public bool HasButton { get; set; } = true;
    }

    public List<string> Log { get; } = [];
    public nint Front { get; set; }

    public nint Open(string exe, string title, int pid = 100, bool minimized = false, string cls = "Win", string? path = null)
    {
        var handle = (nint)(1000 + _windows.Count);
        _windows.Insert(0, new FakeWindow { Info = new WindowInfo(handle, pid, exe, cls, title, minimized, path) });
        return handle;
    }

    public void Close(nint handle) => _windows.RemoveAll(w => w.Info.Handle == handle);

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
}
