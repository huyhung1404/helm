namespace Helm.Sdk.Shell;

/// <summary>A notification that does something when clicked (Windows: the corner card). Since SDK 1.5; in services as itself.</summary>
public interface IToolNotifications
{
    /// <param name="title">The heading.</param>
    /// <param name="message">One or two lines.</param>
    /// <param name="onClick">On the UI thread when the notification is clicked; null: it only closes.</param>
    void Show(string title, string message, Action? onClick = null);
}
