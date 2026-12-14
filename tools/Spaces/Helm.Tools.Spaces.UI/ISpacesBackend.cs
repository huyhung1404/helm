using Avalonia.Media;

namespace Helm.Tools.Spaces;

/// <summary>A space's settings as the editor changes them.</summary>
public sealed record SpaceDraft(string Name, string Color, string Icon, int Hotkey);

/// <summary>
/// What the page, the editor and the overlay need from Spaces: the real one runs the engine (the tool's Windows
/// project), the Gallery uses <see cref="DemoSpacesBackend"/>. <see cref="Changed"/> is raised on the UI thread.
/// </summary>
public interface ISpacesBackend
{
    /// <summary>Every space, the focused one first, with its windows and their news.</summary>
    IReadOnlyList<SpaceCard> Cards();

    IReadOnlyList<SharedApp> Shared();

    /// <summary>
    /// The built-in "Windows" space: every open window in no space. Focusing it hides the spaces' windows; it cannot be
    /// edited or deleted.
    /// </summary>
    SpaceCard WindowsCard();

    /// <summary>Apps of every open window (in a space or not) that could be made "always shown".</summary>
    IReadOnlyList<SharedApp> SharedCandidates();

    /// <summary>Open windows in no space.</summary>
    IReadOnlyList<LooseWindow> Loose();

    /// <summary>Something the page should say (hotkeys another app holds), or null.</summary>
    string? Problem { get; }

    /// <summary>How many windows the focused space hides.</summary>
    int HiddenCount { get; }

    event Action? Changed;

    void Focus(string spaceId);

    void Leave();

    /// <summary>Makes a new space and returns its id.</summary>
    string Create(SpaceDraft draft);

    void Update(string spaceId, SpaceDraft draft);

    void Delete(string spaceId);

    /// <summary>Opens the space's remembered windows that are closed now (VS Code, Unity, Explorer), as the user.</summary>
    void Reopen(string spaceId);

    /// <summary>Closes every window of the space (its layout saved first); apps may ask to save.</summary>
    void CloseAll(string spaceId);

    /// <summary>Puts an open window in a space.</summary>
    void AddWindow(string spaceId, nint handle);

    /// <summary>Takes a window out of its space: by rule (and its open window), or by handle when it has no rule.</summary>
    void RemoveWindow(string spaceId, string ruleId, nint handle);

    /// <summary>A picture of the user's own for the space (any image: it is cropped square and made small).</summary>
    Task SetAvatarAsync(string spaceId, byte[] png);

    void ClearAvatar(string spaceId);

    void AddShared(string exe);

    void RemoveShared(string exe);

    /// <summary>
    /// Writes every space (with its picture), the always-shown apps and which open window is in which space to a JSON
    /// file, to carry them to another Helm (from developer mode's test data to the real one). Returns a summary.
    /// </summary>
    Task<string> ExportAsync(Stream destination);

    /// <summary>Reads such a file: spaces with a name already here are left as they are. Returns a summary.</summary>
    Task<string> ImportAsync(Stream source);

    /// <summary>Notifications of apps whose windows are all hidden are turned off while a space is in front.</summary>
    bool MuteHidden { get; set; }

    /// <summary>The keys held with a space's number (<see cref="HotkeyStyles"/>).</summary>
    string HotkeyStyle { get; set; }

    /// <summary>The overlay shows at the screen's edge.</summary>
    bool ShowOverlay { get; set; }

    /// <summary>The screen the overlay sits on: 0 the main one, 1… the others from left to right.</summary>
    int OverlayScreen { get; set; }

    /// <summary>Claude Code tells Spaces when it asks something or finished (hooks in Claude's settings).</summary>
    bool ClaudeHooks { get; set; }

    /// <summary>The browser extension's folder (load it once with "Load unpacked"), or null.</summary>
    string? ExtensionFolder { get; }

    /// <summary>When the browser extension last told what the windows hold (null: never since Helm started).</summary>
    DateTimeOffset? ExtensionSeen { get; }

    /// <summary>Opens a folder in Explorer.</summary>
    void OpenFolder(string folder);

    /// <summary>The picture of a space (null: none, or not downloaded yet).</summary>
    IImage? AvatarOf(string spaceId);
}
