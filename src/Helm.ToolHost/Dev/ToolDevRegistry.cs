using System.Text.Json;

namespace Helm.ToolHost.Dev;

/// <summary>A tool in developer mode: where its source is and which project builds it.</summary>
/// <param name="RealData">The build runs on the tool's real data, not a copy (<see cref="ToolInstance.UsesRealData"/>).</param>
public sealed record ToolDevEntry(string Id, string Source, string Project, DateTimeOffset Since, bool RealData = false);

/// <summary>A tool that left developer mode: its test data is kept <see cref="ToolDevRegistry.KeepAfterLeaving"/>.</summary>
public sealed record ToolDevLeft(string Id, DateTimeOffset At);

/// <summary>
/// Which tools are in developer mode on this PC (&lt;data&gt;/dev/tools.json), and which left it lately. Device-local:
/// developer mode is never synced.
/// </summary>
public sealed class ToolDevRegistry(string root)
{
    public static readonly TimeSpan KeepAfterLeaving = TimeSpan.FromDays(7);

    private readonly object _gate = new();

    public string Root { get; } = root;

    private string File => Path.Combine(Root, "tools.json");

    public IReadOnlyList<ToolDevEntry> Tools
    {
        get
        {
            lock (_gate) return Read().Tools;
        }
    }

    public ToolDevEntry? Find(string id) => Tools.FirstOrDefault(t => t.Id == id);

    /// <summary>Where the last build that worked is kept (loaded at Helm's next start).</summary>
    public string BinDirectory(string id) => Path.Combine(Root, id, "bin");

    /// <summary>Where builds go before they are known to work.</summary>
    public string BuildDirectory(string id) => Path.Combine(Root, id, "build");

    public void Add(ToolDevEntry entry)
    {
        lock (_gate)
        {
            var state = Read();
            Write(state with
            {
                Tools = [.. state.Tools.Where(t => t.Id != entry.Id), entry],
                Left = [.. state.Left.Where(l => l.Id != entry.Id)],
            });
        }
    }

    /// <summary>The tool leaves developer mode; its test data is deleted by <see cref="Expired"/> after a week.</summary>
    public void Remove(string id, DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = Read();
            if (state.Tools.All(t => t.Id != id)) return;
            Write(state with
            {
                Tools = [.. state.Tools.Where(t => t.Id != id)],
                Left = [.. state.Left.Where(l => l.Id != id), new ToolDevLeft(id, now)],
            });
        }
    }

    /// <summary>Tools that left developer mode more than a week ago: forgotten here, their folders are the caller's to delete.</summary>
    public IReadOnlyList<string> Expired(DateTimeOffset now)
    {
        lock (_gate)
        {
            var state = Read();
            var expired = state.Left.Where(l => now - l.At > KeepAfterLeaving).Select(l => l.Id).ToList();
            if (expired.Count > 0) Write(state with { Left = [.. state.Left.Where(l => !expired.Contains(l.Id))] });
            return expired;
        }
    }

    private State Read()
    {
        try
        {
            return System.IO.File.Exists(File) ? JsonSerializer.Deserialize<State>(System.IO.File.ReadAllBytes(File), ToolManifest.Json) ?? new State() : new State();
        }
        catch (JsonException)
        {
            return new State();
        }
    }

    private void Write(State state)
    {
        Directory.CreateDirectory(Root);
        var temp = File + ".tmp";
        System.IO.File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state, ToolManifest.Json));
        System.IO.File.Move(temp, File, overwrite: true);
    }

    private sealed record State
    {
        public IReadOnlyList<ToolDevEntry> Tools { get; init; } = [];

        public IReadOnlyList<ToolDevLeft> Left { get; init; } = [];
    }
}
