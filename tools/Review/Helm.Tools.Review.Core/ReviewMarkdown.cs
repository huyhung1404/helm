using System.Text;
using System.Text.RegularExpressions;

namespace Helm.Tools.Review;

public abstract record MdBlock;

public sealed record MdHeading(int Level, IReadOnlyList<MdSpan> Spans) : MdBlock;

public sealed record MdParagraph(IReadOnlyList<MdSpan> Spans) : MdBlock;

/// <summary>A list; <paramref name="Ordered"/>: numbered from <paramref name="Start"/>.</summary>
public sealed record MdList(bool Ordered, int Start, IReadOnlyList<IReadOnlyList<MdSpan>> Items) : MdBlock;

public sealed record MdCode(string Text) : MdBlock;

public sealed record MdQuote(IReadOnlyList<MdSpan> Spans) : MdBlock;

/// <summary>A picture on its own line: <c>![alt](file)</c>.</summary>
public sealed record MdPicture(string File, string Alt) : MdBlock;

public sealed record MdRule : MdBlock;

public enum MdStyle
{
    Plain,
    Bold,
    Italic,
    Code,
}

public sealed record MdSpan(string Text, MdStyle Style = MdStyle.Plain);

/// <summary>
/// The Markdown Claude writes a report in, read into blocks a view can draw: headings, paragraphs, lists, code, quotes,
/// rules and pictures; inside text bold, italic and code. Not full CommonMark: what a report needs.
/// A picture needs no markup: a path or file name of a picture anywhere in the text ("Ảnh: C:\...\lv24.png") shows
/// as its name in the text and the picture itself right after that paragraph or list (once per report). Helm, not the
/// writer, decides how pictures look: the folder format stays, the drawing can change.
/// </summary>
public static partial class ReviewMarkdown
{
    [GeneratedRegex(@"(?<![\w.])(?:[A-Za-z]:)?[^\s""'`()<>|*]*?[\w\-.]+\.(?:png|jpe?g|webp|gif|bmp)(?![\w])", RegexOptions.IgnoreCase)]
    private static partial Regex PicturePath();

    /// <summary>
    /// A document (text, log, table, page) named by its full path ("C:\...\todo.txt"): Helm brings it in as a tab of the
    /// item. Only full paths: a bare "report.md" in a sentence is a word, not a file to fetch.
    /// </summary>
    [GeneratedRegex(@"(?<![\w.])[A-Za-z]:[\\/][^\s""'`()<>|*]*?[\w\-.]+\.(?:txt|log|md|json|csv|tsv|xml|ya?ml|diff|patch|html?)(?![\w])", RegexOptions.IgnoreCase)]
    private static partial Regex DocumentPath();

    /// <summary>Every document the text names by its full path, in order, once each.</summary>
    public static IReadOnlyList<string> DocumentPaths(string text)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return DocumentPath().Matches(text).Select(m => m.Value).Where(seen.Add).ToList();
    }

    /// <summary>A path's file name, whichever slash it uses (the item folder holds the copy under that name).</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>Every picture path or name the text names, in order, once each (as written: a full path or a bare name).</summary>
    public static IReadOnlyList<string> PicturePaths(string text)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = line.Trim();
            // ![caption](path) names its path between the brackets.
            var close = trimmed.StartsWith("![") ? trimmed.IndexOf("](", StringComparison.Ordinal) : -1;
            var candidates = close > 0 && trimmed.EndsWith(')') ? [trimmed[(close + 2)..^1].Trim()] : PicturePath().Matches(line).Select(m => m.Value);
            foreach (var path in candidates)
                if (seen.Add(path)) paths.Add(path);
        }
        return paths;
    }

    public static IReadOnlyList<MdBlock> Parse(string text)
    {
        var blocks = new List<MdBlock>();
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new List<string>();

        // Pictures named in a line: the line keeps only their names; they are drawn after the block.
        // A document named by its full path keeps only its name in the text (it is a tab of the item).
        string Pictures(string line) => PicturePath().Replace(DocumentPath().Replace(line, m => FileName(m.Value)), m =>
        {
            var name = FileName(m.Value);
            if (shown.Add(name)) pending.Add(name);
            return name;
        });

        void FlushPictures()
        {
            foreach (var name in pending) blocks.Add(new MdPicture(name, ""));
            pending.Clear();
        }
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var paragraph = new List<string>();
        List<IReadOnlyList<MdSpan>>? listItems = null;
        var ordered = false;
        var start = 1;

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new MdParagraph(Spans(Pictures(string.Join(" ", paragraph)))));
            paragraph.Clear();
            FlushPictures();
        }

        void FlushList()
        {
            if (listItems is null) return;
            blocks.Add(new MdList(ordered, start, listItems));
            listItems = null;
            FlushPictures();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith("```"))
            {
                FlushParagraph();
                FlushList();
                var code = new StringBuilder();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```"); i++)
                    code.Append(code.Length > 0 ? "\n" : "").Append(lines[i].TrimEnd());
                blocks.Add(new MdCode(code.ToString()));
                continue;
            }
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                FlushList();
                continue;
            }
            if (trimmed.StartsWith('#'))
            {
                var level = trimmed.TakeWhile(c => c == '#').Count();
                if (level <= 6 && trimmed.Length > level && trimmed[level] == ' ')
                {
                    FlushParagraph();
                    FlushList();
                    blocks.Add(new MdHeading(level, Spans(Pictures(trimmed[(level + 1)..].Trim()))));
                    FlushPictures();
                    continue;
                }
            }
            if (trimmed is "---" or "***" or "___")
            {
                FlushParagraph();
                FlushList();
                blocks.Add(new MdRule());
                continue;
            }
            if (Picture(trimmed) is { } picture)
            {
                FlushParagraph();
                FlushList();
                if (shown.Add(picture.File)) blocks.Add(picture);
                continue;
            }
            if (trimmed.StartsWith("> ") || trimmed == ">")
            {
                FlushParagraph();
                FlushList();
                blocks.Add(new MdQuote(Spans(Pictures(trimmed.TrimStart('>').Trim()))));
                FlushPictures();
                continue;
            }
            if (ListItem(trimmed) is { } item)
            {
                FlushParagraph();
                if (listItems is not null && ordered != item.Ordered) FlushList();
                if (listItems is null)
                {
                    listItems = [];
                    ordered = item.Ordered;
                    start = item.Number;
                }
                listItems.Add(Spans(Pictures(item.Text)));
                continue;
            }
            // A line under a list item that is indented continues that item.
            if (listItems is { Count: > 0 } && line.StartsWith("  "))
            {
                var last = listItems[^1];
                listItems[^1] = [.. last, new MdSpan(" "), .. Spans(Pictures(trimmed))];
                continue;
            }
            FlushList();
            paragraph.Add(trimmed);
        }
        FlushParagraph();
        FlushList();
        return blocks;
    }

    private static MdPicture? Picture(string line)
    {
        if (!line.StartsWith("![") || !line.EndsWith(')')) return null;
        var close = line.IndexOf("](", StringComparison.Ordinal);
        if (close < 0) return null;
        return new MdPicture(FileName(line[(close + 2)..^1].Trim()), line[2..close]);
    }

    private static (bool Ordered, int Number, string Text)? ListItem(string line)
    {
        if (line.Length > 2 && line[0] is '-' or '*' or '+' && line[1] == ' ') return (false, 1, line[2..].Trim());
        var digits = line.TakeWhile(char.IsDigit).Count();
        if (digits is > 0 and < 4 && line.Length > digits + 1 && line[digits] is '.' or ')' && line[digits + 1] == ' ')
            return (true, int.Parse(line[..digits]), line[(digits + 2)..].Trim());
        return null;
    }

    /// <summary>Bold (**x**), italic (*x* or _x_) and code (`x`) inside a line.</summary>
    public static IReadOnlyList<MdSpan> Spans(string text)
    {
        var spans = new List<MdSpan>();
        var plain = new StringBuilder();

        void Plain()
        {
            if (plain.Length == 0) return;
            spans.Add(new MdSpan(plain.ToString()));
            plain.Clear();
        }

        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '`' && text.IndexOf('`', i + 1) is var endCode and > 0)
            {
                Plain();
                spans.Add(new MdSpan(text[(i + 1)..endCode], MdStyle.Code));
                i = endCode + 1;
                continue;
            }
            if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*' && text.IndexOf("**", i + 2, StringComparison.Ordinal) is var endBold and > 0)
            {
                Plain();
                spans.Add(new MdSpan(text[(i + 2)..endBold], MdStyle.Bold));
                i = endBold + 2;
                continue;
            }
            if (text[i] is '*' or '_' && i + 1 < text.Length && text[i + 1] != ' ' && (i == 0 || !char.IsLetterOrDigit(text[i - 1]))
                && text.IndexOf(text[i], i + 1) is var endItalic and > 0 && text[endItalic - 1] != ' ')
            {
                Plain();
                spans.Add(new MdSpan(text[(i + 1)..endItalic], MdStyle.Italic));
                i = endItalic + 1;
                continue;
            }
            plain.Append(text[i]);
            i++;
        }
        Plain();
        return spans;
    }
}
