using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helm.Sdk.Data;

namespace Helm.ToolHost;

/// <summary>
/// A tool's device settings: one JSON file per store in the tool's settings folder (settings/&lt;id&gt;/). A built-in
/// tool that became a package finds its old settings: the store called "settings" starts from settings/&lt;id&gt;.json, the
/// file Helm kept them in, until it is first saved.
/// </summary>
internal sealed class ToolSettings(string directory) : IToolSettings
{
    /// <summary>The name of the store that starts from a former built-in tool's settings file.</summary>
    public const string Main = "settings";

    /// <summary>As Helm writes its settings (camelCase, enums as camelCase strings), so a former built-in tool's file reads.</summary>
    private static readonly JsonSerializerOptions Json = new(ToolManifest.Json)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly ConcurrentDictionary<string, object> _stores = new(StringComparer.Ordinal);

    public IToolSettingsStore<T> Get<T>(string name) where T : class, new()
    {
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new ArgumentException($"Bad settings name “{name}”.", nameof(name));
        return (IToolSettingsStore<T>)_stores.GetOrAdd(name, _ => new Store<T>(Path.Combine(directory, name + ".json"),
            name == Main ? directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".json" : null));
    }

    private sealed class Store<T> : IToolSettingsStore<T> where T : class, new()
    {
        private readonly string _file;
        private readonly string? _builtIn;
        private readonly object _gate = new();

        public Store(string file, string? builtIn)
        {
            _file = file;
            _builtIn = builtIn;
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
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(Current, Json));
                File.Move(temp, _file, overwrite: true);
            }
            Changed?.Invoke(this, Current);
        }

        private T Read()
        {
            try
            {
                var file = File.Exists(_file) ? _file : _builtIn is not null && File.Exists(_builtIn) ? _builtIn : null;
                return file is null ? new T() : JsonSerializer.Deserialize<T>(File.ReadAllBytes(file), Json) ?? new T();
            }
            catch (JsonException)
            {
                // A file from an older shape that no longer reads: start from the defaults rather than fail the tool.
                return new T();
            }
        }
    }
}
