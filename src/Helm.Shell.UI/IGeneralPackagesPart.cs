namespace Helm.General;

/// <summary>
/// General's parts about tool packages (docs/tool-packages.md), given by the platform that loads them: the packages
/// in General → Tools, and their updates in General → Updates. Made once, when General is made.
/// </summary>
public interface IGeneralPackagesPart
{
    /// <summary>General → Tools: the packages on this device (versions, rollback, developer mode); null when none.</summary>
    object? CreateView();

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
