namespace Helm.Tools.Keyboard;

public enum KeyboardInstallState
{
    /// <summary>This build carries no input method (a developer build of the tool).</summary>
    NotBundled,
    NotInstalled,
    /// <summary>Installed, but not this version's shell or core.</summary>
    Outdated,
    Installed,
}

/// <param name="OldVersionsInUse">Folders of older versions left in Program Files (the built-in tool's, a test install's,
/// this tool's earlier ones): an app that is still open may have one loaded.</param>
public sealed record KeyboardInstallStatus(KeyboardInstallState State, int OldVersionsInUse);

/// <summary>What "Clean up" did with the old versions.</summary>
/// <param name="Removed">Folders deleted.</param>
/// <param name="Kept">Folders left whole because an app still uses them.</param>
/// <param name="KeptBy">The apps that use them (their process names), when known.</param>
public sealed record KeyboardCleanUp(int Removed, int Kept, IReadOnlyList<string> KeptBy);
