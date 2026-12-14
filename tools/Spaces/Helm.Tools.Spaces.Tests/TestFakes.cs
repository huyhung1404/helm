using Helm.Sdk.Data;
using Helm.Sdk.Shell;

namespace Helm.Tools.Spaces.Tests;

internal sealed class MemoryBlobs : IToolBlobs
{
    private readonly Dictionary<string, byte[]> _files = [];

    public async Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        using var copy = new MemoryStream();
        await source.CopyToAsync(copy, ct);
        var id = Guid.NewGuid().ToString("N");
        _files[id] = copy.ToArray();
        return new ToolBlob(id, copy.Length, 1 << 16, 1, [1, 2, 3]);
    }

    public async Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default) =>
        await destination.WriteAsync(_files[blob.Id], ct);

    public bool IsCached(ToolBlob blob) => _files.ContainsKey(blob.Id);
}

internal sealed class NowShell : IToolShell
{
    public void Notify(string title, string message) { }
    public void Post(Action action) => action();
    public void OpenTool(string id) { }
}

internal sealed class MemorySettings : IToolSettingsStore<SpacesSettings>
{
    public SpacesSettings Current { get; } = new();
    public void Update(Action<SpacesSettings> change) => change(Current);
    public event EventHandler<SpacesSettings>? Changed { add { } remove { } }
}
