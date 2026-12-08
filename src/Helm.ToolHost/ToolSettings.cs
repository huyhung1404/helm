using System.Collections.Concurrent;
using System.Text.Json;
using Helm.Sdk.Data;

namespace Helm.ToolHost;

/// <summary>A tool's device settings: one JSON file per store in the tool's settings folder.</summary>
internal sealed class ToolSettings(string directory) : IToolSettings
{
    private readonly ConcurrentDictionary<string, object> _stores = new(StringComparer.Ordinal);

    public IToolSettingsStore<T> Get<T>(string name) where T : class, new()
    {
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new ArgumentException($"Bad settings name “{name}”.", nameof(name));
        return (IToolSettingsStore<T>)_stores.GetOrAdd(name, _ => new Store<T>(Path.Combine(directory, name + ".json")));
    }

    private sealed class Store<T> : IToolSettingsStore<T> where T : class, new()
    {
        private readonly string _file;
        private readonly object _gate = new();

        public Store(string file)
        {
            _file = file;
            Current = Read();
        }

        public T Current { get; private set; }

        public event EventHandler<T>? Changed;

        public void Update(Action<T> change)
        {
            lock (_gate)
            {
                change(Current);
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                var temp = _file + ".tmp";
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(Current, ToolManifest.Json));
                File.Move(temp, _file, overwrite: true);
            }
            Changed?.Invoke(this, Current);
        }

        private T Read()
        {
            try
            {
                return File.Exists(_file) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(_file), ToolManifest.Json) ?? new T() : new T();
            }
            catch (JsonException)
            {
                // A file from an older shape that no longer reads: start from the defaults rather than fail the tool.
                return new T();
            }
        }
    }
}
