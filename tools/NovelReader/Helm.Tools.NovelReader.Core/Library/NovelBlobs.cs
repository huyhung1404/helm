using Helm.Sdk.Data;

namespace Helm.Tools.NovelReader.Library;

/// <summary>The novels' files (texts, covers, dictionary files) on Helm's blob store: the SDK's two sides in one place.</summary>
public sealed class NovelBlobs(IToolBlobs blobs, IToolBlobCache cache)
{
    /// <summary>Raised on any thread with a file's id once it was uploaded.</summary>
    public event EventHandler<string>? Uploaded
    {
        add => cache.Uploaded += value;
        remove => cache.Uploaded -= value;
    }

    public Task<ToolBlob> ImportAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default) =>
        blobs.PutAsync(source, progress, ct);

    public Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default) =>
        blobs.ReadAsync(blob, destination, progress, ct);

    public async Task<byte[]> ReadAllAsync(ToolBlob blob, CancellationToken ct = default)
    {
        using var memory = new MemoryStream((int)Math.Min(blob.Size, int.MaxValue));
        await blobs.ReadAsync(blob, memory, null, ct).ConfigureAwait(false);
        return memory.ToArray();
    }

    public bool IsCached(ToolBlob blob) => blobs.IsCached(blob);

    public bool IsPending(string id) => cache.IsPending(id);

    public void Evict(string id) => cache.Evict(id);

    public void Discard(string id) => cache.Discard(id);
}
