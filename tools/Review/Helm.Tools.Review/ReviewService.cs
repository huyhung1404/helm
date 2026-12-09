using Avalonia.Controls;
using Helm.Sdk;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.Review;

/// <summary>Review's settings on this device.</summary>
public sealed class ReviewSettings
{
    public ReviewOpenIn OpenIn { get; set; } = ReviewOpenIn.Tab;
    public double TextSize { get; set; } = 14.5;
    public bool AskBeforeClose { get; set; } = true;
}

/// <summary>Another inbox than the user's (tests).</summary>
public sealed record ReviewInboxRoot(string Path);

/// <summary>The running service, for the MCP tools (made by the tool's services when the tool starts).</summary>
public sealed class ReviewHolder
{
    public ReviewService? Service { get; internal set; }
}

/// <summary>
/// Review while it is on: the items on disk, the page's model, and the inbox (docs/review-tool.md). It watches the
/// inbox (a file watcher, and a scan every 30 s in case the watcher misses one), imports each finished folder off the UI
/// thread, then shows it where Hùng chose (the Review tab, or a window of its own). His answers go back as
/// &lt;item&gt;.answer.md beside the inbox folder. Temporary items untouched for 7 days are deleted at start and every
/// six hours. In developer mode it uses its test data's folder and a separate inbox ("inbox-dev").
/// </summary>
public sealed class ReviewService : IToolBackground, IDisposable
{
    private static readonly TimeSpan ScanEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SweepEvery = TimeSpan.FromHours(6);

    private readonly IToolShell _shell;
    private readonly IToolWindows _windows;
    private readonly IToolNavigation _navigation;
    private readonly IToolSettingsStore<ReviewSettings> _settings;
    private readonly ILogger? _log;
    private readonly SemaphoreSlim _scanning = new(1, 1);
    private FileSystemWatcher? _watcher;
    private Timer? _scanTimer;
    private Timer? _soon;
    private DateTimeOffset _lastSweep;

    public ReviewService(IToolContext context, IToolStorage storage, IToolNavigation navigation, IToolWindows windows, IToolWebView web,
        ReviewHolder holder, ILogger<ReviewService>? log = null, ReviewInboxRoot? inboxRoot = null)
    {
        _shell = context.Shell;
        _windows = windows;
        _navigation = navigation;
        _log = log;
        _settings = context.Settings.Get<ReviewSettings>("review");
        Disk = new ReviewDisk(storage.Directory);
        var inbox = inboxRoot?.Path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".helm", "review",
            context.IsDevelopment ? "inbox-dev" : "inbox");
        Inbox = new ReviewInbox(inbox, Disk, ElevatedFileAccess.Create(), () => DateTimeOffset.Now);
        Book = new ReviewBook(() => DateTimeOffset.Now, new Sink(this));
        Book.Load(Disk.Load(p => _log?.LogWarning("Review item not read: {Problem}", p)));
        _lastSweep = DateTimeOffset.Now;
        Book.Sweep();

        var settings = _settings.Current;
        Model = new ReviewViewModel(Book, new DiskFiles(Disk), () => DateTimeOffset.Now)
        {
            OpenIn = windows.IsSupported ? settings.OpenIn : ReviewOpenIn.Tab,
            TextSize = settings.TextSize,
            AskBeforeClose = settings.AskBeforeClose,
            WindowsSupported = windows.IsSupported,
            WebPage = web.IsSupported ? (folder, file) => web.Create(new ToolWebPage(folder, file)) : null,
        };
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ReviewViewModel.OpenIn) or nameof(ReviewViewModel.TextSize) or nameof(ReviewViewModel.AskBeforeClose))
                _settings.Update(s =>
                {
                    s.OpenIn = Model.OpenIn;
                    s.TextSize = Model.TextSize;
                    s.AskBeforeClose = Model.AskBeforeClose;
                });
        };
        Model.WindowRequested += item => _windows.Open(WindowKey(item.Id), item.Title, () => new ReviewWindowView(Model, item));
        Model.TabRequested += id => _navigation.Show(id);
        Model.ItemClosed += id => _windows.Close(WindowKey(id));
        Model.Answered += OnAnswered;
        navigation.Requested += id => Model.Open(id);
        Model.IsAwaited = item => item.Source is { } source && _awaited.TryGetValue(source, out var count) && count > 0;
        holder.Service = this;
    }

    // Inbox folders ("<project>/<item>") an agent waits on now (review_wait), with how many waits.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _awaited = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>An agent waits on <paramref name="source"/> until the result is disposed.</summary>
    internal IDisposable Await(string source)
    {
        _awaited.AddOrUpdate(source, 1, (_, n) => n + 1);
        return new Waiting(() => _awaited.AddOrUpdate(source, 0, (_, n) => Math.Max(0, n - 1)));
    }

    private sealed class Waiting(Action done) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) done();
        }
    }

    public ReviewBook Book { get; }
    public ReviewDisk Disk { get; }
    public ReviewInbox Inbox { get; }
    public ReviewViewModel Model { get; }

    private static string WindowKey(string id) => "item-" + id;

    public Task StartAsync(CancellationToken ct)
    {
        Directory.CreateDirectory(Inbox.Root);
        _watcher = new FileSystemWatcher(Inbox.Root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
            EnableRaisingEvents = true,
        };
        _watcher.Created += (_, e) => Soon(e.Name);
        _watcher.Renamed += (_, e) => Soon(e.Name);
        _scanTimer = new Timer(_ => _ = ScanAsync(), null, TimeSpan.FromSeconds(1), ScanEvery);
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        _watcher?.Dispose();
        _watcher = null;
        _scanTimer?.Dispose();
        _scanTimer = null;
        _soon?.Dispose();
        _soon = null;
        return Task.CompletedTask;
    }

    public void Dispose() => StopAsync();

    /// <summary>A .ready appeared: scan shortly (the writer may still be closing its files).</summary>
    private void Soon(string? name)
    {
        if (name is null || !name.EndsWith(ReviewFolder.Ready, StringComparison.OrdinalIgnoreCase)) return;
        _soon?.Dispose();
        _soon = new Timer(_ => _ = ScanAsync(), null, TimeSpan.FromMilliseconds(400), Timeout.InfiniteTimeSpan);
    }

    /// <summary>Imports every finished folder of the inbox (one scan at a time).</summary>
    public async Task ScanAsync()
    {
        if (!await _scanning.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            foreach (var folder in Inbox.ReadyFolders())
            {
                var (source, _) = Inbox.SourceOf(folder);
                // The existing item of the same folder is looked up on the UI thread, where the book lives.
                var existing = await OnUi(() => Book.FromSource(source)).ConfigureAwait(false);
                ReviewImport import;
                try
                {
                    import = Inbox.Import(folder, _ => existing);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A writer still holds a file: the next scan tries again.
                    _log?.LogInformation("Review: {Folder} not imported yet ({Type})", source, ex.GetType().Name);
                    continue;
                }
                if (import.Item is not { } item)
                {
                    _log?.LogWarning("Review: {Folder} refused: {Why}", source, string.Join(" ", import.Problems));
                    continue;
                }
                _shell.Post(() => Arrived(item));
            }
            if (DateTimeOffset.Now - _lastSweep > SweepEvery)
            {
                _lastSweep = DateTimeOffset.Now;
                _shell.Post(() => Book.Sweep());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning("Review: the inbox could not be read ({Type})", ex.GetType().Name);
        }
        finally
        {
            _scanning.Release();
        }
    }

    private void Arrived(ReviewItem item)
    {
        Book.Show(item);
        Inbox.DeleteAnswer(item);
        Model.Arrived(item.Id);
    }

    private void OnAnswered(string id)
    {
        if (Book.Get(id) is not { } item) return;
        try
        {
            Inbox.WriteAnswer(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning("Review: the answer to {Id} could not be written ({Type})", id, ex.GetType().Name);
        }
    }

    /// <summary>Runs on the UI thread and returns its result.</summary>
    internal Task<T> OnUi<T>(Func<T> read)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _shell.Post(() =>
        {
            try
            {
                done.SetResult(read());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        return done.Task;
    }

    /// <summary>Writes the book's changes to disk; a deleted item takes its answer file with it.</summary>
    private sealed class Sink(ReviewService service) : IReviewItemSink
    {
        public void Save(ReviewItem item) => service.Disk.Save(item);

        public void Delete(ReviewItem item)
        {
            service.Disk.Delete(item);
            service.Inbox.DeleteAnswer(item);
        }
    }
}

/// <summary>Pictures and text of the items, read from their folders (pictures kept while their file is unchanged).</summary>
internal sealed class DiskFiles(ReviewDisk disk) : IReviewFiles
{
    private readonly Dictionary<string, (DateTime Written, Avalonia.Media.Imaging.Bitmap Bitmap)> _pictures = new(StringComparer.OrdinalIgnoreCase);

    public string Root => disk.Root;

    public string FolderOf(string itemId) => disk.FolderOf(itemId);

    public Avalonia.Media.Imaging.Bitmap? Picture(string itemId, string name)
    {
        var file = Path.Combine(disk.FolderOf(itemId), name);
        if (!File.Exists(file)) return null;
        var written = File.GetLastWriteTimeUtc(file);
        lock (_pictures)
        {
            if (_pictures.TryGetValue(file, out var cached) && cached.Written == written) return cached.Bitmap;
        }
        try
        {
            var bitmap = new Avalonia.Media.Imaging.Bitmap(file);
            lock (_pictures) _pictures[file] = (written, bitmap);
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    public string? Text(string itemId, string name)
    {
        var file = Path.Combine(disk.FolderOf(itemId), name);
        if (!File.Exists(file)) return null;
        using var reader = new StreamReader(file);
        var buffer = new char[2 * 1024 * 1024];
        return new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
    }
}
