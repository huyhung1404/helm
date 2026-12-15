namespace Helm.Tools.Spaces;

/// <summary>
/// A window that has a taskbar button (an app's main window), as Windows shows it now.
/// <paramref name="Exe"/>: the process's file name ("Code.exe"); <paramref name="ExplorerPath"/>: an Explorer window's folder.
/// </summary>
public sealed record WindowInfo(nint Handle, int ProcessId, string Exe, string Class, string Title, bool IsMinimized, string? ExplorerPath = null);

/// <summary>Where a window sits when it is not minimized (screen pixels), and whether it is maximized there.</summary>
public sealed record Placement(int Left, int Top, int Right, int Bottom, bool Maximized);

/// <summary>How a window is opened again on this PC: a program and its arguments.</summary>
public sealed record LaunchCommand(string File, string Arguments, string? WorkingDirectory = null);

/// <summary>
/// The desktop as Spaces needs it. The real one is Win32 (the tool's Windows project); tests use a fake one, so the
/// logic never touches real windows.
/// </summary>
public interface IDesktop
{
    /// <summary>Every window with a taskbar button now (also the ones Spaces took the button from), in z-order.</summary>
    IReadOnlyList<WindowInfo> Windows();

    /// <summary>One window as it is now (null: gone).</summary>
    WindowInfo? Get(nint handle);

    /// <summary>Minimizes without activating anything.</summary>
    void Minimize(nint handle);

    /// <summary>Restores a minimized window without activating it.</summary>
    void Restore(nint handle);

    /// <summary>Takes the window's taskbar button away (the window stays as it is).</summary>
    void RemoveTaskbarButton(nint handle);

    /// <summary>Gives the window its taskbar button back.</summary>
    void AddTaskbarButton(nint handle);

    /// <summary>Brings the window to the front with the keyboard; false when Windows refused.</summary>
    bool Activate(nint handle);

    nint Foreground();

    /// <summary>Where the window sits (its normal place, and whether it is maximized); null when gone.</summary>
    Placement? PlacementOf(nint handle);

    /// <summary>Puts the window there without activating it; a minimized window stays minimized and comes back there.</summary>
    void Place(nint handle, Placement placement);

    /// <summary>This PC's screens now, as a key ("0,0,2560,1440@144;2560,0,1920,1080@96"): a layout is kept per key.</summary>
    string Screens();

    /// <summary>
    /// How to open this window again on this PC (VS Code's folder, Unity's project…); null when it cannot be. Without a
    /// window (it is closed and was never seen open here) from the rule alone: the app where it is usually installed.
    /// </summary>
    LaunchCommand? LaunchFor(WindowRule rule, WindowInfo? window);

    /// <summary>Starts a program as the user (never as administrator); false when it could not start.</summary>
    bool Launch(LaunchCommand command);

    /// <summary>Asks the window to close (as its close button would: the app may ask to save).</summary>
    void Close(nint handle);

    /// <summary>The app's name in Windows' notification settings (its AppUserModelID); null when it has none there.</summary>
    string? NotificationApp(WindowInfo window);

    /// <summary>The app's "notifications on" setting as stored (null: never set, which means on; 0: off).</summary>
    int? NotificationSetting(string app);

    /// <summary>Stores the app's "notifications on" setting (null: removes it, back to Windows' default).</summary>
    void SetNotificationSetting(string app, int? value);

    /// <summary>The folders a VS Code window works in, from how it opens (a folder, or the folders of a .code-workspace).</summary>
    IReadOnlyList<string> ProjectFolders(LaunchCommand command);

    /// <summary>How to open a browser window with these tabs on this PC (null: no browser found).</summary>
    LaunchCommand? BrowserWindow(IReadOnlyList<string> urls);

    /// <summary>A process's parent and exe file name (null: gone).</summary>
    (int Parent, string Exe)? ProcessInfo(int processId);
}

/// <summary>The screens a layout was saved for, in words.</summary>
public static class ScreenSet
{
    /// <summary>"2 màn hình (2560×1440 + 1920×1080)" from a <see cref="IDesktop.Screens"/> key.</summary>
    public static string Describe(string key)
    {
        var sizes = key.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(m =>
        {
            var p = m.Split('@')[0].Split(',');
            return p.Length == 4 ? $"{p[2]}×{p[3]}" : m;
        }).ToList();
        return sizes.Count switch
        {
            0 => "màn hình này",
            1 => $"1 màn hình ({sizes[0]})",
            _ => $"{sizes.Count} màn hình ({string.Join(" + ", sizes)})",
        };
    }
}

/// <summary>What Spaces keeps on this PC between runs (not synced: window handles mean nothing on another PC).</summary>
public sealed class SpacesLocalState
{
    /// <summary>The focused space (null: plain Windows).</summary>
    public string? Focused { get; set; }

    /// <summary>Windows Spaces hid: they get their button back after a crash too.</summary>
    public List<HiddenWindow> Hidden { get; set; } = [];

    /// <summary>Which space each window is in (by handle + process, checked on load).</summary>
    public List<Membership> Members { get; set; } = [];

    /// <summary>The window last in front in each space.</summary>
    public Dictionary<string, long> LastActive { get; set; } = [];

    /// <summary>How each remembered window (by rule id) opens on this PC: paths differ between PCs.</summary>
    public Dictionary<string, LaunchCommand> Launches { get; set; } = [];

    /// <summary>Where each space's windows sat, per screen set: "&lt;screens&gt;|&lt;space&gt;".</summary>
    public Dictionary<string, SavedLayout> Layouts { get; set; } = [];

    /// <summary>Apps whose notifications Spaces turned off, with the setting they had: put back after a crash too.</summary>
    public List<MutedApp> Muted { get; set; } = [];

    /// <summary>Which saved browser window (rule id) each open browser window is (by handle).</summary>
    public Dictionary<long, string> BrowserRules { get; set; } = [];
}

/// <summary>One browser window as the Helm extension sees it: its tabs, and the title of the tab in front.</summary>
/// <param name="Exe">The browser the report came from ("msedge.exe", "browser.exe" for Cốc Cốc); null: any browser.</param>
public sealed record BrowserWindow(string ActiveTitle, IReadOnlyList<string> Urls, string? Exe = null);

/// <param name="Before">The app's setting before Spaces turned it off (null: not set).</param>
public sealed record MutedApp(string App, int? Before);

/// <summary>A space's windows' places on one screen set: by rule id, or "h:&lt;handle&gt;" for a window kept only while open.</summary>
public sealed class SavedLayout
{
    public DateTimeOffset Saved { get; set; }
    public Dictionary<string, Placement> Windows { get; set; } = [];
}

/// <param name="WasMinimized">It was minimized already: leaving focus gives the button back but leaves it minimized.</param>
public sealed record HiddenWindow(long Handle, int ProcessId, bool WasMinimized);

public sealed record Membership(long Handle, int ProcessId, string Space);
