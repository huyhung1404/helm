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

    /// <summary>After a check, an install or a swap (any thread).</summary>
    event EventHandler? Changed;
}

/// <param name="Line">"Version 0.3.0 · up to date", "Version 0.4.0 installed: restart Helm to add it."</param>
/// <param name="WaitsForRestart">Installed, runs once Helm restarts.</param>
/// <param name="IsProblem">Shown in red: an update that failed, a tool with no usable version.</param>
public sealed record ToolUpdateLine(string Name, string Line, bool WaitsForRestart, bool IsProblem);
