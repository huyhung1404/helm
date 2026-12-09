using System.Text.Json.Serialization;

namespace Helm.Sdk.Data;

/// <summary>
/// A file stored through Helm's sync: encrypted on the device with a key of its own, uploaded in chunks, downloaded on
/// another device when read. The key is the file's whole secret, so keep a <see cref="ToolBlob"/> only inside a synced
/// record (which is itself encrypted), and name it in that collection's <see cref="ToolCollectionOptions{T}.BlobReferences"/>.
/// Since SDK 1.3.
/// </summary>
/// <param name="Id">The file's id (what <see cref="ToolCollectionOptions{T}.BlobReferences"/> returns).</param>
/// <param name="Size">The file's length in bytes.</param>
/// <param name="ChunkSize">Bytes per encrypted chunk.</param>
/// <param name="ChunkCount">How many chunks.</param>
/// <param name="Key">The file's key: secret, never shown or logged.</param>
public sealed record ToolBlob(
    string Id,
    long Size,
    int ChunkSize,
    int ChunkCount,
    [property: JsonPropertyName("key")] byte[] Key)
{
    public override string ToString() => $"ToolBlob({Id}, {Size} bytes, key ***)";
}

/// <summary>
/// The tool's large synced files (pictures, documents): a record holds a <see cref="ToolBlob"/>, the file travels
/// beside it. A record is sent only once its files are uploaded, so another device never sees a record without them.
/// A file no live record names any more (see <see cref="ToolCollectionOptions{T}.BlobReferences"/>) is deleted after a
/// grace period. In developer mode new files stay on this device. Since SDK 1.3; in services as itself.
/// </summary>
public interface IToolBlobs
{
    /// <summary>Encrypts and stores a file; it uploads with the next sync. Put the result in a record.</summary>
    Task<ToolBlob> PutAsync(Stream source, IProgress<double>? progress = null, CancellationToken ct = default);

    /// <summary>Writes the file into <paramref name="destination"/>, downloading it first when this device lacks it.</summary>
    Task ReadAsync(ToolBlob blob, Stream destination, IProgress<double>? progress = null, CancellationToken ct = default);

    /// <summary>Whether the file is on this device already (reading it needs no network).</summary>
    bool IsCached(ToolBlob blob);
}
