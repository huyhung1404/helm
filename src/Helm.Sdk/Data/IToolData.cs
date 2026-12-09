using System.Text.Json.Nodes;

namespace Helm.Sdk.Data;

/// <summary>The tool's synced data: end-to-end encrypted, on every device the user connected, readable offline.</summary>
public interface IToolData
{
    /// <summary>
    /// The collection <paramref name="options"/> names ("&lt;id&gt;.&lt;name&gt;"); the same instance for the same name.
    /// </summary>
    /// <exception cref="ArgumentException">The name does not start with the tool's prefix.</exception>
    IToolCollection<T> Collection<T>(ToolCollectionOptions<T> options) where T : class;
}

/// <summary>A synced set of records. Reads and writes are local and immediate; syncing happens in the background.</summary>
public interface IToolCollection<T> where T : class
{
    string Name { get; }

    T? Get(string id);

    /// <summary>All live records, ordered by id.</summary>
    IReadOnlyList<ToolItem<T>> All();

    /// <summary>Creates or replaces a record.</summary>
    void Upsert(string id, T value);

    /// <summary>Adds a record under a new time-sortable id and returns the id.</summary>
    string Add(T value);

    /// <returns>False when there was no live record with that id.</returns>
    bool Delete(string id);

    /// <summary>After local writes (on the writing thread) and after syncs (on a background thread).</summary>
    event EventHandler<ToolDataChangedEventArgs>? Changed;
}

public sealed record ToolItem<T>(string Id, T Value, DateTimeOffset UpdatedAt);

public sealed class ToolDataChangedEventArgs(IReadOnlyList<string> ids, bool fromOtherDevice) : EventArgs
{
    public IReadOnlyList<string> Ids { get; } = ids;

    /// <summary>The change came from another device (else: written here).</summary>
    public bool FromOtherDevice { get; } = fromOtherDevice;
}

public enum ToolConflictPolicy
{
    /// <summary>The later edit wins. Settings-like records.</summary>
    LastWriterWins,

    /// <summary>Both edits stay (the losing one as a copy): no text is lost. Documents.</summary>
    KeepBoth,

    /// <summary>The server wins. Append-only records that are never edited.</summary>
    RemoteWins,
}

public sealed class ToolCollectionOptions<T> where T : class
{
    /// <summary>"&lt;tool id&gt;.&lt;name&gt;", e.g. "flow.nodes".</summary>
    public required string Name { get; init; }

    /// <summary>Bump when the record's JSON changes incompatibly, and upgrade older records in <see cref="Migrate"/>.</summary>
    public int SchemaVersion { get; init; } = 1;

    public ToolConflictPolicy ConflictPolicy { get; init; } = ToolConflictPolicy.LastWriterWins;

    /// <summary>KeepBoth: turns the losing edit into its copy (e.g. "(conflict)" in the title).</summary>
    public Func<T, T>? CreateConflictCopy { get; init; }

    /// <summary>Upgrades a record stored with an older schema (the int) to <see cref="SchemaVersion"/>, on read.</summary>
    public Func<JsonNode, int, JsonNode>? Migrate { get; init; }

    /// <summary>A pull that would delete many records waits for the user (General → Sync).</summary>
    public bool GuardDeletions { get; init; }

    /// <summary>Another device waits for these records: a write syncs at once instead of after the usual pause.</summary>
    public bool Urgent { get; init; }

    /// <summary>
    /// The ids of the files (<see cref="ToolBlob.Id"/>) a record holds: a record is sent only after its files are
    /// uploaded, and a file no live record names any more is deleted. Since SDK 1.3.
    /// </summary>
    public Func<T, IEnumerable<string>>? BlobReferences { get; init; }
}
