using Helm.Sdk;

namespace Helm.Tools.Keyboard;

/// <summary>
/// The tool is removed in General → Tools: Helm Keyboard comes off the keyboard list, English gets its US keyboard back
/// and the input method is unregistered. Helm has stopped the shortcut already. Files an open app still has loaded stay
/// in Program Files\Helm Keyboard until Windows lets them go.
/// </summary>
internal sealed class KeyboardToolRemoval(KeyboardInstaller installer) : IToolRemoval
{
    public Task RemoveAsync(CancellationToken ct) => Task.Run(installer.Uninstall, ct);
}
