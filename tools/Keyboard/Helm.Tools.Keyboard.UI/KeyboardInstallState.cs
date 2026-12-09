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

/// <param name="OldVersionsInUse">Folders of older versions still loaded by running apps (deleted once they close).</param>
public sealed record KeyboardInstallStatus(KeyboardInstallState State, int OldVersionsInUse);
