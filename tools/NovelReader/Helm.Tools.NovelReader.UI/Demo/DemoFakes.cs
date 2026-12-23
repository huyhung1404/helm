using System.Text.Json;
using Avalonia.Threading;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Helm.Tools.NovelReader.Host;

namespace Helm.Tools.NovelReader.Demo;

// Stand-ins for what Helm gives the tool, for the Gallery and the tests: everything in memory, nothing synced.

/// <summary>A synced collection in memory (records go through JSON, as they would on disk).</summary>
public sealed class MemoryCollection<T>(string name = "demo") : IToolCollection<T> where T : class
{
    private readonly SortedDictionary<string, string> _items = new(StringComparer.Ordinal);
    private long _next = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;

    public string Name => name;

    public T? Get(string id)
    {
        lock (_items) return _items.TryGetValue(id, out var json) ? JsonSerializer.Deserialize<T>(json) : null;
    }

    public IReadOnlyList<ToolItem<T>> All()
    {
        lock (_items) return _items.Select(i => new ToolItem<T>(i.Key, JsonSerializer.Deserialize<T>(i.Value)!, DateTimeOffset.UtcNow)).ToList();
    }

    public void Upsert(string id, T value)
    {
        lock (_items) _items[id] = JsonSerializer.Serialize(value);
        Changed?.Invoke(this, new ToolDataChangedEventArgs([id], false));
    }

    public string Add(T value)
    {
        var id = Interlocked.Increment(ref _next).ToString("x", System.Globalization.CultureInfo.InvariantCulture);
        Upsert(id, value);
        return id;
    }

    public bool Delete(string id)
    {
        lock (_items)
            if (!_items.Remove(id)) return false;
        Changed?.Invoke(this, new ToolDataChangedEventArgs([id], false));
        return true;
    }

    /// <summary>As a change that came from another device.</summary>
    public void RaiseFromOtherDevice(params string[] ids) => Changed?.Invoke(this, new ToolDataChangedEventArgs(ids, true));

    public event EventHandler<ToolDataChangedEventArgs>? Changed;
}

/// <summary>Files in memory, every one on this device and none waiting for an upload.</summary>
public sealed class MemoryBlobs : IToolBlobs, IToolBlobCache
{
    private readonly Dictionary<string, byte[]> _files = [];

    public event EventHandler<string>? Uploaded
    {
        add { }
        remove { }
    }

    public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        using var memory = new MemoryStream();
        await source.CopyToAsync(memory, ct).ConfigureAwait(false);
        var id = Guid.NewGuid().ToString("N");
        lock (_files) _files[id] = memory.ToArray();
        progress?.Report(1);
        return new ToolBlob(id, memory.Length, (int)Math.Max(1, memory.Length), 1, new byte[32]);
    }

    public async Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        byte[]? bytes;
        lock (_files) _files.TryGetValue(blob.Id, out bytes);
        if (bytes is null) throw new ToolBlobUnavailableException("Not on this device.");
        await destination.WriteAsync(bytes, ct).ConfigureAwait(false);
        progress?.Report(1);
    }

    public bool IsCached(ToolBlob blob)
    {
        lock (_files) return _files.ContainsKey(blob.Id);
    }

    public bool IsPending(string id) => false;

    public void Evict(string id)
    {
    }

    public void Discard(string id)
    {
        lock (_files) _files.Remove(id);
    }
}

/// <summary>A settings store in memory.</summary>
public sealed class MemorySettings<T> : IToolSettingsStore<T> where T : class, new()
{
    public T Current { get; } = new();

    public void Update(Action<T> change)
    {
        change(Current);
        Changed?.Invoke(this, Current);
    }

    public event EventHandler<T>? Changed;
}

public sealed class DemoFolders(string root) : INovelFolders
{
    public string Root { get; } = root;
}

public sealed class DemoUi : IUiDispatcher
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public Task InvokeAsync(Action action) => Dispatcher.UIThread.InvokeAsync(action).GetTask();
}

/// <summary>Says yes to every question.</summary>
public sealed class YesDialogs : IDialogService
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText) => Task.FromResult(true);
}

public sealed class NoClipboard : IClipboardService
{
    public void SetText(string text)
    {
    }
}

public sealed class NoLauncher : IProcessLauncher
{
    public void OpenFolder(string path)
    {
    }

    public void OpenUrl(string url)
    {
    }
}

public sealed class DemoDevice(string name = "HUNG-PC") : IDeviceInfo
{
    public string DeviceName { get; } = name;
}

/// <summary>Vocabulary, as a held sentence's words go to it.</summary>
public sealed class DemoCapture : IToolCapture
{
    public List<string> Captured { get; } = [];

    public bool Has(string targetId) => targetId == HeldSentenceViewModel.VocabularyTarget;

    public ToolCaptureResult Capture(string targetId, string text)
    {
        Captured.Add(text);
        return new ToolCaptureResult(true, "Added");
    }
}
