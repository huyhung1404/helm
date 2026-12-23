using Helm.Tools.NovelReader.Books;

namespace Helm.Tools.NovelReader.Scraping;

/// <summary>Where a chapter of a web novel's list stands.</summary>
public enum DownloadState
{
    /// <summary>In the novel.</summary>
    InNovel,

    /// <summary>Downloaded and kept on this device, not put in the novel yet (the next Continue puts it in at once).</summary>
    Kept,

    /// <summary>Not downloaded: it failed (the site refused, gave no text) or was not reached yet.</summary>
    Missing,
}

/// <param name="Number">Its place in the site's list (or in the novel when the list is not known), from 1.</param>
public sealed record DownloadRow(int Number, string Title, DownloadState State);

/// <summary>
/// The site's chapter list as this device last read it (kept with the download), and which of its chapters are
/// downloaded and kept on this device (by address).
/// </summary>
public sealed record SiteChapters(IReadOnlyList<WebLink> Chapters, IReadOnlySet<string> KeptUrls, DateTimeOffset ReadAt);

/// <summary>A web novel's download chapter by chapter: what is in the novel, kept, or still missing.</summary>
public static partial class DownloadReport
{
    /// <summary>
    /// Every chapter of the site's list in its order, each with where it stands; with no list known, the novel's own
    /// chapters (all in the novel).
    /// </summary>
    public static IReadOnlyList<DownloadRow> Rows(IReadOnlyList<Chapter> novel, SiteChapters? site)
    {
        if (site is null || site.Chapters.Count == 0) return ByNumber(novel);
        var missing = BookUpdate.Missing(novel, site.Chapters).ToHashSet();
        return [.. site.Chapters.Select((link, i) => new DownloadRow(ChapterNumber(link.Text) ?? i + 1, link.Text,
            !missing.Contains(link) ? DownloadState.InNovel
            : site.KeptUrls.Contains(link.Url) ? DownloadState.Kept
            : DownloadState.Missing))];
    }

    /// <summary>
    /// With no list from the site: the novel's chapters by their numbers ("第175章"), and a missing row for each number
    /// between two of them that the novel lacks (a gap where downloads failed). Chapters without a number keep their place.
    /// </summary>
    private static IReadOnlyList<DownloadRow> ByNumber(IReadOnlyList<Chapter> novel)
    {
        var rows = new List<DownloadRow>();
        int? last = null;
        for (var i = 0; i < novel.Count; i++)
        {
            var number = ChapterNumber(novel[i].Title);
            if (number is { } n && last is { } before && n > before + 1 && n - before < 10_000)
                for (var gap = before + 1; gap < n; gap++) rows.Add(new DownloadRow(gap, $"第{gap}章", DownloadState.Missing));
            rows.Add(new DownloadRow(number ?? i + 1, novel[i].Title, DownloadState.InNovel));
            if (number is not null) last = number;
        }
        return rows;
    }

    /// <summary>"第45章 …" → 45; null when the title has no chapter number in digits.</summary>
    public static int? ChapterNumber(string title) =>
        ChapterNumberPattern().Match(title) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? n : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"第\s*(\d+)\s*[章节節回]")]
    private static partial System.Text.RegularExpressions.Regex ChapterNumberPattern();
}
