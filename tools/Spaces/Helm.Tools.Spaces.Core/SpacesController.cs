namespace Helm.Tools.Spaces;

/// <summary>The spaces as the user set them up (synced), and the apps that are never hidden.</summary>
public interface ISpaceDirectory
{
    IReadOnlyList<Space> Spaces { get; }

    /// <summary>The app's windows stay on screen in every space (Slack, music).</summary>
    bool IsShared(string exe);

    /// <summary>Remembers a window of a space by a rule, so it is found again after a restart.</summary>
    void AddRule(string spaceId, WindowRule rule);
}

/// <summary>One open window of a space, for the page and the overlay.</summary>
public sealed record SpaceWindow(nint Handle, WindowInfo Info, bool IsHidden);

/// <summary>
/// Spaces' logic: which space each open window is in, and what focusing a space does to every window. Focusing a
/// space restores its windows and hides every other one (minimized, taskbar button taken away), windows in no space
/// included; shared apps and Helm stay. Leaving focus gives every hidden window back as it was. Not thread-safe: the
/// engine calls it from one thread.
/// </summary>
public sealed class SpacesController
{
    private readonly IDesktop _desktop;
    private readonly ISpaceDirectory _directory;
    private readonly Action<SpacesLocalState> _save;
    private readonly SpacesLocalState _state;
    private readonly int _ownProcess;
    private readonly Dictionary<nint, string> _members = [];
    private readonly Dictionary<nint, HiddenWindow> _hidden = [];

    /// <summary>Spaces is moving windows: what Windows activates meanwhile is not the user's doing.</summary>
    private bool _busy;

    public SpacesController(IDesktop desktop, ISpaceDirectory directory, SpacesLocalState state, Action<SpacesLocalState> save, int ownProcess)
    {
        _desktop = desktop;
        _directory = directory;
        _state = state;
        _save = save;
        _ownProcess = ownProcess;
    }

    /// <summary>
    /// The built-in space of every window in no space ("Windows"): focusing it hides the spaces' windows and gives the
    /// screen back to everything else.
    /// </summary>
    public const string WindowsSpace = "*windows";

    public string? Focused { get; private set; }

    /// <summary>Something the page or the overlay shows changed.</summary>
    public event Action? Changed;

    /// <summary>
    /// After a start (or a crash): every window Spaces hid gets its taskbar button back, the memberships of windows
    /// still open are kept, and open windows are matched to the spaces' rules. Spaces starts unfocused.
    /// </summary>
    public void Recover()
    {
        var open = _desktop.Windows().ToDictionary(w => w.Handle);
        foreach (var h in _state.Hidden)
        {
            var handle = (nint)h.Handle;
            if (open.TryGetValue(handle, out var w) && w.ProcessId == h.ProcessId) _desktop.AddTaskbarButton(handle);
        }
        _state.Hidden.Clear();
        foreach (var m in _state.Members)
        {
            var handle = (nint)m.Handle;
            if (open.TryGetValue(handle, out var w) && w.ProcessId == m.ProcessId && SpaceById(m.Space) is not null) _members[handle] = m.Space;
        }
        Focused = null;
        _state.Focused = null;
        foreach (var w in open.Values) Assign(w, byRuleOnly: true);
        Save();
        Changed?.Invoke();
    }

    /// <summary>How many windows Spaces hides now.</summary>
    public int HiddenCount => _hidden.Count;

    /// <summary>
    /// The spaces changed (an edit here, a sync from another PC): windows of a deleted space leave it (the focused one
    /// deleted: back to plain Windows), open windows are matched to the rules again.
    /// </summary>
    public void Refresh()
    {
        foreach (var (handle, space) in _members.ToList())
            if (SpaceById(space) is null) _members.Remove(handle);
        if (Focused is not null && SpaceById(Focused) is null)
        {
            Leave();
            return;
        }
        foreach (var w in _desktop.Windows()) Assign(w, byRuleOnly: true);
        // An app just made "always shown" comes back at once.
        foreach (var handle in _hidden.Keys.ToList())
            if (_desktop.Get(handle) is { } w && _directory.IsShared(w.Exe)) Unhide(handle, restore: !_hidden[handle].WasMinimized);
        Save();
        Changed?.Invoke();
    }

    /// <summary>The space of a window (null: none).</summary>
    public string? SpaceOf(nint handle) => _members.GetValueOrDefault(handle);

    /// <summary>The open windows of a space, in z-order.</summary>
    public IReadOnlyList<SpaceWindow> WindowsOf(string spaceId) =>
        _desktop.Windows().Where(w => InSpace(w, spaceId)).Select(w => new SpaceWindow(w.Handle, w, _hidden.ContainsKey(w.Handle))).ToList();

    /// <summary>Open windows in no space (Helm's own and shared apps left out).</summary>
    public IReadOnlyList<WindowInfo> LooseWindows() =>
        _desktop.Windows().Where(w => w.ProcessId != _ownProcess && SpaceOf(w.Handle) is null && !_directory.IsShared(w.Exe)).ToList();

    /// <summary>Puts an open window in a space (and remembers it by a rule when it can be found again).</summary>
    public void AddWindow(string spaceId, nint handle)
    {
        // Put "in Windows" = in no space.
        if (spaceId == WindowsSpace)
        {
            RemoveWindow(handle);
            return;
        }
        if (_desktop.Get(handle) is not { } w || SpaceById(spaceId) is not { } space) return;
        _members[handle] = spaceId;
        if (WindowRules.RuleFor(w, Guid.NewGuid().ToString("N")[..8]) is { } rule && !space.Windows.Any(r => r.Kind == rule.Kind && string.Equals(r.Match, rule.Match, StringComparison.OrdinalIgnoreCase)))
            _directory.AddRule(spaceId, rule);
        // A window put in a space that is not on screen goes away with it.
        if (Focused is not null && Focused != spaceId && !_hidden.ContainsKey(handle)) Hide(w);
        Save();
        Changed?.Invoke();
    }

    /// <summary>Takes a window out of its space (it stays open, and on screen when it was hidden).</summary>
    public void RemoveWindow(nint handle)
    {
        if (!_members.Remove(handle)) return;
        if (_hidden.ContainsKey(handle)) Unhide(handle, restore: true);
        Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Shows the space: its windows come back (restored, without taking the keyboard), the one last in front gets the
    /// keyboard, every other window is hidden. Shared apps and Helm stay.
    /// </summary>
    public void Focus(string spaceId)
    {
        if (SpaceById(spaceId) is null) return;
        _busy = true;
        try
        {
            FocusCore(spaceId);
        }
        finally
        {
            _busy = false;
        }
        Changed?.Invoke();
    }

    private void FocusCore(string spaceId)
    {
        var windows = _desktop.Windows();
        foreach (var w in windows) Assign(w, byRuleOnly: true);

        // Hide first, from the bottom of the z-order up, so nothing of the old space flashes over the new one.
        foreach (var w in windows.Reverse())
            if (!StaysOnScreen(w, spaceId) && !_hidden.ContainsKey(w.Handle)) Hide(w);

        var mine = windows.Where(w => InSpace(w, spaceId)).ToList();
        foreach (var w in mine.AsEnumerable().Reverse())
        {
            if (_hidden.ContainsKey(w.Handle)) Unhide(w.Handle, restore: true);
            else if (w.IsMinimized) _desktop.Restore(w.Handle);
        }

        Focused = spaceId;
        _state.Focused = spaceId;
        var front = _state.LastActive.TryGetValue(spaceId, out var last) && mine.Any(w => w.Handle == (nint)last) ? (nint)last
            : mine.FirstOrDefault()?.Handle ?? 0;
        if (front != 0) _desktop.Activate(front);
        Save();
    }

    /// <summary>Back to plain Windows: every hidden window gets its button back, the ones Spaces minimized come back.</summary>
    public void Leave()
    {
        _busy = true;
        try
        {
            foreach (var handle in _hidden.Keys.ToList()) Unhide(handle, restore: !_hidden[handle].WasMinimized);
        }
        finally
        {
            _busy = false;
        }
        Focused = null;
        _state.Focused = null;
        Save();
        Changed?.Invoke();
    }

    /// <summary>The space with that hotkey: focuses it, or leaves focus when it is the focused one.</summary>
    public void Hotkey(int number)
    {
        if (number == 0)
        {
            Leave();
            return;
        }
        if (_directory.Spaces.FirstOrDefault(s => s.Hotkey == number) is not { } space) return;
        if (Focused == space.Id) Leave();
        else Focus(space.Id);
    }

    /// <summary>
    /// A new window showed. While a space is focused it joins it (or the space whose rule it matches); with no focus it
    /// joins a space only by a rule.
    /// </summary>
    public void WindowShown(nint handle)
    {
        if (_desktop.Get(handle) is not { } w || _members.ContainsKey(handle) || _hidden.ContainsKey(handle)) return;
        Assign(w, byRuleOnly: Focused is null);
        if (_members.ContainsKey(handle))
        {
            Save();
            Changed?.Invoke();
        }
    }

    public void WindowGone(nint handle)
    {
        var changed = _members.Remove(handle) | _hidden.Remove(handle);
        if (!changed) return;
        Save();
        Changed?.Invoke();
    }

    /// <summary>
    /// A window came to the front. One of another space that Spaces hid (Alt+Tab, a click on a notification) switches
    /// to its space; a window of the focused space is remembered as the one to bring back next time.
    /// </summary>
    public void WindowActivated(nint handle)
    {
        if (_busy) return;
        if (SpaceOf(handle) is null && Focused is not null && Focused != WindowsSpace && _hidden.ContainsKey(handle))
        {
            _state.LastActive[WindowsSpace] = handle;
            Focus(WindowsSpace);
            return;
        }
        if (SpaceOf(handle) is not { } space) return;
        if (Focused is not null && space != Focused && _hidden.ContainsKey(handle))
        {
            _state.LastActive[space] = handle;
            Focus(space);
            return;
        }
        if (_state.LastActive.GetValueOrDefault(space) != handle)
        {
            _state.LastActive[space] = handle;
            Save();
        }
    }

    /// <summary>A window's title changed: a window in no space may now match a rule (VS Code opened a folder).</summary>
    public void WindowRenamed(nint handle)
    {
        if (_members.ContainsKey(handle) || _desktop.Get(handle) is not { } w) return;
        Assign(w, byRuleOnly: true);
        if (!_members.ContainsKey(handle)) return;
        if (Focused is not null && _members[handle] != Focused && !_hidden.ContainsKey(handle)) Hide(w);
        Save();
        Changed?.Invoke();
    }

    private bool StaysOnScreen(WindowInfo w, string spaceId) =>
        w.ProcessId == _ownProcess || _directory.IsShared(w.Exe)
        || (spaceId == WindowsSpace ? SpaceOf(w.Handle) is null : SpaceOf(w.Handle) == spaceId);

    /// <summary>The windows that belong to a space now: its members, or for "Windows" every window in no space.</summary>
    private bool InSpace(WindowInfo w, string spaceId) =>
        spaceId == WindowsSpace ? SpaceOf(w.Handle) is null && w.ProcessId != _ownProcess && !_directory.IsShared(w.Exe) : SpaceOf(w.Handle) == spaceId;

    private void Assign(WindowInfo w, bool byRuleOnly)
    {
        if (w.ProcessId == _ownProcess || _members.ContainsKey(w.Handle) || _directory.IsShared(w.Exe)) return;
        var byRule = _directory.Spaces.FirstOrDefault(s => s.Windows.Any(r => WindowRules.Matches(r, w)));
        if (byRule is not null) _members[w.Handle] = byRule.Id;
        else if (!byRuleOnly && Focused is not null && Focused != WindowsSpace)
        {
            _members[w.Handle] = Focused;
            if (WindowRules.RuleFor(w, Guid.NewGuid().ToString("N")[..8]) is { } rule) _directory.AddRule(Focused, rule);
        }
    }

    private void Hide(WindowInfo w)
    {
        _hidden[w.Handle] = new HiddenWindow(w.Handle, w.ProcessId, w.IsMinimized);
        // Saved before touching the window: a crash right after still gives the button back.
        Save();
        if (!w.IsMinimized) _desktop.Minimize(w.Handle);
        _desktop.RemoveTaskbarButton(w.Handle);
    }

    private void Unhide(nint handle, bool restore)
    {
        _hidden.Remove(handle);
        _desktop.AddTaskbarButton(handle);
        if (restore) _desktop.Restore(handle);
    }

    private Space? SpaceById(string id) =>
        id == WindowsSpace ? new Space(WindowsSpace, "Windows", "#94A3B8", 0, [], "Window") : _directory.Spaces.FirstOrDefault(s => s.Id == id);

    private void Save()
    {
        _state.Hidden = [.. _hidden.Values];
        var open = _desktop.Windows().ToDictionary(w => w.Handle, w => w.ProcessId);
        _state.Members = [.. _members.Where(m => open.ContainsKey(m.Key)).Select(m => new Membership(m.Key, open[m.Key], m.Value))];
        _save(_state);
    }
}
