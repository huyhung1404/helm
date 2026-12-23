using System.Globalization;
using Helm.Core.Services;
using Helm.Core.Sync;
using Helm.Shell.Services;

namespace Helm.Tests;

/// <summary>
/// An in-memory synced collection that can also play "another device" (<see cref="SetRemote"/>). Safe across threads
/// like the real one: an agent job's worker writes from its own task while the asker polls.
/// </summary>
/// <summary>Also the SDK's collection (a tool package's records): the same records, its change events too.</summary>
internal sealed class MemorySynced<T> : ISyncedCollection<T>, Helm.Sdk.Data.IToolCollection<T> where T : class
{
    private EventHandler<Helm.Sdk.Data.ToolDataChangedEventArgs>? _toolChanged;

    event EventHandler<Helm.Sdk.Data.ToolDataChangedEventArgs>? Helm.Sdk.Data.IToolCollection<T>.Changed
    {
        add => _toolChanged += value;
        remove => _toolChanged -= value;
    }

    IReadOnlyList<Helm.Sdk.Data.ToolItem<T>> Helm.Sdk.Data.IToolCollection<T>.All() =>
        All().Select(i => new Helm.Sdk.Data.ToolItem<T>(i.Id, i.Value, i.UpdatedAt)).ToList();

    private readonly SortedDictionary<string, T> _records = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private int _next;

    public string Name => typeof(T).Name;

    public event EventHandler<SyncedChangedEventArgs>? Changed;

    public T? Get(string id)
    {
        lock (_gate) return _records.GetValueOrDefault(id);
    }

    public IReadOnlyList<SyncedItem<T>> All()
    {
        lock (_gate) return _records.Select(r => new SyncedItem<T>(r.Key, r.Value, DateTimeOffset.UnixEpoch)).ToList();
    }

    public void Upsert(string id, T value)
    {
        lock (_gate) _records[id] = value;
        Raise([id], SyncChangeOrigin.Local);
    }

    public string Add(T value)
    {
        var id = Interlocked.Increment(ref _next).ToString("D6", CultureInfo.InvariantCulture);
        Upsert(id, value);
        return id;
    }

    public bool Delete(string id)
    {
        lock (_gate)
            if (!_records.Remove(id)) return false;
        Raise([id], SyncChangeOrigin.Local);
        return true;
    }

    private void Raise(IReadOnlyList<string> ids, SyncChangeOrigin origin)
    {
        Changed?.Invoke(this, new SyncedChangedEventArgs(ids, origin));
        _toolChanged?.Invoke(this, new Helm.Sdk.Data.ToolDataChangedEventArgs(ids, origin == SyncChangeOrigin.Remote));
    }

    /// <summary>A change that arrived from another device (null: deleted there).</summary>
    public void SetRemote(string id, T? value)
    {
        lock (_gate)
        {
            if (value is null) _records.Remove(id);
            else _records[id] = value;
        }
        Raise([id], SyncChangeOrigin.Remote);
    }
}

internal sealed class MemorySyncedLog<T> : ISyncedLog<T> where T : class
{
    private readonly MemorySynced<T> _inner = new();

    public string Name => _inner.Name;

    public event EventHandler<SyncedChangedEventArgs>? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    public string Append(T entry) => _inner.Add(entry);

    public IReadOnlyList<SyncedItem<T>> All() => _inner.All();

    public bool Remove(string id) => _inner.Delete(id);
}

/// <summary>Runs posted work right away, on the calling thread.</summary>
internal sealed class InlineUi : IUiDispatcher, Helm.Tools.NovelReader.Host.IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Runs posted work right away but one at a time, like a UI thread: work posted from background threads (sync
/// events) never runs beside work the test does through <see cref="Run"/>.
/// </summary>
internal sealed class SerialUi : IUiDispatcher
{
    private readonly object _gate = new();

    public bool CheckAccess() => true;

    public void Post(Action action)
    {
        lock (_gate) action();
    }

    public Task InvokeAsync(Action action)
    {
        Post(action);
        return Task.CompletedTask;
    }

    /// <summary>Does what the user would do on the UI thread.</summary>
    public void Run(Action action) => Post(action);

    public T Run<T>(Func<T> read)
    {
        lock (_gate) return read();
    }
}

internal sealed class AcceptDialogs : IDialogService, Helm.Tools.NovelReader.Host.IDialogService
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText) => Task.FromResult(true);
}

internal sealed class MemoryClipboard : IClipboardService, Helm.Tools.NovelReader.Host.IClipboardService
{
    public string? Text { get; private set; }

    public void SetText(string text) => Text = text;
}

/// <summary>A folder under %TEMP% that is deleted with the test.</summary>
internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "helm-tests", Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
