using Avalonia.Controls;

namespace Helm.Sdk.Shell;

/// <summary>
/// Windows of the tool's own beside Helm's (a PC): a Helm window, with Helm's theme and icon, that shows one control
/// of the tool and remembers its size and place. A phone has none (<see cref="IsSupported"/> false; the calls do
/// nothing). Helm closes the tool's windows when the tool is turned off, removed or replaced by a new version. UI
/// thread only. Since SDK 1.3; in services as itself.
/// </summary>
public interface IToolWindows
{
    /// <summary>False on a phone: hide what would open a window.</summary>
    bool IsSupported { get; }

    /// <summary>
    /// Opens a window showing what <paramref name="content"/> makes, or brings the open window with that
    /// <paramref name="key"/> in front (its content stays). The key is the tool's own ("item-42"); size and place are
    /// remembered per key's kind (the part before the first '-').
    /// </summary>
    void Open(string key, string title, Func<Control> content);

    /// <summary>Whether a window with that key is open.</summary>
    bool IsOpen(string key);

    /// <summary>Closes the window with that key (nothing when none is open).</summary>
    void Close(string key);

    /// <summary>A window of the tool closed (by the user or by <see cref="Close"/>): its key.</summary>
    event Action<string>? Closed;
}
