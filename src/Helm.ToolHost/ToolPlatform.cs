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

    /// <summary>A notification with something to do on a click (SDK 1.5, <see cref="IToolNotifications"/>); by default a plain one.</summary>
    void Notify(string title, string message, Action? onClick) => ((IToolShell)this).Notify(title, message);

    /// <summary>This device's name (SDK 1.5, <see cref="IToolDevice"/>).</summary>
    string DeviceName => Environment.MachineName;

    /// <summary>Quick Capture's targets of the tools that are on (SDK 1.5, <see cref="IToolCapture"/>); read at each call.</summary>
    IEnumerable<Helm.Core.Capture.ICaptureTarget> CaptureTargets => [];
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

/// <summary><see cref="IToolNotifications"/> through the platform (a shell that lends nothing: plain notifications).</summary>
internal sealed class ToolNotifications(IToolShell shell) : IToolNotifications
{
    public void Show(string title, string message, Action? onClick = null)
    {
        if (shell is IToolPlatform platform) platform.Notify(title, message, onClick);
        else shell.Notify(title, message);
    }
}

/// <summary><see cref="IToolDevice"/>.</summary>
internal sealed class ToolDevice(string name) : IToolDevice
{
    public string Name { get; } = name;
}

/// <summary><see cref="IToolCapture"/> over Helm's Quick Capture targets.</summary>
internal sealed class ToolCapture(Func<IEnumerable<Helm.Core.Capture.ICaptureTarget>> targets) : IToolCapture
{
    public bool Has(string targetId) => targets().Any(t => t.Id == targetId);

    public ToolCaptureResult Capture(string targetId, string text)
    {
        if (targets().FirstOrDefault(t => t.Id == targetId) is not { } target) return new ToolCaptureResult(false, "That tool is not on.");
        try
        {
            var result = target.Capture(text);
            return new ToolCaptureResult(result.Saved, result.Message, result.Count, result.Undo);
        }
        catch (Exception ex)
        {
            return new ToolCaptureResult(false, ex.Message);
        }
    }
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
internal sealed class ToolBlobs(BlobStore store, BlobStore? readFallback = null) : IToolBlobs, IToolBlobCache
{
    public event EventHandler<string>? Uploaded
    {
        add => store.Uploaded += value;
        remove => store.Uploaded -= value;
    }

    public bool IsPending(string id) => store.IsPending(id);

    public void Evict(string id) => store.Evict(id);

    public void Discard(string id) => store.Discard(id);

    public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        try
        {
            return From(await store.ImportAsync(source, progress, ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (Sdk(ex) is { } sdk)
        {
            throw sdk;
        }
    }

    public async Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var reference = To(blob);
        var from = readFallback is not null && !store.IsCached(reference) ? readFallback : store;
        try
        {
            await from.ReadAsync(reference, destination, progress, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (Sdk(ex) is { } sdk)
        {
            throw sdk;
        }
    }

    /// <summary>Helm's own blob and sync errors as the SDK's (SDK 1.5), so a tool can tell them apart.</summary>
    private static Exception? Sdk(Exception ex) => ex switch
    {
        BlobUnavailableException => new ToolBlobUnavailableException(ex.Message, ex),
        BlobTooLargeException => new ToolBlobTooLargeException(ex.Message, ex),
        SyncAuthException or SyncRequestException => new ToolSyncException(ex.Message, ex),
        _ => null,
    };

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
