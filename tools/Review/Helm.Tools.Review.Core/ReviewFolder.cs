namespace Helm.Tools.Review;

/// <summary>
/// The inbox format (docs/review-tool.md, "How Claude sends it"): one folder per item with <c>report.md</c>, maybe
/// <c>questions.md</c>, and the files beside them. This reads them into an item; the import (watching, link checks,
/// moving the folder) sits around it. The format is the stable part: how an item is drawn is Helm's business and can
/// change without the writer (and its skill) changing.
/// </summary>
public static class ReviewFolder
{
    /// <summary>The report's file name in an item folder.</summary>
    public const string Report = "report.md";

    /// <summary>Claude's questions, one "## " heading each.</summary>
    public const string Questions = "questions.md";

    /// <summary>Written last by the writer: the folder is complete.</summary>
    public const string Ready = ".ready";

    /// <param name="questions">questions.md, when there is one.</param>
    /// <param name="files">The files of the folder; report.md, questions.md and .ready are left out.</param>
    public static ReviewItem Read(string id, string? project, DateTimeOffset at, string report, string? questions, IEnumerable<ReviewFile> files)
    {
        var (meta, body) = FrontMatter(report);
        var title = meta.GetValueOrDefault("title") is { Length: > 0 } t ? t : FirstLine(body) ?? id;
        return new ReviewItem
        {
            Id = id,
            Title = title,
            Project = project,
            ShownAt = at,
            Body = body,
            Asks = questions is null ? [] : ParseQuestions(questions),
            Files = files.Where(f => f.Name is not Report and not Questions and not Ready).ToList(),
        };
    }

    /// <summary>
    /// questions.md: each "## " heading is a question (as long as it needs); the lines under it explain it; its
    /// "- " items are the choices (none: answered in words).
    /// </summary>
    public static IReadOnlyList<ReviewAsk> ParseQuestions(string text)
    {
        var asks = new List<ReviewAsk>();
        string? question = null;
        var detail = new List<string>();
        var choices = new List<string>();

        void Flush()
        {
            if (question is null) return;
            var explained = string.Join("\n", detail).Trim();
            asks.Add(new ReviewAsk(question, choices.ToList(), explained.Length > 0 ? explained : null));
            detail.Clear();
            choices.Clear();
        }

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("## ") || trimmed.StartsWith("# "))
            {
                Flush();
                question = trimmed.TrimStart('#').Trim();
            }
            else if (question is not null && trimmed.Length > 2 && trimmed[0] is '-' or '*' && trimmed[1] == ' ')
                choices.Add(trimmed[2..].Trim());
            else if (question is not null)
                detail.Add(line);
        }
        Flush();
        return asks;
    }

    /// <summary>"key: value" lines between two "---" lines at the top; the rest is the body.</summary>
    public static (Dictionary<string, string> Meta, string Body) FrontMatter(string text)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2 || lines[0].Trim() != "---") return (meta, text);
        var end = Array.FindIndex(lines, 1, l => l.Trim() == "---");
        if (end < 0) return (meta, text);
        for (var i = 1; i < end; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            meta[lines[i][..colon].Trim()] = Unquote(lines[i][(colon + 1)..].Trim());
        }
        return (meta, string.Join("\n", lines[(end + 1)..]).Trim());
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\'') ? value[1..^1] : value;

    private static string? FirstLine(string body) =>
        body.Split('\n').Select(l => l.Trim().TrimStart('#').Trim()).FirstOrDefault(l => l.Length > 0);
}
