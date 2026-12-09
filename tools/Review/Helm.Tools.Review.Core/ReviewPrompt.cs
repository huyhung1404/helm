using System.Text;

namespace Helm.Tools.Review;

/// <summary>
/// The message Hùng pastes into the waiting Claude session after answering: Helm copies it to the clipboard when he
/// sends. It names the item's inbox folder, so the agent knows which report the answer is for, then one line per
/// question. (Typing it into the session by itself comes later.)
/// </summary>
public static class ReviewPrompt
{
    /// <summary>The message for the item's current answer; null while it has none.</summary>
    public static string? For(ReviewItem item)
    {
        if (item.Answer is not { } answer) return null;
        var text = new StringBuilder();
        text.Append("Review \"").Append(item.Title).Append('"');
        if (item.Source is { } source) text.Append(" (").Append(source).Append(')');
        text.Append(" — Anh đã trả lời:");
        foreach (var reply in answer.Replies)
        {
            var line = OneLine(reply.ToString());
            text.Append('\n').Append("- ").Append(OneLine(reply.Question)).Append(": ").Append(line.Length > 0 ? line : "(trống)");
        }
        if (answer.Note is { } note) text.Append('\n').Append("- ").Append(ReviewAnswer.NoteLabel).Append(": ").Append(OneLine(note));
        return text.ToString();
    }

    // A note can span lines; in the session one question stays on one line.
    private static string OneLine(string text) =>
        string.Join(" ", text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0));
}
