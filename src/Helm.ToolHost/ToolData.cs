using System.Collections.Concurrent;
using Helm.Core.Sync;
using Helm.Sdk;
using Helm.Sdk.Data;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// A tool's synced data: collections named "&lt;id&gt;.…" only, on Helm's sync engine (or, in developer mode, on the
/// tool's fork). Disposed with the tool, so the engine lets go of a tool that is loaded again.
/// </summary>
internal sealed class ToolData(ToolInfo info, SyncEngine engine, ILoggerFactory loggers) : IToolData, IDisposable
{
    private readonly ConcurrentDictionary<string, object> _collections = new(StringComparer.Ordinal);

    public void Dispose()
    {
        foreach (var collection in _collections.Values) (collection as IDisposable)?.Dispose();
        _collections.Clear();
    }

    public IToolCollection<T> Collection<T>(ToolCollectionOptions<T> options) where T : class
    {
        if (!options.Name.StartsWith(info.DataPrefix, StringComparison.Ordinal) || options.Name.Length == info.DataPrefix.Length)
            throw new ArgumentException($"{info.Name}'s collections must be named “{info.DataPrefix}…” (got “{options.Name}”).", nameof(options));
        return (IToolCollection<T>)_collections.GetOrAdd(options.Name, _ => new ToolCollection<T>(new SyncedCollection<T>(engine, Map(options), loggers.CreateLogger($"Sync.{options.Name}"))));
    }

    private static SyncedCollectionOptions<T> Map<T>(ToolCollectionOptions<T> options) where T : class => new()
    {
        Name = options.Name,
        SchemaVersion = options.SchemaVersion,
        ConflictPolicy = options.ConflictPolicy switch
        {
            ToolConflictPolicy.KeepBoth => SyncConflictPolicy.KeepBoth,
            ToolConflictPolicy.RemoteWins => SyncConflictPolicy.RemoteWins,
            _ => SyncConflictPolicy.LastWriterWins,
        },
        CreateConflictCopy = options.CreateConflictCopy,
        Migrate = options.Migrate,
        GuardDeletions = options.GuardDeletions,
        Urgent = options.Urgent,
        BlobReferences = options.BlobReferences,
    };

    private sealed class ToolCollection<T>(SyncedCollection<T> inner) : IToolCollection<T>, IDisposable where T : class
    {
        public void Dispose()
        {
            lock (_handlers) _handlers.Clear();
            inner.Changed -= Forward;
            inner.Dispose();
        }

        public string Name => inner.Name;

        public T? Get(string id) => inner.Get(id);

        public IReadOnlyList<ToolItem<T>> All() => inner.All().Select(i => new ToolItem<T>(i.Id, i.Value, i.UpdatedAt)).ToList();

        public void Upsert(string id, T value) => inner.Upsert(id, value);

        public string Add(T value) => inner.Add(value);

        public bool Delete(string id) => inner.Delete(id);

        public event EventHandler<ToolDataChangedEventArgs>? Changed
        {
            add
            {
                if (value is null) return;
                lock (_handlers)
                {
                    if (_handlers.Count == 0) inner.Changed += Forward;
                    _handlers.Add(value);
                }
            }
            remove
            {
                if (value is null) return;
                lock (_handlers)
                {
                    _handlers.Remove(value);
                    if (_handlers.Count == 0) inner.Changed -= Forward;
                }
            }
        }

        private readonly List<EventHandler<ToolDataChangedEventArgs>> _handlers = [];

        private void Forward(object? sender, SyncedChangedEventArgs e)
        {
            EventHandler<ToolDataChangedEventArgs>[] handlers;
            lock (_handlers) handlers = [.. _handlers];
            var args = new ToolDataChangedEventArgs(e.Ids, e.Origin == SyncChangeOrigin.Remote);
            foreach (var handler in handlers) handler(this, args);
        }
    }
}
