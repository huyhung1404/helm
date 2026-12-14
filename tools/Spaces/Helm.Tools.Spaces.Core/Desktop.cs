namespace Helm.Tools.Spaces;

/// <summary>
/// A window that has a taskbar button (an app's main window), as Windows shows it now.
/// <paramref name="Exe"/>: the process's file name ("Code.exe"); <paramref name="ExplorerPath"/>: an Explorer window's folder.
/// </summary>
public sealed record WindowInfo(nint Handle, int ProcessId, string Exe, string Class, string Title, bool IsMinimized, string? ExplorerPath = null);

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
}

/// <param name="WasMinimized">It was minimized already: leaving focus gives the button back but leaves it minimized.</param>
public sealed record HiddenWindow(long Handle, int ProcessId, bool WasMinimized);

public sealed record Membership(long Handle, int ProcessId, string Space);
