using Avalonia.Controls;
using Helm.Core.Sync;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;

namespace Helm.ToolHost;

/// <summary>
/// What only the platform can lend a tool (SDK 1.3): windows of its own (a PC) and a web view. The platform's
/// <see cref="IToolShell"/> implements it too; a shell that does not (tests) gives a tool neither.
/// </summary>
public interface IToolPlatform
{
    /// <summary>Opens Helm windows for tools; null on a phone.</summary>
    IToolWindowHost? Windows { get; }

    /// <summary>Makes a web view for a page; null when the device cannot show one.</summary>
    Func<ToolWebPage, Control>? WebView { get; }

    /// <summary>Releasing from Helm (SDK 1.4, the Deploy tool only); null on a device that does not release.</summary>
    ToolReleaseGates? Releases => null;
}

/// <summary>The platform's side of <see cref="IToolWindows"/>.</summary>
public interface IToolWindowHost
{
    /// <summary>Opens a window; its size and place are remembered under <paramref name="placementKey"/>.</summary>
    IToolWindowHandle Open(string placementKey, string title, Control content);
}

public interface IToolWindowHandle
{
    void BringToFront();

    void Close();

    /// <summary>The window closed (by the user or by <see cref="Close"/>).</summary>
    event Action? Closed;
}

/// <summary><see cref="IToolStorage"/>: a folder made on first use.</summary>
internal sealed class ToolStorage(string directory) : IToolStorage
{
    public string Directory
    {
        get
        {
            System.IO.Directory.CreateDirectory(directory);
            return directory;
        }
    }
}

/// <summary>
/// <see cref="IToolBlobs"/> over Helm's blob store. In developer mode new files go to the fork's store (never uploaded),
/// and a file the fork lacks (named by a record copied from the real data) is read from the real store.
/// </summary>
internal sealed class ToolBlobs(BlobStore store, BlobStore? readFallback = null) : IToolBlobs
{
    public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default) =>
        From(await store.ImportAsync(source, progress, ct).ConfigureAwait(false));

    public Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var reference = To(blob);
        var from = readFallback is not null && !store.IsCached(reference) ? readFallback : store;
        return from.ReadAsync(reference, destination, progress, ct);
    }

    public bool IsCached(ToolBlob blob)
    {
        var reference = To(blob);
        return store.IsCached(reference) || readFallback?.IsCached(reference) == true;
    }

    internal static ToolBlob From(BlobRef blob) => new(blob.Id, blob.Size, blob.ChunkSize, blob.ChunkCount, blob.Key);

    internal static BlobRef To(ToolBlob blob) => new(blob.Id, blob.Size, blob.ChunkSize, blob.ChunkCount, blob.Key);
}

/// <summary><see cref="IToolNavigation"/>: the tool's tab in front, then the argument for its page.</summary>
internal sealed class ToolNavigation(string id, IToolShell shell) : IToolNavigation
{
    public event Action<string>? Requested;

    public void Show(string? argument = null) => shell.Post(() =>
    {
        shell.OpenTool(id);
        if (argument is not null) Requested?.Invoke(argument);
    });
}

/// <summary>
/// <see cref="IToolWindows"/>: the tool's windows by its keys. Keys are the tool's own; placement is remembered under
/// "&lt;tool id&gt;.&lt;kind&gt;". Every window closes when the tool goes (<see cref="CloseAll"/>), so nothing of an
/// unloaded tool stays on screen.
/// </summary>
internal sealed class ToolWindows(string toolId, IToolWindowHost? host) : IToolWindows
{
    private readonly Dictionary<string, IToolWindowHandle> _open = new(StringComparer.Ordinal);

    public bool IsSupported => host is not null;

    public event Action<string>? Closed;

    public void Open(string key, string title, Func<Control> content)
    {
        if (host is null) return;
        if (_open.TryGetValue(key, out var open))
        {
            open.BringToFront();
            return;
        }
        var kind = key.Split('-', 2)[0];
        var handle = host.Open($"{toolId}.{kind}", title, content());
        _open[key] = handle;
        handle.Closed += () =>
        {
            if (_open.Remove(key)) Closed?.Invoke(key);
        };
    }

    public bool IsOpen(string key) => _open.ContainsKey(key);

    public void Close(string key)
    {
        if (_open.TryGetValue(key, out var handle)) handle.Close();
    }

    public void CloseAll()
    {
        foreach (var handle in _open.Values.ToList()) handle.Close();
        _open.Clear();
    }
}

/// <summary><see cref="IToolWebView"/> over the platform's web view.</summary>
internal sealed class ToolWebView(Func<ToolWebPage, Control>? create) : IToolWebView
{
    public bool IsSupported => create is not null;

    public Control Create(ToolWebPage page)
    {
        if (create is null) throw new NotSupportedException("This device cannot show web pages.");
        var folder = Path.GetFullPath(page.Folder);
        var file = Path.GetFullPath(Path.Combine(folder, page.File));
        // The page must be inside its folder: "../" cannot widen what the page sees.
        if (!file.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The page is outside its folder.", nameof(page));
        return create(page with { Folder = folder, File = Path.GetRelativePath(folder, file).Replace('\\', '/') });
    }
}
