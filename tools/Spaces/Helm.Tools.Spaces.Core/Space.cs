namespace Helm.Tools.Spaces;

/// <summary>What kind of app a window belongs to: it decides how the window is found again and reopened.</summary>
public enum AppKind
{
    VsCode,
    Unity,
    Explorer,
    Browser,
    Terminal,
    Chat,
    Other,
}

/// <summary>Where a window's notification count comes from (Windows has no per-window count).</summary>
public enum NotificationSource
{
    None,

    /// <summary>The window flashed its taskbar button (shell hook).</summary>
    Flash,

    /// <summary>A number in the title: "(3) Inbox", "199 new items".</summary>
    Title,

    /// <summary>Claude Code in this VS Code window finished or asks something (Workspace's hooks).</summary>
    Claude,

    /// <summary>A Windows toast from the window's app.</summary>
    Toast,
}

/// <summary>
/// How a space finds one of its windows again after a restart, and how it opens it when it is not running:
/// <paramref name="Match"/> is what the title must hold (a VS Code folder, a Unity project, an Explorer path),
/// <paramref name="Launch"/> the command line that opens it (null: only gathered when already open).
/// </summary>
public sealed record WindowRule(string Id, AppKind Kind, string App, string Match, string? Launch);

/// <summary>
/// A space: one project's windows. Synced between PCs; where the windows sit is per PC (<see cref="ScreenLayout"/>).
/// <paramref name="Icon"/>: the picture that stands for it (a Fluent icon name, "Phone", "Games").
/// </summary>
public sealed record Space(string Id, string Name, string Color, int Hotkey, IReadOnlyList<WindowRule> Windows, string Icon = "Folder");

/// <summary>A space's state on this PC.</summary>
public enum SpaceState
{
    /// <summary>None of its windows is open.</summary>
    Closed,

    /// <summary>Some of its windows are open, hidden or behind.</summary>
    Running,

    /// <summary>On screen; every window outside it is hidden.</summary>
    Focused,
}

/// <summary>One window of a space as it is now on this PC.</summary>
/// <param name="Handle">The open window (0: not open, or a demo).</param>
public sealed record WindowNow(WindowRule Rule, string? Title, int Notifications = 0, NotificationSource Source = NotificationSource.None, string? Note = null, nint Handle = 0)
{
    public bool IsOpen => Title is not null;
}

/// <summary>
/// Where a space's windows sit on one set of screens: a PC with 2 screens and the same PC with only the laptop screen
/// keep two layouts. <paramref name="Screens"/> says which ("2560×1440 + 1920×1080").
/// </summary>
public sealed record ScreenLayout(string Machine, string Screens, DateTimeOffset Saved, bool IsThisPc, bool IsCurrent);

/// <summary>A window open now that belongs to no space (opened while no space was focused).</summary>
public sealed record LooseWindow(AppKind Kind, string App, string Title, nint Handle = 0, string Exe = "");
