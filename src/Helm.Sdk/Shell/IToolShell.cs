namespace Helm.Sdk.Shell;

/// <summary>
/// Helm's shell around a tool, the same on every platform. (The clipboard: Avalonia's, from the view's TopLevel.)
/// </summary>
public interface IToolShell
{
    /// <summary>A notification (Windows: the corner card; Android: a system notification).</summary>
    void Notify(string title, string message);

    /// <summary>Runs <paramref name="action"/> on the UI thread (now when already on it).</summary>
    void Post(Action action);

    /// <summary>Opens a tool's page (this one or another, by id) in front.</summary>
    void OpenTool(string id);
}
