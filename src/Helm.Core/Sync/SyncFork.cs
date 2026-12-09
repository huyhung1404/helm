using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Helm.Core.Sync;

/// <summary>
/// A copy of some collections that never syncs: a tool's test data in developer mode (docs/tool-packages.md §4). It is
/// a replica of its own, in the same format and encrypted the same way as the sync replica, so the tool's code runs on
/// it unchanged through <see cref="Engine"/>; that engine has no transport and never sends anything.
/// </summary>
public sealed class SyncFork : IDisposable
{
    private const string CopiedMeta = "fork_copied_at";
    private readonly SyncDatabase _db;

    private SyncFork(SyncDatabase db, string directory, ILoggerFactory? loggers)
    {
        _db = db;
        Engine = new SyncEngine(db, new NullSyncTransport(), new InMemoryMasterKeyStore(), [], loggers?.CreateLogger<SyncEngine>());
        Blobs = new BlobStore(db, new NullBlobTransport(), Path.Combine(directory, "blobs"), logger: loggers?.CreateLogger<BlobStore>());
    }

    /// <summary>The fork's engine, for <see cref="SyncedCollection{T}"/>. Never configured: every sync is a no-op.</summary>
    public SyncEngine Engine { get; }

    /// <summary>The fork's files: new ones stay here (no transport), never uploaded.</summary>
    public BlobStore Blobs { get; }

    /// <summary>When <see cref="CopyFrom"/> last ran; null for a fork never filled.</summary>
    public DateTimeOffset? CopiedAt =>
        _db.GetMetaValue(CopiedMeta) is { } text && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : null;

    /// <summary>Opens (or creates) the fork in <paramref name="directory"/>, with a local key of its own.</summary>
    public static SyncFork Open(string directory, ISecretProtector protector, ILoggerFactory? loggers = null)
    {
        var key = new ProtectedLocalKeyStore(Path.Combine(directory, "replica.key"), protector).GetOrCreate();
        try
        {
            return new SyncFork(new SyncDatabase(Path.Combine(directory, "replica.db"), key), directory, loggers);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Replaces the fork's records of every collection named "<paramref name="prefix"/>…" with the live records of
    /// <paramref name="real"/>, as stored: no migration runs on the real data. Only reads <paramref name="real"/>.
    /// </summary>
    /// <returns>How many records were copied.</returns>
    public int CopyFrom(SyncEngine real, string prefix)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        var source = real.Database;
        var rows = source.ListCollections()
            .Where(c => c.StartsWith(prefix, StringComparison.Ordinal))
            .SelectMany(source.List)
            .Where(r => !r.Deleted && r.Body is not null)
            .ToList();
        _db.InTransaction(() =>
        {
            foreach (var (collection, id, _, _, _) in _db.ListKeys().Where(k => k.Collection.StartsWith(prefix, StringComparison.Ordinal)))
                _db.Remove(collection, id);
            foreach (var row in rows)
                _db.WriteLocal(row.Collection, row.Id, row.SchemaVersion, row.Body, deleted: false, row.UpdatedAtMs);
            _db.SetMetaValue(CopiedMeta, Engine.Time.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));
        });
        return rows.Count;
    }

    public void Dispose()
    {
        Engine.Dispose();
        _db.Dispose();
    }
}
