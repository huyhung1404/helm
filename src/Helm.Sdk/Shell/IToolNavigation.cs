namespace Helm.Sdk.Shell;

/// <summary>
/// Bringing the tool's page in front with something to show (an item that just came in). Since SDK 1.3; in services
/// as itself.
/// </summary>
public interface IToolNavigation
{
    /// <summary>
    /// Opens the tool's tab and brings Helm's window in front, then raises <see cref="Requested"/> with
    /// <paramref name="argument"/> (when given) for the page to show it.
    /// </summary>
    void Show(string? argument = null);

    /// <summary>
    /// What <see cref="Show"/> asked the page to show; on the UI thread. It can come before the page exists (the tab
    /// opens a moment later): listen in a service of the tool (its view model), not in the view.
    /// </summary>
    event Action<string>? Requested;
}
