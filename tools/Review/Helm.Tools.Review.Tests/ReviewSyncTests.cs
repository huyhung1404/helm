using Helm.Sdk.Data;
using Helm.Sdk.Shell;

namespace Helm.Tools.Review.Tests;

/// <summary>P1.5: saved items between two devices (one shared synced collection and blob store, made up).</summary>
public sealed class ReviewSyncTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-review-sync-" + Guid.NewGuid().ToString("N"));
    private readonly SharedRecords _cloud = new();
    private readonly FakeBlobs _blobs = new();
    private readonly DateTimeOffset _now = DateTimeOffset.Parse("2026-12-10T10:00:00+07:00");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class Device
    {
        public required ReviewBook Book { get; init; }
        public required ReviewDisk Disk { get; init; }
        public required ReviewSync Sync { get; init; }
    }

    private Device NewDevice(string name)
    {
        var disk = new ReviewDisk(Path.Combine(_dir, name));
        Device? device = null;
        var sink = new Sink(disk, () => device!.Sync);
        var book = new ReviewBook(() => _now, sink);
        var sync = new ReviewSync(new FakeData(_cloud), _blobs, book, disk, new NowShell());
        device = new Device { Book = book, Disk = disk, Sync = sync };
        sync.Start();
        return device;
    }

    private ReviewItem Item(Device device, string id, params (string Name, string Text)[] files)
    {
        var folder = device.Disk.FolderOf(id);
        Directory.CreateDirectory(folder);
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(folder, name), text);
        var item = new ReviewItem
        {
            Id = id,
            Title = "Fix " + id,
            Project = "QDC",
            ShownAt = _now,
            Body = "Đã sửa.",
            Asks = [new ReviewAsk("Commit?", ["Có", "Không"])],
            Files = files.Select(f => new ReviewFile(f.Name, f.Text.Length)).ToList(),
        };
        device.Book.Show(item);
        return item;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task A_saved_item_reaches_the_other_device_and_its_files_come_when_opened()
    {
        var a = NewDevice("a");
        var b = NewDevice("b");
        Item(a, "fix", ("lv24.png", "png bytes"), ("todo.txt", "1. TC_Race_01"));
        Assert.Null(_cloud.Get("fix"));

        a.Book.Save("fix");
        await Until(() => _cloud.Get("fix") is not null);
        Assert.Equal(["lv24.png", "todo.txt"], _cloud.Get("fix")!.Files.Select(f => f.Path).Order());

        var there = b.Book.Get("fix")!;
        Assert.True(there.Saved);
        Assert.Equal("Fix fix", there.Title);
        Assert.False(File.Exists(Path.Combine(b.Disk.FolderOf("fix"), "todo.txt")));

        b.Sync.Opened("fix");
        await Until(() => File.Exists(Path.Combine(b.Disk.FolderOf("fix"), "todo.txt")));
        Assert.Equal("1. TC_Race_01", File.ReadAllText(Path.Combine(b.Disk.FolderOf("fix"), "todo.txt")));
        Assert.Equal("png bytes", File.ReadAllText(Path.Combine(b.Disk.FolderOf("fix"), "lv24.png")));
    }

    [Fact]
    public async Task An_answer_on_one_device_shows_on_the_other_and_a_delete_goes_everywhere()
    {
        var a = NewDevice("a");
        var b = NewDevice("b");
        Item(a, "fix", ("a.txt", "x"));
        a.Book.Save("fix");
        await Until(() => b.Book.Get("fix") is not null);
        var uploads = _blobs.Puts;

        a.Book.Answer("fix", "Có");
        await Until(() => b.Book.Get("fix")?.Answer is not null);
        Assert.Equal("Có", b.Book.Get("fix")!.Answer!.Replies[0].Choice);
        // The file did not change: it was not uploaded again.
        Assert.Equal(uploads, _blobs.Puts);

        b.Book.Delete("fix");
        Assert.Null(_cloud.Get("fix"));
        Assert.Null(a.Book.Get("fix"));
        Assert.False(Directory.Exists(a.Disk.FolderOf("fix")));
    }

    [Fact]
    public async Task Temporary_items_never_leave_their_device()
    {
        var a = NewDevice("a");
        var b = NewDevice("b");
        Item(a, "temp", ("a.txt", "x"));
        a.Book.Answer("temp", "Có");
        a.Book.Delete("temp");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Null(_cloud.Get("temp"));
        Assert.Null(b.Book.Get("temp"));
        Assert.Equal(0, _blobs.Puts);
    }

    [Fact]
    public async Task Items_saved_before_sync_existed_go_out_at_start()
    {
        var disk = new ReviewDisk(Path.Combine(_dir, "old"));
        var book = new ReviewBook(() => _now, disk);
        book.Show(new ReviewItem { Id = "old", Title = "Old", ShownAt = _now });
        book.Save("old");

        var sync = new ReviewSync(new FakeData(_cloud), _blobs, book, disk, new NowShell());
        sync.Start();
        await Until(() => _cloud.Get("old") is not null);
    }

    [Fact]
    public void A_record_cannot_write_outside_its_item_folder()
    {
        var b = NewDevice("b");
        _cloud.Write(null, "evil", new SavedReview(new ReviewItem { Id = "evil", Title = "Evil", ShownAt = _now, Saved = true },
            [new SavedReviewFile("../../outside.txt", 1, new ToolBlob("x", 1, 1, 1, [1]))]));
        Assert.NotNull(b.Book.Get("evil"));
        b.Sync.Opened("evil");
        Assert.False(File.Exists(Path.Combine(_dir, "outside.txt")));
    }

    // ---- made-up platform ----

    private sealed class Sink(ReviewDisk disk, Func<ReviewSync> sync) : IReviewItemSink
    {
        public void Save(ReviewItem item)
        {
            disk.Save(item);
            sync().Saved(item);
        }

        public void Delete(ReviewItem item)
        {
            disk.Delete(item);
            sync().Deleted(item);
        }
    }

    private sealed class NowShell : IToolShell
    {
        public void Notify(string title, string message) { }
        public void Post(Action action) => action();
        public void OpenTool(string id) { }
    }

    /// <summary>The server: every device's collection sees the others' writes as "from another device".</summary>
    private sealed class SharedRecords
    {
        private readonly Dictionary<string, SavedReview> _records = [];
        private readonly List<FakeCollection> _views = [];

        public SavedReview? Get(string id)
        {
            lock (_records) return _records.GetValueOrDefault(id);
        }

        public IReadOnlyList<string> Ids()
        {
            lock (_records) return _records.Keys.Order().ToList();
        }

        public void Join(FakeCollection view) => _views.Add(view);

        public void Write(FakeCollection? from, string id, SavedReview? value)
        {
            lock (_records)
            {
                if (value is null) _records.Remove(id);
                else _records[id] = value;
            }
            foreach (var view in _views.ToList()) view.Raise(id, fromOtherDevice: view != from);
        }
    }

    private sealed class FakeData(SharedRecords cloud) : IToolData
    {
        public IToolCollection<T> Collection<T>(ToolCollectionOptions<T> options) where T : class
        {
            var view = new FakeCollection(cloud, options.Name);
            cloud.Join(view);
            return (IToolCollection<T>)(object)view;
        }
    }

    private sealed class FakeCollection(SharedRecords cloud, string name) : IToolCollection<SavedReview>
    {
        public string Name => name;
        public SavedReview? Get(string id) => cloud.Get(id);
        public IReadOnlyList<ToolItem<SavedReview>> All() => cloud.Ids().Select(id => new ToolItem<SavedReview>(id, cloud.Get(id)!, DateTimeOffset.Now)).ToList();
        public void Upsert(string id, SavedReview value) => cloud.Write(this, id, value);
        public string Add(SavedReview value) => throw new NotSupportedException();

        public bool Delete(string id)
        {
            if (cloud.Get(id) is null) return false;
            cloud.Write(this, id, null);
            return true;
        }

        public event EventHandler<ToolDataChangedEventArgs>? Changed;

        public void Raise(string id, bool fromOtherDevice) => Changed?.Invoke(this, new ToolDataChangedEventArgs([id], fromOtherDevice));
    }

    private sealed class FakeBlobs : IToolBlobs
    {
        private readonly Dictionary<string, byte[]> _store = [];
        public int Puts { get; private set; }

        public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            var copy = new MemoryStream();
            await source.CopyToAsync(copy, ct);
            var id = Guid.NewGuid().ToString("N");
            lock (_store) _store[id] = copy.ToArray();
            Puts++;
            return new ToolBlob(id, copy.Length, 4096, 1, [1, 2, 3]);
        }

        public async Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            byte[] bytes;
            lock (_store) bytes = _store[blob.Id];
            await destination.WriteAsync(bytes, ct);
        }

        public bool IsCached(ToolBlob blob)
        {
            lock (_store) return _store.ContainsKey(blob.Id);
        }
    }
}
