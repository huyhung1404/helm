namespace Helm.Sdk.Shell;

/// <summary>
/// Handing a line of text to another tool, the way Quick Capture does ("vocab": words for Vocabulary, "note", "task").
/// Only the targets of tools that are on, on this device. Since SDK 1.5; in services as itself. Call on the UI thread.
/// </summary>
public interface IToolCapture
{
    /// <summary>Whether <paramref name="targetId"/> can take text now.</summary>
    bool Has(string targetId);

    /// <summary>Gives <paramref name="text"/> to the target; never throws (a problem comes back as the result's message).</summary>
    ToolCaptureResult Capture(string targetId, string text);
}

/// <param name="Saved">False when nothing was saved (<paramref name="Message"/> says why).</param>
/// <param name="Message">What the target says it did ("Added 3 words.").</param>
/// <param name="Count">How many items were added; 0 when the target does not count them.</param>
/// <param name="Undo">Takes back what was saved, right after it; null when the target cannot.</param>
public sealed record ToolCaptureResult(bool Saved, string Message, int Count = 0, Action? Undo = null);
