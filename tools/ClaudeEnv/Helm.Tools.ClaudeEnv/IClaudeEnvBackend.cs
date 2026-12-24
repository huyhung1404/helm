namespace Helm.Tools.ClaudeEnv;

/// <summary>What is started again after a switch.</summary>
public enum RestartMode
{
    /// <summary>Nothing: running sessions take the change from their next message.</summary>
    None,

    /// <summary>The project's Claude sessions, always.</summary>
    Sessions,

    /// <summary>The project's VS Code window (closed and opened again), always.</summary>
    VsCode,
}

/// <param name="ProfileId">Null: the project follows the PC.</param>
/// <param name="Sessions">Running in any of its folders.</param>
public sealed record ProjectState(string Folder, string Name, string? ProfileId, int Sessions, bool VsCodeOpen, RestartMode Restart)
{
    /// <summary>The folders that change together, this one first; empty for a project on its own.</summary>
    public IReadOnlyList<MemberState> Members { get; init; } = [];

    /// <summary>
    /// A group the user made: <see cref="Folder"/> is its id, and <see cref="Members"/> are its projects (each with its own
    /// worktrees), not folders.
    /// </summary>
    public bool IsMade { get; init; }

    /// <summary>How many of them use something else than the project's own folder.</summary>
    public int Different => Members.Count(m => m.ProfileId != ProfileId);
}

/// <summary>A folder of a group: a repository, or a branch checked out in a worktree.</summary>
public sealed record MemberState(string Folder, string Name, string? ProfileId, int Sessions, bool VsCodeOpen);

/// <param name="Projects">Those running now first, then the ones used last.</param>
public sealed record ClaudeEnvState(string PcProfileId, IReadOnlyList<EnvProfile> Profiles, IReadOnlyList<ProjectState> Projects);

/// <summary>What the page works on: this PC's Claude settings and windows, or made-up ones (Gallery, tests).</summary>
public interface IClaudeEnvBackend
{
    event Action? Changed;

    ClaudeEnvState State { get; }

    /// <summary>
    /// Writes the settings, then restarts what <paramref name="restart"/> asks for. <paramref name="folder"/> null: the
    /// whole PC. A group's folder switches every folder in it, unless <paramref name="onlyThis"/>. Each step is told as it starts; the answer says what was done. Throws with a readable message.
    /// </summary>
    Task<string> SwitchAsync(string? folder, string? profileId, RestartMode restart, Action<string> step, CancellationToken ct, bool onlyThis = false);

    /// <summary>Adds a profile, or changes the one with that id.</summary>
    /// <returns>What went wrong (the files that use it are written again), or null.</returns>
    Task<string?> SaveProfileAsync(EnvProfile profile);

    /// <summary>Projects on it follow the PC again. The answer as for saving.</summary>
    Task<string?> DeleteProfileAsync(string id);

    void AddProject(string folder);

    /// <summary>
    /// Makes a group of projects, or changes the one with that id. A project is in one group at most: it leaves the one it
    /// was in. No project's profile changes.
    /// </summary>
    Task SaveGroupAsync(string? id, string name, IReadOnlyList<string> projects);

    /// <summary>The projects stand on their own again, on the profiles they have.</summary>
    Task DeleteGroupAsync(string id);

    /// <summary>Keeps <see cref="State"/> up to date while the page is open.</summary>
    IDisposable Watch();
}
