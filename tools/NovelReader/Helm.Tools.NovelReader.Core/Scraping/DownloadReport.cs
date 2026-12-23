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
public static class DownloadReport
{
    /// <summary>
    /// Every chapter of the site's list in its order, each with where it stands; with no list known, the novel's own
    /// chapters (all in the novel).
    /// </summary>
    public static IReadOnlyList<DownloadRow> Rows(IReadOnlyList<Chapter> novel, SiteChapters? site)
    {
        if (site is null || site.Chapters.Count == 0)
            return [.. novel.Select((c, i) => new DownloadRow(i + 1, c.Title, DownloadState.InNovel))];
        var missing = BookUpdate.Missing(novel, site.Chapters).ToHashSet();
        return [.. site.Chapters.Select((link, i) => new DownloadRow(i + 1, link.Text,
            !missing.Contains(link) ? DownloadState.InNovel
            : site.KeptUrls.Contains(link.Url) ? DownloadState.Kept
            : DownloadState.Missing))];
    }
}
