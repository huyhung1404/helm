using System.Text.Json;
using Helm.Sdk.Data;

namespace Helm.Tools.Spaces.Tests;

/// <summary>Synced collections in memory (records go through JSON, as they would on disk).</summary>
public sealed class MemoryData : IToolData
{
    private readonly Dictionary<string, object> _collections = [];

    public IToolCollection<T> Collection<T>(ToolCollectionOptions<T> options) where T : class
    {
        if (!_collections.TryGetValue(options.Name, out var c)) _collections[options.Name] = c = new MemoryCollection<T>(options.Name);
        return (IToolCollection<T>)c;
    }

    private sealed class MemoryCollection<T>(string name) : IToolCollection<T> where T : class
    {
        private readonly SortedDictionary<string, string> _items = new(StringComparer.Ordinal);
        private int _next;

        public string Name => name;

        public T? Get(string id) => _items.TryGetValue(id, out var json) ? JsonSerializer.Deserialize<T>(json) : null;

        public IReadOnlyList<ToolItem<T>> All() => _items.Select(i => new ToolItem<T>(i.Key, JsonSerializer.Deserialize<T>(i.Value)!, DateTimeOffset.UtcNow)).ToList();

        public void Upsert(string id, T value)
        {
            _items[id] = JsonSerializer.Serialize(value);
            Changed?.Invoke(this, new ToolDataChangedEventArgs([id], false));
        }

        public string Add(T value)
        {
            var id = $"{++_next:D6}";
            Upsert(id, value);
            return id;
        }

        public bool Delete(string id)
        {
            if (!_items.Remove(id)) return false;
            Changed?.Invoke(this, new ToolDataChangedEventArgs([id], false));
            return true;
        }

        public event EventHandler<ToolDataChangedEventArgs>? Changed;
    }
}
