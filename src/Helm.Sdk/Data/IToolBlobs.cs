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

/// <summary>
/// The local side of <see cref="IToolBlobs"/>: dropping a file's copy on this device, forgetting a file at once, and
/// hearing when one reached the server. Since SDK 1.5; in services as itself wherever <see cref="IToolBlobs"/> is.
/// </summary>
public interface IToolBlobCache
{
    /// <summary>Raised on any thread with a file's id once it was uploaded.</summary>
    event EventHandler<string>? Uploaded;

    /// <summary>Whether a file made on this device is still waiting for its upload.</summary>
    bool IsPending(string id);

    /// <summary>Drops this device's copy of an uploaded file (it is fetched again when read).</summary>
    void Evict(string id);

    /// <summary>
    /// Forgets a file no record names any more, now: its copy here goes, and one not uploaded yet never is (one already
    /// on the server is collected later).
    /// </summary>
    void Discard(string id);
}

/// <summary>A file is on neither this device nor the server (not uploaded yet, or sync is off). Since SDK 1.5.</summary>
public sealed class ToolBlobUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A file is larger than the sync server accepts; the message says so in the user's words. Since SDK 1.5.</summary>
public sealed class ToolBlobTooLargeException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The sync server could not be reached as asked (signed out, refused, a server error). Since SDK 1.5.</summary>
public sealed class ToolSyncException(string message, Exception? inner = null) : Exception(message, inner);
