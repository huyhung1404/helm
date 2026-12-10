using System.Text.Json.Serialization;

namespace Helm.Tools.Review;

/// <summary>What a file of an item is shown as (from its extension).</summary>
public enum ReviewFileKind
{
    Picture,
    Html,
    Text,
    Other,
}

/// <summary>One file in an item's folder, named by Claude in <c>review_show</c>.</summary>
public sealed record ReviewFile(string Name, long Size, string? Caption = null)
{
    [JsonIgnore]
    public ReviewFileKind Kind { get; } = KindOf(Name);

    public static ReviewFileKind KindOf(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif" => ReviewFileKind.Picture,
        ".html" or ".htm" => ReviewFileKind.Html,
        ".md" or ".txt" or ".log" or ".json" or ".csv" or ".tsv" or ".xml" or ".yaml" or ".yml" or ".cs" or ".diff" or ".patch" => ReviewFileKind.Text,
        _ => ReviewFileKind.Other,
    };
}

/// <summary>
/// One of Claude's questions (questions.md): the question, what explains it, its choices as buttons (none: Hùng answers
/// in words).
/// </summary>
public sealed record ReviewAsk(string Text, IReadOnlyList<string> Choices, string? Detail = null);

/// <summary>Hùng's reply to one question: a choice, a note, or both.</summary>
public sealed record ReviewReply(string Question, string? Choice, string? Note)
{
    public override string ToString() =>
        string.Join(" — ", new[] { Choice, Note }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// Hùng's answer to one showing of the item: a reply per question, sent together, and maybe a note for Claude that
/// belongs to no question (the sheet's own box, never required).
/// </summary>
public sealed record ReviewAnswer(DateTimeOffset At, IReadOnlyList<ReviewReply> Replies, string? Note = null)
{
    public override string ToString() =>
        string.Join("; ", Replies.Select(r => r.ToString()).Append(string.IsNullOrWhiteSpace(Note) ? null : $"{NoteLabel}: {Note}").OfType<string>());

    /// <summary>What the note is called wherever the answer is written out.</summary>
    public const string NoteLabel = "Ghi chú thêm";
}

/// <summary>
/// One item Claude sent: a report (Markdown), the files in its folder, maybe a question. Shown again after a fix, it
/// keeps the earlier answers (<see cref="History"/>), so a fix → re-check loop stays in one item.
/// </summary>
public sealed record ReviewItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Project { get; init; }
    public required DateTimeOffset ShownAt { get; init; }

    /// <summary>The inbox folder it came from ("&lt;project&gt;/&lt;folder&gt;"): the same folder again is a new round of this item.</summary>
    public string? Source { get; init; }

    /// <summary>The inbox folder it came from (a developer build reads two): its answer is written there.</summary>
    public string? Inbox { get; init; }

    /// <summary>The last time Hùng opened or answered it; the 7-day sweep counts from here.</summary>
    public DateTimeOffset TouchedAt { get; init; }

    public string Body { get; init; } = "";
    public IReadOnlyList<ReviewFile> Files { get; init; } = [];
    /// <summary>What Helm could not do with the folder (a picture not found or not allowed): shown above the report.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Claude's questions, in order (empty: nothing to answer).</summary>
    public IReadOnlyList<ReviewAsk> Asks { get; init; } = [];

    /// <summary>The answer to the current showing; null while Claude waits (or when it asked nothing).</summary>
    public ReviewAnswer? Answer { get; init; }

    /// <summary>Answers to earlier showings, oldest first.</summary>
    public IReadOnlyList<ReviewAnswer> History { get; init; } = [];

    /// <summary>Kept by Hùng: synced, never swept. Otherwise temporary, on this device only.</summary>
    public bool Saved { get; init; }

    [JsonIgnore]
    public bool Waiting => Asks.Count > 0 && Answer is null;

    [JsonIgnore]
    public long Size => Files.Sum(f => f.Size);
}
