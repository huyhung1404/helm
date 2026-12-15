namespace Helm.Tools.Spaces;

/// <summary>The spaces as the user set them up (synced), and the apps that are never hidden.</summary>
public interface ISpaceDirectory
{
    IReadOnlyList<Space> Spaces { get; }

    /// <summary>The app's windows stay on screen in every space (Slack, music).</summary>
    bool IsShared(string exe);

    /// <summary>Remembers a window of a space by a rule, so it is found again after a restart.</summary>
    void AddRule(string spaceId, WindowRule rule);

    /// <summary>A saved browser window's tabs (synced: the same tabs open on every PC).</summary>
    IReadOnlyList<string> TabsOf(string spaceId, string ruleId);

    /// <summary>Saves a browser window's tabs, and the rule's label ("6 tab · github.com").</summary>
    void SetTabs(string spaceId, string ruleId, IReadOnlyList<string> urls);
}

/// <summary>One open window of a space, for the page and the overlay, with what is new in it.</summary>
public sealed record SpaceWindow(nint Handle, WindowInfo Info, bool IsHidden, int News = 0, NotificationSource Source = NotificationSource.None, string? Note = null);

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

    private readonly WindowNews _news = new();

    /// <summary>
    /// Turn off the notifications of an app whose every window is hidden (a toast would pull the eye to another
    /// project), and back on as soon as one of its windows shows.
    /// </summary>
    public bool MuteHidden
    {
        get => _muteHidden;
        set
        {
            _muteHidden = value;
            UpdateMutes();
            Save();
        }
    }

    private bool _muteHidden = true;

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
        foreach (var m in _state.Muted) _desktop.SetNotificationSetting(m.App, m.Before);
        _state.Muted.Clear();
        foreach (var w in open.Values) _news.Titled(w.Handle, w.Title);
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
        UpdateMutes();
        Save();
        Changed?.Invoke();
    }

    /// <summary>The space of a window (null: none).</summary>
    public string? SpaceOf(nint handle) => _members.GetValueOrDefault(handle);

    /// <summary>The open windows of a space, in z-order.</summary>
    public IReadOnlyList<SpaceWindow> WindowsOf(string spaceId) =>
        _desktop.Windows().Where(w => InSpace(w, spaceId)).Select(w =>
        {
            var (news, source) = _news.Of(w.Handle);
            return new SpaceWindow(w.Handle, w, _hidden.ContainsKey(w.Handle), news, source, _news.NoteOf(w.Handle));
        }).ToList();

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
        if (WindowRules.RuleFor(w, Guid.NewGuid().ToString("N")[..8]) is { } rule)
        {
            var same = space.Windows.FirstOrDefault(r => r.Kind == rule.Kind && string.Equals(r.Match, rule.Match, StringComparison.OrdinalIgnoreCase));
            if (same is null) _directory.AddRule(spaceId, rule);
            Remember(same ?? rule, w);
        }
        else RememberBrowser(spaceId, w);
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
        if (Focused is { } old && old != spaceId) SaveLayout(old);
        _placed.Clear();

        // Hide first, from the bottom of the z-order up, so nothing of the old space flashes over the new one.
        foreach (var w in windows.Reverse())
            if (!StaysOnScreen(w, spaceId) && !_hidden.ContainsKey(w.Handle)) Hide(w);

        var mine = windows.Where(w => InSpace(w, spaceId)).ToList();
        foreach (var w in mine) PlaceFromLayout(spaceId, w);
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
        // A space with nothing open: open its remembered windows again (they join and take their places as they show).
        if (mine.Count == 0) Reopen(spaceId);
        UpdateMutes();
        Save();
    }

    /// <summary>Back to plain Windows: every hidden window gets its button back, the ones Spaces minimized come back.</summary>
    public void Leave()
    {
        if (Focused is { } focused) SaveLayout(focused);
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
        UpdateMutes();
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
        if (TakePendingBrowser(w)) return;
        // Opened by an app of a space (iKame Studio starting Unity): it belongs there, whatever space is in front.
        var byRule = _directory.Spaces.Any(s => s.Windows.Any(r => WindowRules.Matches(r, w)));
        if (!byRule && w.ProcessId != _ownProcess && !_directory.IsShared(w.Exe) && OriginSpace(w) is { } origin)
        {
            Join(origin, w);
            Save();
            Changed?.Invoke();
            return;
        }
        Assign(w, byRuleOnly: Focused is null);
        if (_members.ContainsKey(handle))
        {
            if (Focused is { } focused && _members[handle] == focused) PlaceFromLayout(focused, w);
            Save();
            Changed?.Invoke();
        }
    }

    public void WindowGone(nint handle)
    {
        _news.Gone(handle);
        _state.BrowserRules.Remove(handle);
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
        if (_news.Seen(handle)) Changed?.Invoke();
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
        if (_desktop.Get(handle) is not { } w) return;
        if (_news.Titled(handle, w.Title)) Changed?.Invoke();
        if (_members.ContainsKey(handle)) return;
        Assign(w, byRuleOnly: true);
        if (!_members.ContainsKey(handle)) return;
        if (Focused is not null && _members[handle] != Focused && !_hidden.ContainsKey(handle)) Hide(w);
        else if (Focused is { } focused && _members[handle] == focused) PlaceFromLayout(focused, w);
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
        if (w.ProcessId == _ownProcess || _directory.IsShared(w.Exe)) return;
        if (_members.TryGetValue(w.Handle, out var known))
        {
            // A member from before (kept across a restart, or from a Spaces that did not remember launches yet): learn
            // how it opens, once per window, so the space can open it again after it is closed.
            if (_learned.Add(w.Handle) && SpaceById(known)?.Windows.FirstOrDefault(r => WindowRules.Matches(r, w)) is { } rule) Remember(rule, w);
            return;
        }
        var byRule = _directory.Spaces.FirstOrDefault(s => s.Windows.Any(r => WindowRules.Matches(r, w)));
        if (byRule is not null)
        {
            _members[w.Handle] = byRule.Id;
            Remember(byRule.Windows.First(r => WindowRules.Matches(r, w)), w);
        }
        else if (!byRuleOnly && Focused is not null && Focused != WindowsSpace) Join(Focused, w);
    }

    /// <summary>Puts a new window in a space, remembered by a rule when it can be found again.</summary>
    private void Join(string spaceId, WindowInfo w)
    {
        _members[w.Handle] = spaceId;
        if (WindowRules.RuleFor(w, Guid.NewGuid().ToString("N")[..8]) is { } rule)
        {
            _directory.AddRule(spaceId, rule);
            Remember(rule, w);
        }
        else RememberBrowser(spaceId, w);
    }

    /// <summary>
    /// The space of the app that opened a window: its own process or a parent (a few generations), when that process's
    /// windows are all in one space. The shell (explorer.exe: the Start menu, a double click) and Helm are not origins.
    /// </summary>
    private string? OriginSpace(WindowInfo w)
    {
        var windows = _desktop.Windows();
        var pid = w.ProcessId;
        for (var depth = 0; depth < 6 && pid > 0; depth++)
        {
            if (_desktop.ProcessInfo(pid) is not { } info) return null;
            if (pid == _ownProcess || info.Exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return null;
            var spaces = windows.Where(o => o.ProcessId == pid && o.Handle != w.Handle).Select(o => SpaceOf(o.Handle)).Distinct().ToList();
            if (spaces.Count == 1 && spaces[0] is { } space) return space;
            if (spaces.Count > 1) return null; // the app has windows in several spaces (VS Code): its title will tell
            if (info.Parent == pid) return null;
            pid = info.Parent;
        }
        return null;
    }

    /// <summary>A window flashed its taskbar button (even with no button: Spaces took it away).</summary>
    public void WindowFlashed(nint handle)
    {
        if (_news.Flashed(handle)) Changed?.Invoke();
    }

    /// <summary>
    /// Turns off the notifications of every app whose windows are all hidden now, and back on those that have a
    /// window on screen again (or every one when muting is off). An app the user turned off himself is left alone.
    /// </summary>
    private void UpdateMutes()
    {
        var windows = _desktop.Windows();
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_muteHidden && Focused is not null)
        {
            foreach (var app in windows.GroupBy(w => w.Exe, StringComparer.OrdinalIgnoreCase))
            {
                if (!app.All(w => _hidden.ContainsKey(w.Handle))) continue;
                if (_desktop.NotificationApp(app.First()) is { } key) keep.Add(key);
            }
        }
        foreach (var m in _state.Muted.Where(m => !keep.Contains(m.App)).ToList())
        {
            _desktop.SetNotificationSetting(m.App, m.Before);
            _state.Muted.Remove(m);
        }
        foreach (var key in keep.Where(k => !_state.Muted.Any(m => string.Equals(m.App, k, StringComparison.OrdinalIgnoreCase))))
        {
            var before = _desktop.NotificationSetting(key);
            if (before == 0) continue; // already off by the user
            _state.Muted.Add(new MutedApp(key, before));
            Save(); // before turning it off: a crash right after still turns it back on
            _desktop.SetNotificationSetting(key, 0);
        }
    }

    /// <summary>Apps whose notifications are off because of Spaces.</summary>
    public IReadOnlyList<string> MutedApps => _state.Muted.Select(m => m.App).ToList();

    /// <summary>Members asked once how they open (<see cref="Assign"/>).</summary>
    private readonly HashSet<nint> _learned = [];

    /// <summary>Launches found from a rule alone this session (null: none), so the page does not look again on every refresh.</summary>
    private readonly Dictionary<string, LaunchCommand?> _fromRule = [];

    /// <summary>How a closed window of the space opens: as it was seen opened on this PC, else from its rule alone.</summary>
    private LaunchCommand? LaunchOf(WindowRule rule)
    {
        if (_state.Launches.TryGetValue(rule.Id, out var seen)) return seen;
        if (!_fromRule.TryGetValue(rule.Id, out var guessed)) _fromRule[rule.Id] = guessed = _desktop.LaunchFor(rule, null);
        return guessed;
    }

    /// <summary>Windows placed since the focus began (a window renamed later is not moved again).</summary>
    private readonly HashSet<nint> _placed = [];

    /// <summary>How this window opens on this PC, kept the first time it is seen (paths differ between PCs).</summary>
    private void Remember(WindowRule rule, WindowInfo w)
    {
        if (_state.Launches.ContainsKey(rule.Id)) return;
        if (_desktop.LaunchFor(rule, w) is { } command) _state.Launches[rule.Id] = command;
    }

    /// <summary>A window's key in a layout: its rule (found again after a restart) or its handle (only while open).</summary>
    private string KeyOf(string spaceId, WindowInfo w) =>
        SpaceById(spaceId)?.Windows.FirstOrDefault(r => WindowRules.Matches(r, w)) is { } rule ? rule.Id
        : _state.BrowserRules.TryGetValue(w.Handle, out var browser) ? browser
        : "h:" + (long)w.Handle;

    private string LayoutKey(string spaceId) => _desktop.Screens() + "|" + spaceId;

    /// <summary>Remembers where the space's windows sit now, for this screen set (minimized ones keep their old place).</summary>
    private void SaveLayout(string spaceId)
    {
        var layout = _state.Layouts.GetValueOrDefault(LayoutKey(spaceId)) ?? new SavedLayout();
        var any = false;
        foreach (var w in _desktop.Windows().Where(w => InSpace(w, spaceId) && !w.IsMinimized))
        {
            if (_desktop.PlacementOf(w.Handle) is not { } placement) continue;
            layout.Windows[KeyOf(spaceId, w)] = placement;
            any = true;
        }
        if (!any) return;
        layout.Saved = DateTimeOffset.Now;
        _state.Layouts[LayoutKey(spaceId)] = layout;
    }

    /// <summary>Puts a window where it sat last time on this screen set (once per focus).</summary>
    private void PlaceFromLayout(string spaceId, WindowInfo w)
    {
        if (!_placed.Add(w.Handle)) return;
        if (_state.Layouts.GetValueOrDefault(LayoutKey(spaceId))?.Windows.GetValueOrDefault(KeyOf(spaceId, w)) is { } placement)
            _desktop.Place(w.Handle, placement);
    }

    /// <summary>When the space's layout for this screen set was saved (null: never).</summary>
    public DateTimeOffset? LayoutSaved(string spaceId) => _state.Layouts.GetValueOrDefault(LayoutKey(spaceId))?.Saved;

    /// <summary>The space's remembered windows that are closed now and can be opened again on this PC.</summary>
    public IReadOnlyList<WindowRule> Reopenable(string spaceId)
    {
        if (SpaceById(spaceId) is not { } space) return [];
        var open = _desktop.Windows();
        var openBrowsers = open.Select(w => _state.BrowserRules.GetValueOrDefault(w.Handle)).OfType<string>().ToHashSet();
        return space.Windows.Where(r => r.Kind == AppKind.Browser
                ? !openBrowsers.Contains(r.Id) && _directory.TabsOf(spaceId, r.Id).Count > 0
                : !open.Any(w => WindowRules.Matches(r, w)) && LaunchOf(r) is not null)
            .ToList();
    }

    /// <summary>Opens the space's remembered windows that are closed (as the user, never as administrator).</summary>
    public int Reopen(string spaceId)
    {
        var started = 0;
        foreach (var rule in Reopenable(spaceId))
        {
            if (rule.Kind == AppKind.Browser)
            {
                var urls = _directory.TabsOf(spaceId, rule.Id);
                var command = _state.Launches.TryGetValue(rule.Id, out var browser)
                    ? browser with { Arguments = "--new-window " + string.Join(' ', urls.Select(u => "\"" + u.Replace("\"", "%22") + "\"")) }
                    : _desktop.BrowserWindow(urls);
                if (command is null || !_desktop.Launch(command)) continue;
                // The next browser window that shows is this one.
                _pendingBrowsers.Enqueue((rule.Id, spaceId, DateTimeOffset.Now + PendingBrowserFor));
                started++;
            }
            else if (LaunchOf(rule) is { } launch && _desktop.Launch(launch)) started++;
        }
        return started;
    }

    private static readonly TimeSpan PendingBrowserFor = TimeSpan.FromSeconds(20);
    private readonly Queue<(string Rule, string Space, DateTimeOffset Until)> _pendingBrowsers = new();

    /// <summary>A browser window just reopened by Spaces: it is that saved window of that space.</summary>
    private bool TakePendingBrowser(WindowInfo w)
    {
        if (WindowRules.KindOf(w.Exe) != AppKind.Browser) return false;
        while (_pendingBrowsers.TryDequeue(out var pending))
        {
            if (pending.Until < DateTimeOffset.Now || SpaceById(pending.Space) is null) continue;
            _members[w.Handle] = pending.Space;
            _state.BrowserRules[w.Handle] = pending.Rule;
            if (Focused is { } focused && focused != pending.Space && !_hidden.ContainsKey(w.Handle)) Hide(w);
            else if (Focused == pending.Space) PlaceFromLayout(pending.Space, w);
            Save();
            Changed?.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>A browser window put in a space becomes a saved window of it (its tabs come from the Helm extension).</summary>
    private void RememberBrowser(string spaceId, WindowInfo w)
    {
        if (WindowRules.KindOf(w.Exe) != AppKind.Browser || _state.BrowserRules.ContainsKey(w.Handle)) return;
        var rule = new WindowRule(Guid.NewGuid().ToString("N")[..8], AppKind.Browser, WindowRules.AppName(w.Exe), "cửa sổ trình duyệt", null);
        _directory.AddRule(spaceId, rule);
        _state.BrowserRules[w.Handle] = rule.Id;
        Remember(rule, w); // this PC's browser (Edge, Chrome…), to open the window again with it
    }

    private readonly Dictionary<string, string> _lastTabs = [];

    /// <summary>
    /// The Helm browser extension told what every browser window holds: the saved windows of the spaces take their
    /// tabs. A window is known by the title of its tab in front (the start of the window's own title).
    /// </summary>
    public void BrowserReport(IReadOnlyList<BrowserWindow> windows)
    {
        foreach (var w in _desktop.Windows().Where(w => WindowRules.KindOf(w.Exe) == AppKind.Browser))
        {
            if (!_state.BrowserRules.TryGetValue(w.Handle, out var ruleId) || SpaceOf(w.Handle) is not { } space) continue;
            var report = windows.Where(b => b.ActiveTitle.Length > 0 && w.Title.StartsWith(b.ActiveTitle, StringComparison.Ordinal)
                    && (b.Exe is null || b.Exe.Equals(w.Exe, StringComparison.OrdinalIgnoreCase)))
                .MaxBy(b => b.ActiveTitle.Length);
            if (report is null || report.Urls.Count == 0) continue;
            var joined = string.Join('\n', report.Urls);
            if (_lastTabs.GetValueOrDefault(ruleId) == joined) continue;
            _lastTabs[ruleId] = joined;
            _directory.SetTabs(space, ruleId, report.Urls);
        }
    }

    /// <summary>
    /// Claude Code working in <paramref name="cwd"/> asks something or finished (<paramref name="note"/>), or works again
    /// (null). The note goes on the VS Code window that has that folder open.
    /// </summary>
    public void ClaudeEvent(string cwd, string? note)
    {
        if (WindowForFolder(cwd) is not { } handle) return;
        if (_news.Claude(handle, note)) Changed?.Invoke();
    }

    /// <summary>The VS Code window working in a folder: by the folders it opens, else by its title's folder name.</summary>
    private nint? WindowForFolder(string cwd)
    {
        var folder = cwd.TrimEnd('\\', '/');
        nint? best = null;
        var bestLength = -1;
        foreach (var w in _desktop.Windows().Where(w => WindowRules.KindOf(w.Exe) == AppKind.VsCode))
        {
            var space = SpaceOf(w.Handle);
            var rule = space is null ? null : SpaceById(space)?.Windows.FirstOrDefault(r => WindowRules.Matches(r, w));
            if (rule is not null && _state.Launches.GetValueOrDefault(rule.Id) is { } launch)
                foreach (var root in _desktop.ProjectFolders(launch))
                {
                    var r = root.TrimEnd('\\', '/');
                    var inside = folder.Equals(r, StringComparison.OrdinalIgnoreCase)
                        || folder.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        || folder.StartsWith(r + '/', StringComparison.OrdinalIgnoreCase);
                    if (inside && r.Length > bestLength)
                    {
                        best = w.Handle;
                        bestLength = r.Length;
                    }
                }
            if (bestLength < 0 && WindowRules.KeyOf(w) is { } key && string.Equals(key, Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase))
                best = w.Handle;
        }
        return best;
    }

    /// <summary>Closes every window of the space (its layout saved first); apps may ask to save their work.</summary>
    public void CloseAll(string spaceId)
    {
        if (spaceId == WindowsSpace) return;
        SaveLayout(spaceId);
        foreach (var w in _desktop.Windows().Where(w => InSpace(w, spaceId))) _desktop.Close(w.Handle);
        Save();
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
