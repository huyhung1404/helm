using System.Text.Json;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.Review;

/// <summary>A saved item as it syncs: the item (report, questions, answers) and its files, each a blob.</summary>
public sealed record SavedReview(ReviewItem Item, IReadOnlyList<SavedReviewFile> Files);

/// <param name="Path">The file's path in the item's folder ("lv24.png", "assets/app.js").</param>
public sealed record SavedReviewFile(string Path, long Size, ToolBlob Blob);

/// <summary>
/// P1.5 (docs/review-tool.md, "Sync: saved items only"): a saved item becomes a record of the synced collection
/// <c>review.saved</c>, its files encrypted blobs uploaded before the record goes (IToolBlobs). Another device lists
/// the item at once and downloads its files the first time it is opened. Deleting a saved item deletes it everywhere;
/// a temporary item never leaves its device. UI thread for everything that touches the book.
/// </summary>
public sealed class ReviewSync : IDisposable
{
    public const string Collection = "review.saved";

    private static readonly JsonSerializerOptions Json = new();

    private readonly IToolCollection<SavedReview> _records;
    private readonly IToolBlobs _blobs;
    private readonly ReviewBook _book;
    private readonly ReviewDisk _disk;
    private readonly IToolShell _shell;
    private readonly ILogger? _log;
    private readonly HashSet<string> _downloading = [];
    private readonly SemaphoreSlim _pushing = new(1, 1);
    private bool _applying;

    private readonly Action<string, bool>? _downloadingChanged;

    /// <param name="downloading">An item's files start (true) or stop (false) downloading: the page says so.</param>
    public ReviewSync(IToolData data, IToolBlobs blobs, ReviewBook book, ReviewDisk disk, IToolShell shell, ILogger? log = null,
        Action<string, bool>? downloading = null)
    {
        _downloadingChanged = downloading;
        _blobs = blobs;
        _book = book;
        _disk = disk;
        _shell = shell;
        _log = log;
        _records = data.Collection(new ToolCollectionOptions<SavedReview>
        {
            Name = Collection,
            ConflictPolicy = ToolConflictPolicy.LastWriterWins,
            // A pull that would delete many saved items waits for Hùng (General → Sync).
            GuardDeletions = true,
            BlobReferences = r => r.Files.Select(f => f.Blob.Id),
        });
        _records.Changed += OnRecordsChanged;
    }

    /// <summary>
    /// At start: saved items of other devices come in, and items saved on this device before sync existed go out.
    /// </summary>
    public void Start()
    {
        Apply(_records.All().Select(r => r.Id).ToList());
        foreach (var item in _book.Items.Where(i => i.Saved && _records.Get(i.Id) is null)) Saved(item);
    }

    /// <summary>The book wrote an item: a saved one (newly, or a new answer) is pushed.</summary>
    public void Saved(ReviewItem item)
    {
        if (_applying || !item.Saved) return;
        if (_records.Get(item.Id) is { } record && Same(record.Item, item) && FilesUnchanged(item.Id, record)) return;
        _ = PushAsync(item);
    }

    /// <summary>The book deleted an item: a saved one goes from every device.</summary>
    public void Deleted(ReviewItem item)
    {
        if (_applying || !item.Saved) return;
        _records.Delete(item.Id);
    }

    /// <summary>An item was opened: a saved item that came from another device fetches the files it lacks.</summary>
    public void Opened(string id)
    {
        if (_records.Get(id) is not { } record || _downloading.Contains(id)) return;
        List<SavedReviewFile> missing;
        try
        {
            missing = record.Files.Where(f => !File.Exists(LocalPath(id, f.Path))).ToList();
        }
        catch (InvalidOperationException ex)
        {
            _log?.LogWarning("Review: saved item {Id} refused: {Message}", id, ex.Message);
            return;
        }
        if (missing.Count == 0) return;
        _downloading.Add(id);
        _downloadingChanged?.Invoke(id, true);
        _ = DownloadAsync(id, missing);
    }

    private async Task PushAsync(ReviewItem item)
    {
        await _pushing.WaitAsync().ConfigureAwait(false);
        try
        {
            var old = _records.Get(item.Id);
            var files = new List<SavedReviewFile>();
            var folder = _disk.FolderOf(item.Id);
            if (Directory.Exists(folder))
            {
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (file.Name == ReviewDisk.ItemFile) continue;
                    var path = Path.GetRelativePath(folder, file.FullName).Replace('\\', '/');
                    // A file already uploaded (same path and size) keeps its blob: rounds rarely change old files.
                    if (old?.Files.FirstOrDefault(f => f.Path == path && f.Size == file.Length) is { } same)
                    {
                        files.Add(same);
                        continue;
                    }
                    await using var stream = file.OpenRead();
                    files.Add(new SavedReviewFile(path, file.Length, await _blobs.PutAsync(stream).ConfigureAwait(false)));
                }
            }
            // Files a device that has not downloaded them yet still needs.
            foreach (var kept in old?.Files ?? [])
                if (files.All(f => f.Path != kept.Path) && !File.Exists(LocalPath(item.Id, kept.Path))) files.Add(kept);
            _records.Upsert(item.Id, new SavedReview(ForSync(item), files));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log?.LogWarning("Review: saved item {Id} not synced ({Type}: {Message})", item.Id, ex.GetType().Name, ex.Message);
        }
        finally
        {
            _pushing.Release();
        }
    }

    private async Task DownloadAsync(string id, IReadOnlyList<SavedReviewFile> files)
    {
        try
        {
            foreach (var file in files)
            {
                var target = LocalPath(id, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var part = target + ".part";
                await using (var stream = File.Create(part))
                    await _blobs.ReadAsync(file.Blob, stream).ConfigureAwait(false);
                File.Move(part, target, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException)
        {
            _log?.LogWarning("Review: files of {Id} not downloaded ({Type}: {Message})", id, ex.GetType().Name, ex.Message);
        }
        finally
        {
            _shell.Post(() =>
            {
                _downloading.Remove(id);
                _downloadingChanged?.Invoke(id, false);
                _book.Refresh();
            });
        }
    }

    private void OnRecordsChanged(object? sender, ToolDataChangedEventArgs e)
    {
        if (!e.FromOtherDevice) return;
        var ids = e.Ids.ToList();
        _shell.Post(() => Apply(ids));
    }

    /// <summary>Records written on another device: their items come in, are updated, or leave.</summary>
    private void Apply(IReadOnlyList<string> ids)
    {
        _applying = true;
        try
        {
            foreach (var id in ids)
            {
                var record = _records.Get(id);
                var local = _book.Get(id);
                if (record is null)
                {
                    if (local is { Saved: true }) _book.Delete(id);
                    continue;
                }
                if (local is not null && Same(record.Item, local)) continue;
                _book.Put(record.Item with
                {
                    Saved = true,
                    TouchedAt = local?.TouchedAt ?? record.Item.ShownAt,
                    Inbox = local?.Inbox,
                });
            }
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>What other devices get: no device-local fields.</summary>
    private static ReviewItem ForSync(ReviewItem item) => item with { TouchedAt = default, Inbox = null, Saved = true };

    private static bool Same(ReviewItem a, ReviewItem b) =>
        JsonSerializer.Serialize(ForSync(a), Json) == JsonSerializer.Serialize(ForSync(b), Json);

    private bool FilesUnchanged(string id, SavedReview record)
    {
        var folder = _disk.FolderOf(id);
        if (!Directory.Exists(folder)) return true;
        return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => f.Name != ReviewDisk.ItemFile && !f.Name.EndsWith(".part", StringComparison.Ordinal))
            .All(f => record.Files.Any(r => r.Path == Path.GetRelativePath(folder, f.FullName).Replace('\\', '/') && r.Size == f.Length));
    }

    private string LocalPath(string id, string path)
    {
        var folder = Path.GetFullPath(_disk.FolderOf(id));
        var full = Path.GetFullPath(Path.Combine(folder, path));
        // A record from another device cannot write outside the item's folder.
        if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"A saved file's path leaves its folder: {path}");
        return full;
    }

    public void Dispose() => _records.Changed -= OnRecordsChanged;
}
