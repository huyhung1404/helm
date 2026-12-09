using System.Diagnostics;
using Helm.Core.Sync;
using Helm.Sdk.Shell;
using Helm.ToolHost;

namespace Helm.Tests.Tools;

/// <summary>SDK 1.3: a tool's own folder, synced files, navigation with an argument, windows, web pages.</summary>
public sealed class ToolSdk13Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-sdk13-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _owned = [];

    public void Dispose()
    {
        foreach (var owned in Enumerable.Reverse(_owned)) owned.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private BlobStore Store(string name)
    {
        var db = new SyncDatabase(Path.Combine(_dir, name, "replica.db"), TestKeys.Local);
        _owned.Add(db);
        return new BlobStore(db, new NullBlobTransport(), Path.Combine(_dir, name, "blobs"));
    }

    [Fact]
    public void Storage_is_made_on_first_use()
    {
        var folder = Path.Combine(_dir, "tool", "files");
        Assert.False(Directory.Exists(folder));
        Assert.Equal(folder, new ToolStorage(folder).Directory);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task A_dev_build_writes_files_to_its_fork_and_reads_real_ones_it_lacks()
    {
        var real = Store("real");
        var fork = Store("fork");
        var fromReal = ToolBlobs.From(await real.ImportAsync(new MemoryStream("real picture"u8.ToArray())));

        var blobs = new ToolBlobs(fork, real);
        var mine = await blobs.PutAsync(new MemoryStream("new picture"u8.ToArray()));

        Assert.True(fork.IsCached(ToolBlobs.To(mine)));
        Assert.False(real.IsCached(ToolBlobs.To(mine)));
        Assert.True(blobs.IsCached(fromReal));

        var read = new MemoryStream();
        await blobs.ReadAsync(fromReal, read);
        Assert.Equal("real picture", System.Text.Encoding.UTF8.GetString(read.ToArray()));
        // The key never shows in a log line.
        Assert.EndsWith("key ***)", mine.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(mine.Key), mine.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Navigation_opens_the_tab_then_passes_the_argument()
    {
        var shell = new FakeShell();
        var navigation = new ToolNavigation("review", shell);
        var got = new List<string>();
        navigation.Requested += a =>
        {
            Assert.Equal(["review"], shell.Opened);
            got.Add(a);
        };
        navigation.Show("item-42");
        navigation.Show();
        Assert.Equal(["item-42"], got);
        Assert.Equal(["review", "review"], shell.Opened);
    }

    [Fact]
    public void Windows_are_one_per_key_remember_per_kind_and_all_close_with_the_tool()
    {
        var host = new FakeWindowHost();
        var windows = new ToolWindows("review", host);
        var closed = new List<string>();
        windows.Closed += closed.Add;

        windows.Open("item-1", "A", () => null!);
        windows.Open("item-1", "A", () => throw new InvalidOperationException("an open window is only brought in front"));
        windows.Open("item-2", "B", () => null!);
        Assert.Equal(["review.item", "review.item"], host.Opened.Select(w => w.Placement));
        Assert.Equal(1, host.Opened[0].Fronted);

        host.Opened[1].Close();
        Assert.Equal(["item-2"], closed);
        Assert.False(windows.IsOpen("item-2"));

        windows.CloseAll();
        Assert.Equal(["item-2", "item-1"], closed);
        Assert.False(windows.IsOpen("item-1"));
    }

    [Fact]
    public void A_phone_has_no_windows()
    {
        var windows = new ToolWindows("review", null);
        Assert.False(windows.IsSupported);
        windows.Open("item-1", "A", () => throw new InvalidOperationException("never made"));
        Assert.False(windows.IsOpen("item-1"));
    }

    [Fact]
    public void A_web_page_sees_only_its_folder()
    {
        var folder = Path.Combine(_dir, "page");
        Directory.CreateDirectory(Path.Combine(folder, "img"));
        File.WriteAllText(Path.Combine(folder, "index.html"), "<p>hi</p>");
        File.WriteAllText(Path.Combine(folder, "img", "a b.png"), "png");
        File.WriteAllText(Path.Combine(_dir, "secret.txt"), "no");

        Assert.Equal(Path.Combine(folder, "index.html"), ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "index.html?x=1#top"));
        Assert.Equal(Path.Combine(folder, "img", "a b.png"), ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "img/a%20b.png"));
        Assert.Null(ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "../secret.txt"));
        Assert.Null(ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "%2E%2E%2Fsecret.txt"));
        Assert.Null(ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "missing.html"));
        Assert.Null(ToolWebFiles.FileFor(folder, "https://example.com/index.html"));
        Assert.Equal(ToolWebFiles.Origin + "img/a%20b.png", ToolWebFiles.UrlOf("img\\a b.png"));
        Assert.Equal("image/png", ToolWebFiles.ContentType("x.PNG"));
    }

    [Fact]
    public void A_web_page_never_reaches_through_a_junction()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Path.Combine(_dir, "page");
        var outside = Path.Combine(_dir, "outside");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "no");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(folder, "link")}\" \"{outside}\"")
               { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }))
            mklink!.WaitForExit();
        Assert.True(File.Exists(Path.Combine(folder, "link", "secret.txt")));

        Assert.Null(ToolWebFiles.FileFor(folder, ToolWebFiles.Origin + "link/secret.txt"));
        // Removes the link only (not what it points at), before the folder is cleaned up.
        Directory.Delete(Path.Combine(folder, "link"));
    }

    [Fact]
    public void A_page_outside_its_folder_is_refused()
    {
        var made = new List<ToolWebPage>();
        var web = new ToolWebView(page =>
        {
            made.Add(page);
            return null!;
        });
        var folder = Path.Combine(_dir, "page");
        Assert.Throws<ArgumentException>(() => web.Create(new ToolWebPage(folder, "../secret.html")));
        web.Create(new ToolWebPage(folder, "sub\\plan.html"));
        Assert.Equal("sub/plan.html", made.Single().File);
        Assert.False(new ToolWebView(null).IsSupported);
    }

    private sealed class FakeShell : IToolShell
    {
        public List<string> Opened { get; } = [];
        public void Notify(string title, string message) { }
        public void Post(Action action) => action();
        public void OpenTool(string id) => Opened.Add(id);
    }

    private sealed class FakeWindowHost : IToolWindowHost
    {
        public List<FakeWindow> Opened { get; } = [];

        public IToolWindowHandle Open(string placementKey, string title, Avalonia.Controls.Control content)
        {
            var window = new FakeWindow(placementKey);
            Opened.Add(window);
            return window;
        }
    }

    private sealed class FakeWindow(string placement) : IToolWindowHandle
    {
        private bool _closed;
        public string Placement { get; } = placement;
        public int Fronted { get; private set; }
        public event Action? Closed;
        public void BringToFront() => Fronted++;

        public void Close()
        {
            if (_closed) return;
            _closed = true;
            Closed?.Invoke();
        }
    }
}
