namespace Helm.General;

/// <summary>
/// General's parts about tool packages (docs/tool-packages.md), given by the platform that loads them: the packages
/// in General → Tools, and their updates in General → Updates. Made once, when General is made.
/// </summary>
public interface IGeneralPackagesPart
{
    /// <summary>General → Tools, under the list: developer mode (a PC); null when this device has none.</summary>
    object? CreateView();

    /// <summary>General → Tools: each package's line and ⋯ menu (versions, remove, develop); null when none.</summary>
    IToolPackages? Packages => null;

    /// <summary>General → Updates: the tools' updates; null when this device has no tool updates.</summary>
    IToolUpdates? Updates => null;
}

/// <summary>The tool packages' updates as General → Updates shows them, beside Helm's own.</summary>
public interface IToolUpdates
{
    /// <summary>One line per packaged tool.</summary>
    IReadOnlyList<ToolUpdateLine> Lines { get; }

    DateTimeOffset? LastChecked { get; }

    /// <summary>Why the last check failed; null when it worked.</summary>
    string? LastError { get; }

    /// <summary>"stable" or "preview": Helm's own channel.</summary>
    string Channel { get; }

    /// <summary>This platform can restart Helm from here (a PC); else new versions start when Helm next opens.</summary>
    bool CanRestart { get; }

    Task CheckAsync();

    Task RestartAsync();

    /// <summary>Installs the version offered for a tool that does not update on its own.</summary>
    Task UpdateNowAsync(string id);

    /// <summary>On: the tool's new versions install on their own. Off: they are offered here.</summary>
    void SetAutoUpdate(string id, bool on);

    /// <summary>After a check, an install or a swap (any thread).</summary>
    event EventHandler? Changed;
}

public enum ToolUpdateKind
{
    NotChecked,
    UpToDate,
    /// <summary>A newer version is out; the tool updates when told.</summary>
    Available,
    WaitsForRestart,
    Problem,
    Development,
}

/// <param name="Id">The tool's id (its menu module's id: General finds its icon by it).</param>
/// <param name="Version">The version running; null when none is.</param>
/// <param name="Target">The version offered or waiting for a restart.</param>
/// <param name="Detail">A sentence for the state; null when the state says it all.</param>
public sealed record ToolUpdateLine(string Id, string Name, string? Version, ToolUpdateKind Kind, string? Target, string? Detail, bool AutoUpdate);

/// <summary>A tool package as General → Tools shows it, in the same list as every other tool.</summary>
/// <param name="Version">The version in use from Helm's next start; null when none is usable.</param>
/// <param name="Running">The version running now; null when it is not loaded.</param>
/// <param name="Versions">Every version kept on the device, newest first.</param>
/// <param name="Removed">The user removed it: it leaves at Helm's next start (Loaded) or has left.</param>
/// <param name="Development">It runs a developer-mode build: what the build is doing; null otherwise.</param>
public sealed record ToolPackageInfo(string Id, string Name, string? Version, string? Running, IReadOnlyList<string> Versions,
    string? Problem, bool Loaded, bool Removed, string? Development);

/// <summary>What General → Tools does with a tool package (its ⋯ menu).</summary>
public interface IToolPackages
{
    IReadOnlyList<ToolPackageInfo> Packages();

    /// <summary>Helm uses this kept version from its next start.</summary>
    void UseVersion(string id, string version);

    /// <summary>Removes the tool (it undoes its set-up outside Helm, leaves at the next start, its data stays); what went wrong, or null.</summary>
    Task<string?> RemoveAsync(string id);

    /// <summary>Undoes a removal: the tool stays, or is installed again.</summary>
    void Restore(string id);

    /// <summary>Developer mode is on this device (a PC).</summary>
    bool CanDevelop { get; }

    /// <summary>Picks the tool's source folder, asks through <paramref name="confirm"/>, builds and runs it; a line saying how it went, null when cancelled.</summary>
    Task<string?> DevelopAsync(string id, string name, Avalonia.Controls.TopLevel top, Func<string, Task<bool>> confirm);

    Task TurnOffDevelopmentAsync(string id);

    /// <summary>Something about the packages changed (any thread).</summary>
    event EventHandler? Changed;
}
