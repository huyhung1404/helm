using System.Security.Cryptography;
using Helm.Sdk.Data;
using Helm.Tools.NovelReader.Text;

namespace Helm.Tools.NovelReader.Library;

/// <summary>A part of a novel's text to store: the text of some chapters, and how many.</summary>
public sealed record TextPart(string Text, int Chapters);

/// <summary>Which part of the library changed.</summary>
public enum NovelArea
{
    Books,
    Entries,
    Progress,
}

public sealed class NovelChangedEventArgs(NovelArea area, IReadOnlyList<string> ids, bool fromOtherDevice) : EventArgs
{
    public NovelArea Area { get; } = area;
    public IReadOnlyList<string> Ids { get; } = ids;
    /// <summary>The change came from another device (else: made here).</summary>
    public bool FromOtherDevice { get; } = fromOtherDevice;
}

/// <summary>
/// The library on Helm Sync: each novel is a private "folder" made of its text (an encrypted blob), the names and
/// meanings saved for it, and where reading stopped. Everything works locally until sync is set up, then follows the
/// user to every device. Callable from any thread; <see cref="Changed"/> may come on a background thread.
/// </summary>
public sealed class NovelStore
{
    public const string BooksCollection = "novel.books";
    public const string EntriesCollection = "novel.entries";
    public const string ProgressCollection = "novel.progress";

    private readonly IToolCollection<NovelBook> _books;
    private readonly IToolCollection<NovelEntry> _entries;
    private readonly IToolCollection<NovelProgress> _progress;
    private readonly NovelBlobs _blobs;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private Dictionary<string, NovelEntry>? _entryIndex;

    public NovelStore(IToolCollection<NovelBook> books, IToolCollection<NovelEntry> entries, IToolCollection<NovelProgress> progress,
        NovelBlobs blobs, TimeProvider? time = null)
    {
        _books = books;
        _entries = entries;
        _progress = progress;
        _blobs = blobs;
        _time = time ?? TimeProvider.System;
        _books.Changed += (_, e) => Changed?.Invoke(this, new NovelChangedEventArgs(NovelArea.Books, e.Ids, e.FromOtherDevice));
        _entries.Changed += (_, e) =>
        {
            Reindex(e.Ids);
            Changed?.Invoke(this, new NovelChangedEventArgs(NovelArea.Entries, e.Ids, e.FromOtherDevice));
        };
        _progress.Changed += (_, e) => Changed?.Invoke(this, new NovelChangedEventArgs(NovelArea.Progress, e.Ids, e.FromOtherDevice));
        // An upload changes what a library card says ("Waiting to upload" → nothing).
        _blobs.Uploaded += (_, id) => Changed?.Invoke(this, new NovelChangedEventArgs(NovelArea.Books, [id], false));
    }

    /// <summary>A pull that deletes many novels at once is held for the user; the engine knows each novel's blob.</summary>
    public static ToolCollectionOptions<NovelBook> BookOptions { get; } = new()
    {
        Name = BooksCollection,
        ConflictPolicy = ToolConflictPolicy.LastWriterWins,
        GuardDeletions = true,
        BlobReferences = book => new[] { book.Blob?.Id, book.Cover?.Id }.Concat(book.Parts.Select(p => p.Blob.Id)).OfType<string>(),
    };

    /// <summary>Not guarded: deleting a novel deletes its names too, which would otherwise hold every other device.</summary>
    public static ToolCollectionOptions<NovelEntry> EntryOptions { get; } = new()
    {
        Name = EntriesCollection,
        ConflictPolicy = ToolConflictPolicy.LastWriterWins,
    };

    public static ToolCollectionOptions<NovelProgress> ProgressOptions { get; } = new()
    {
        Name = ProgressCollection,
        ConflictPolicy = ToolConflictPolicy.LastWriterWins,
    };

    public event EventHandler<NovelChangedEventArgs>? Changed;

    public DateTimeOffset Now => _time.GetUtcNow();

    // ---- Novels ------------------------------------------------------------------------------------------------------

    /// <summary>Every novel, the one read most recently first, then the newest.</summary>
    public IReadOnlyList<ToolItem<NovelBook>> Books()
    {
        var progress = _progress.All().ToDictionary(p => p.Id, p => p.Value.UpdatedAt, StringComparer.Ordinal);
        return _books.All()
            .OrderByDescending(b => progress.TryGetValue(b.Id, out var at) ? at : b.Value.AddedAt)
            .ThenBy(b => b.Id, StringComparer.Ordinal)
            .ToList();
    }

    public NovelBook? GetBook(string id) => _books.Get(id);

    /// <summary>
    /// Adds a novel: the text is encrypted into a blob at once (as UTF-8) and the record follows it to the other devices
    /// after the next sync.
    /// </summary>
    /// <exception cref="ToolBlobTooLargeException">Larger than the sync server accepts.</exception>
    public async Task<string> AddBookAsync(string title, string fileName, string text, int chapterCount, string device,
        IProgress<double>? progress = null, CancellationToken ct = default, string? sourceUrl = null)
    {
        title = CleanTitle(title, fileName);
        using var content = new MemoryStream(TextFiles.Utf8.GetBytes(text));
        var blob = await _blobs.ImportAsync(content, progress, ct).ConfigureAwait(false);
        try
        {
            return _books.Add(new NovelBook
            {
                Title = title,
                FileName = Path.GetFileName(fileName),
                Blob = blob,
                Size = blob.Size,
                ChapterCount = chapterCount,
                AddedAt = Now,
                AddedFrom = device,
                SourceUrl = sourceUrl,
            });
        }
        catch
        {
            _blobs.Discard(blob.Id);
            throw;
        }
    }

    /// <summary>
    /// Adds a novel that has only a title, to keep names and meanings for a novel read elsewhere (Novel Lens over the
    /// Fanqie app): no text, so it opens empty; its names sync like any novel's.
    /// </summary>
    public string AddNamesOnlyBook(string title, string device) => _books.Add(new NovelBook
    {
        Title = CleanTitle(title, ""),
        AddedAt = Now,
        AddedFrom = device,
        // Nothing to look for names in.
        NamesScannedAt = Now,
    });

    /// <summary>
    /// Adds a novel from the web, its text in parts (<see cref="NovelBook.Parts"/>): each part is encrypted into its own
    /// blob, and the record follows them to the other devices after the next sync.
    /// </summary>
    /// <exception cref="ToolBlobTooLargeException">A part is larger than the sync server accepts.</exception>
    public async Task<string> AddBookAsync(string title, string fileName, IReadOnlyList<TextPart> parts, string device,
        IProgress<double>? progress = null, CancellationToken ct = default, string? sourceUrl = null)
    {
        title = CleanTitle(title, fileName);
        var stored = await StorePartsAsync(parts, [], progress, ct).ConfigureAwait(false);
        try
        {
            return _books.Add(new NovelBook
            {
                Title = title,
                FileName = Path.GetFileName(fileName),
                Parts = stored,
                Size = stored.Sum(p => p.Blob.Size),
                ChapterCount = parts.Sum(p => p.Chapters),
                AddedAt = Now,
                AddedFrom = device,
                SourceUrl = sourceUrl,
            });
        }
        catch
        {
            foreach (var part in stored) _blobs.Discard(part.Blob.Id);
            throw;
        }
    }

    /// <summary>
    /// Gives a novel a new text in parts (chapters added from its web source). A part whose text did not change keeps its
    /// blob, so only the changed parts are uploaded and downloaded again; the novel's old blobs that are no longer used
    /// are dropped once the record points at the new ones.
    /// </summary>
    /// <exception cref="ToolBlobTooLargeException">A part is larger than the sync server accepts.</exception>
    public async Task ReplaceBookTextAsync(string id, IReadOnlyList<TextPart> parts, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var before = _books.Get(id) ?? throw new InvalidOperationException("This novel is no longer in the library.");
        var stored = await StorePartsAsync(parts, before.Parts, progress, ct).ConfigureAwait(false);
        var kept = before.Parts.Select(p => p.Blob.Id).ToHashSet(StringComparer.Ordinal);
        // Read again: the record may have changed (a rename, a check) while the text was stored.
        if (_books.Get(id) is not { } book)
        {
            foreach (var part in stored.Where(p => !kept.Contains(p.Blob.Id))) _blobs.Discard(part.Blob.Id);
            throw new InvalidOperationException("This novel is no longer in the library.");
        }
        _books.Upsert(id, book with
        {
            Blob = null,
            Parts = stored,
            Size = stored.Sum(p => p.Blob.Size),
            ChapterCount = parts.Sum(p => p.Chapters),
            SourceNewChapters = 0,
            SourceCheckedAt = Now,
        });
        var used = stored.Select(p => p.Blob.Id).ToHashSet(StringComparer.Ordinal);
        if (book.Blob is { } old) _blobs.Discard(old.Id);
        foreach (var part in book.Parts.Where(p => !used.Contains(p.Blob.Id))) _blobs.Discard(part.Blob.Id);
    }

    /// <summary>Encrypts each part into a blob, reusing <paramref name="existing"/> parts with the same text.</summary>
    private async Task<List<BookPart>> StorePartsAsync(IReadOnlyList<TextPart> parts, IReadOnlyList<BookPart> existing, IProgress<double>? progress, CancellationToken ct)
    {
        var stored = new List<BookPart>(parts.Count);
        var total = Math.Max(1, parts.Sum(p => (long)p.Text.Length));
        long done = 0;
        try
        {
            foreach (var part in parts)
            {
                var bytes = TextFiles.Utf8.GetBytes(part.Text);
                var hash = Convert.ToHexString(SHA256.HashData(bytes))[..32];
                if (existing.FirstOrDefault(p => p.Hash == hash) is { } same)
                {
                    stored.Add(same with { Chapters = part.Chapters });
                }
                else
                {
                    var start = done;
                    var share = part.Text.Length;
                    using var content = new MemoryStream(bytes);
                    var blob = await _blobs.ImportAsync(content, progress is null ? null : new Progress<double>(f => progress.Report((start + f * share) / total)), ct)
                        .ConfigureAwait(false);
                    stored.Add(new BookPart(blob, hash, part.Chapters));
                }
                done += part.Text.Length;
                progress?.Report((double)done / total);
            }
            return stored;
        }
        catch
        {
            var keep = existing.Select(p => p.Blob.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var part in stored.Where(p => !keep.Contains(p.Blob.Id))) _blobs.Discard(part.Blob.Id);
            throw;
        }
    }


    /// <summary>Sets (or clears, with null) the web page a novel's chapters are listed on, and whether Helm looks there by itself.</summary>
    public void SetSource(string id, string? url, bool autoCheck)
    {
        if (_books.Get(id) is not { } book) return;
        url = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (book.SourceUrl == url && book.AutoCheck == autoCheck) return;
        _books.Upsert(id, book with
        {
            SourceUrl = url,
            AutoCheck = url is not null && autoCheck,
            SourceNewChapters = url == book.SourceUrl ? book.SourceNewChapters : 0,
            SourceCheckedAt = url == book.SourceUrl ? book.SourceCheckedAt : null,
        });
    }

    /// <summary>Records a look at the novel's web source: <paramref name="newChapters"/> it has that the novel does not.</summary>
    public void SetAutoSave(string id, bool autoSave)
    {
        if (_books.Get(id) is not { } book || book.AutoSave == autoSave) return;
        _books.Upsert(id, book with { AutoSave = autoSave && book.SourceUrl is not null });
    }

    /// <summary>Asks the PC (through sync) to download and save the novel's new chapters: for a device without a browser.</summary>
    public void RequestUpdate(string id)
    {
        if (_books.Get(id) is not { SourceUrl: not null } book) return;
        _books.Upsert(id, book with { UpdateRequestedAt = Now });
    }

    /// <summary>A request for new chapters the PC has not answered yet.</summary>
    public static bool IsUpdateRequested(NovelBook book) =>
        book.UpdateRequestedAt is { } asked && (book.SourceCheckedAt is not { } checkedAt || checkedAt < asked);

    /// <summary>Records whether the novel's download from the web is finished, and how many chapters are still to get.</summary>
    public void MarkDownload(string id, bool unfinished, int missing = 0)
    {
        if (_books.Get(id) is not { } book) return;
        if (book.DownloadUnfinished == unfinished && book.MissingChapters == missing) return;
        _books.Upsert(id, book with { DownloadUnfinished = unfinished, MissingChapters = unfinished ? Math.Max(0, missing) : 0 });
    }

    public void MarkSourceChecked(string id, int newChapters)
    {
        if (_books.Get(id) is not { } book) return;
        _books.Upsert(id, book with { SourceCheckedAt = Now, SourceNewChapters = newChapters });
    }

    /// <summary>
    /// Moves the reading place to another chapter number after chapters were put in before it; when and where it was
    /// read stay as they were.
    /// </summary>
    public void MoveProgressChapter(string bookId, int chapter)
    {
        if (_progress.Get(bookId) is not { } progress || progress.Chapter == chapter) return;
        _progress.Upsert(bookId, progress with { Chapter = chapter });
    }


    /// <exception cref="ToolBlobUnavailableException">Not on this device yet and sync cannot fetch it.</exception>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The stored text is damaged.</exception>
    public async Task<string> ReadBookTextAsync(string id, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var book = _books.Get(id) ?? throw new InvalidOperationException("This novel is no longer in the library.");
        var blobs = Blobs(book).ToList();
        if (blobs.Count == 0) return "";
        var total = Math.Max(1, blobs.Sum(b => b.Size));
        long done = 0;
        var texts = new List<string>(blobs.Count);
        foreach (var blob in blobs)
        {
            var start = done;
            using var buffer = new MemoryStream((int)Math.Min(blob.Size, int.MaxValue));
            await _blobs.ReadAsync(blob, buffer, progress is null ? null : new Progress<double>(f => progress.Report((start + f * blob.Size) / total)), ct)
                .ConfigureAwait(false);
            texts.Add(TextFiles.Decode(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
            done += blob.Size;
        }
        // Each part ends its last paragraph with a line break: one more blank line between parts, as between chapters.
        return string.Join("\n\n", texts);
    }

    /// <summary>The blobs that hold a novel's text: its one blob, or its parts in order.</summary>
    private static IEnumerable<ToolBlob> Blobs(NovelBook book) => book.Blob is { } blob ? [blob, .. book.Parts.Select(p => p.Blob)] : book.Parts.Select(p => p.Blob);

    /// <summary>Added on this device and not uploaded yet.</summary>
    public bool IsUploading(NovelBook book) => Blobs(book).Any(b => _blobs.IsPending(b.Id));

    /// <summary>The text is on this device (opening it needs no download).</summary>
    public bool IsOnDevice(NovelBook book) => Blobs(book).All(_blobs.IsCached);

    public void RenameBook(string id, string title)
    {
        if (_books.Get(id) is not { } book) return;
        _books.Upsert(id, book with { Title = CleanTitle(title, book.FileName) });
    }

    /// <summary>Deletes a novel everywhere: its text, the names and meanings saved for it, and its progress.</summary>
    public void DeleteBook(string id)
    {
        var book = _books.Get(id);
        foreach (var entryId in EntryIdsOf(id)) _entries.Delete(entryId);
        _progress.Delete(id);
        _books.Delete(id);
        if (book is not null)
            foreach (var blob in Blobs(book)) _blobs.Discard(blob.Id);
        if (book?.Cover is { } cover) _blobs.Discard(cover.Id);
    }

    // ---- Covers ----------------------------------------------------------------------------------------------------

    /// <summary>Sets a novel's cover picture (already made small by the platform); the old one is dropped.</summary>
    public async Task SetCoverAsync(string id, byte[] picture, CancellationToken ct = default)
    {
        if (_books.Get(id) is null) return;
        using var content = new MemoryStream(picture);
        var blob = await _blobs.ImportAsync(content, null, ct).ConfigureAwait(false);
        // Read again: the record may have changed (a rename) while the picture was stored.
        if (_books.Get(id) is not { } book)
        {
            _blobs.Discard(blob.Id);
            return;
        }
        _books.Upsert(id, book with { Cover = blob });
        if (book.Cover is { } old) _blobs.Discard(old.Id);
    }

    public void RemoveCover(string id)
    {
        if (_books.Get(id) is not { Cover: { } cover } book) return;
        _books.Upsert(id, book with { Cover = null });
        _blobs.Discard(cover.Id);
    }

    /// <summary>The cover picture, or null when there is none or it is not on this device yet.</summary>
    public async Task<byte[]?> ReadCoverAsync(string id, CancellationToken ct = default)
    {
        if (_books.Get(id)?.Cover is not { } cover) return null;
        try
        {
            return await _blobs.ReadAllAsync(cover, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ToolBlobUnavailableException or System.Security.Cryptography.CryptographicException or IOException
            or HttpRequestException or TaskCanceledException or ToolSyncException)
        {
            // Offline or a timeout: no cover this time; it is fetched again with the next refresh.
            return null;
        }
    }

    // ---- Names and meanings ----------------------------------------------------------------------------------------

    /// <summary>The entries saved for one novel, or for all novels when <paramref name="bookId"/> is null.</summary>
    public IReadOnlyList<NovelEntry> Entries(string? bookId)
    {
        lock (_gate)
            return Index().Values.Where(e => e.BookId == bookId).OrderBy(e => e.Chinese, StringComparer.Ordinal).ToList();
    }

    public int EntryCount(string? bookId)
    {
        lock (_gate) return Index().Values.Count(e => e.BookId == bookId);
    }

    public NovelEntry? GetEntry(string? bookId, EntryKind kind, string chinese)
    {
        lock (_gate) return Index().GetValueOrDefault(EntryIds.For(bookId, kind, chinese));
    }

    /// <summary>Saves a name or meaning; saving the other kind for the same Chinese replaces it.</summary>
    public void SaveEntry(string? bookId, EntryKind kind, string chinese, string vietnamese)
    {
        chinese = ChineseText.NormalizeKey(chinese);
        if (chinese.Length == 0) throw new ArgumentException("There is no Chinese text to save.", nameof(chinese));
        var other = kind == EntryKind.Name ? EntryKind.Phrase : EntryKind.Name;
        _entries.Delete(EntryIds.For(bookId, other, chinese));
        _entries.Upsert(EntryIds.For(bookId, kind, chinese), new NovelEntry
        {
            BookId = bookId,
            Kind = kind,
            Chinese = chinese,
            Vietnamese = vietnamese.Trim(),
            UpdatedAt = Now,
        });
    }

    /// <summary>
    /// Removes what was saved for <paramref name="chinese"/> (name and meaning). A name the scan added is remembered as
    /// not a name, so the next scan leaves it out.
    /// </summary>
    public bool RemoveEntry(string? bookId, string chinese)
    {
        chinese = ChineseText.NormalizeKey(chinese);
        var wasAuto = GetEntry(bookId, EntryKind.Name, chinese)?.Auto == true;
        var removed = _entries.Delete(EntryIds.For(bookId, EntryKind.Name, chinese));
        removed |= _entries.Delete(EntryIds.For(bookId, EntryKind.Phrase, chinese));
        if (wasAuto && bookId is not null && _books.Get(bookId) is { } book && !book.IgnoredNames.Contains(chinese, StringComparer.Ordinal))
            _books.Upsert(bookId, book with { IgnoredNames = [.. book.IgnoredNames, chinese] });
        return removed;
    }

    // ---- Names found by the scan -----------------------------------------------------------------------------------

    /// <summary>
    /// Adds the names a scan found to a novel, marked as found: never over anything the user saved (for this novel or
    /// all novels, name or meaning), nor a name the user deleted after an earlier scan. Returns how many were added.
    /// </summary>
    public int SaveFoundNames(string bookId, IEnumerable<(string Chinese, string Vietnamese)> names)
    {
        if (_books.Get(bookId) is not { } book) return 0;
        var ignored = new HashSet<string>(book.IgnoredNames, StringComparer.Ordinal);
        var added = 0;
        foreach (var (raw, vietnamese) in names)
        {
            var chinese = ChineseText.NormalizeKey(raw);
            if (chinese.Length == 0 || vietnamese.Trim().Length == 0 || ignored.Contains(chinese)) continue;
            if (GetEntry(bookId, EntryKind.Name, chinese) is not null || GetEntry(bookId, EntryKind.Phrase, chinese) is not null
                || GetEntry(null, EntryKind.Name, chinese) is not null || GetEntry(null, EntryKind.Phrase, chinese) is not null) continue;
            _entries.Upsert(EntryIds.For(bookId, EntryKind.Name, chinese), new NovelEntry
            {
                BookId = bookId,
                Kind = EntryKind.Name,
                Chinese = chinese,
                Vietnamese = vietnamese.Trim(),
                UpdatedAt = Now,
                Auto = true,
            });
            added++;
        }
        return added;
    }

    /// <summary>Removes every name the scan added to a novel (the ones the user edited are theirs and stay).</summary>
    public int RemoveFoundNames(string bookId)
    {
        var ids = new List<string>();
        lock (_gate)
            ids.AddRange(Index().Where(e => e.Value.BookId == bookId && e.Value.Auto).Select(e => e.Key));
        foreach (var id in ids) _entries.Delete(id);
        return ids.Count;
    }

    public int FoundNameCount(string bookId)
    {
        lock (_gate) return Index().Values.Count(e => e.BookId == bookId && e.Auto);
    }

    /// <summary>The reader said a suggested word is not a name: later scans leave it out.</summary>
    public void IgnoreName(string bookId, string chinese)
    {
        chinese = ChineseText.NormalizeKey(chinese);
        if (_books.Get(bookId) is { } book && chinese.Length > 0 && !book.IgnoredNames.Contains(chinese, StringComparer.Ordinal))
            _books.Upsert(bookId, book with { IgnoredNames = [.. book.IgnoredNames, chinese] });
    }

    public void MarkNamesScanned(string bookId)
    {
        if (_books.Get(bookId) is { } book) _books.Upsert(bookId, book with { NamesScannedAt = Now });
    }

    /// <summary>Adds the lines of a Names.txt-style file; existing entries are replaced. Returns how many were added.</summary>
    public int ImportEntries(string? bookId, EntryKind kind, string text)
    {
        var count = 0;
        foreach (var (key, value) in Dictionaries.PhraseDictionary.ParseLines(text))
        {
            SaveEntry(bookId, kind, key, ChineseText.FirstMeaning(value));
            count++;
        }
        return count;
    }

    // ---- Progress --------------------------------------------------------------------------------------------------

    public NovelProgress? Progress(string bookId) => _progress.Get(bookId);

    public void SaveProgress(string bookId, int chapter, int paragraph, string device, int sentence = 0, int paragraphCount = 0)
    {
        if (_books.Get(bookId) is null) return;
        _progress.Upsert(bookId, new NovelProgress
        {
            Chapter = chapter,
            Paragraph = paragraph,
            Sentence = sentence,
            ParagraphCount = paragraphCount,
            UpdatedAt = Now,
            Device = device,
        });
    }

    /// <summary>The novel read most recently on any device, or the newest one when none was read.</summary>
    public string? LastReadBookId() => Books().FirstOrDefault()?.Id;

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private IEnumerable<string> EntryIdsOf(string bookId)
    {
        lock (_gate)
            return Index().Where(e => e.Value.BookId == bookId).Select(e => e.Key).ToList();
    }

    private Dictionary<string, NovelEntry> Index()
    {
        if (_entryIndex is not null) return _entryIndex;
        _entryIndex = new Dictionary<string, NovelEntry>(StringComparer.Ordinal);
        foreach (var item in _entries.All()) _entryIndex[item.Id] = item.Value;
        return _entryIndex;
    }

    private void Reindex(IReadOnlyList<string> ids)
    {
        lock (_gate)
        {
            if (_entryIndex is null) return;
            foreach (var id in ids)
            {
                if (_entries.Get(id) is { } entry) _entryIndex[id] = entry;
                else _entryIndex.Remove(id);
            }
        }
    }

    private static string CleanTitle(string title, string fileName)
    {
        title = title.Trim();
        if (title.Length == 0) title = Path.GetFileNameWithoutExtension(fileName).Trim();
        if (title.Length == 0) title = "Untitled";
        return title.Length > NovelBook.MaxTitleLength ? title[..NovelBook.MaxTitleLength] : title;
    }
}
