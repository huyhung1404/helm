using Helm.Sdk.Data;

namespace Helm.Tools.Flow;

/// <summary>Flow's log in Helm: the synced collection "flow.events", only ever added to.</summary>
public sealed class FlowCollectionLog : IFlowLog
{
    public const string Name = "flow.events";

    private readonly IToolCollection<FlowEvent> _events;

    public FlowCollectionLog(IToolData data)
    {
        _events = data.Collection(new ToolCollectionOptions<FlowEvent>
        {
            Name = Name,
            // Events are never edited: whatever the server has is right.
            ConflictPolicy = ToolConflictPolicy.RemoteWins,
            // Claude and Hùng answer each other through the flow: send at once.
            Urgent = true,
        });
        _events.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ordered by id: the store's ids sort by time, which is the log's order.</summary>
    public IReadOnlyList<FlowEvent> All() => _events.All().Select(i => i.Value).ToList();

    public void Add(FlowEvent e) => _events.Add(e);

    public event EventHandler? Changed;
}

/// <summary>A log in memory: the Gallery's demos and tests.</summary>
public sealed class MemoryFlowLog : IFlowLog
{
    private readonly List<FlowEvent> _events = [];

    public IReadOnlyList<FlowEvent> All()
    {
        lock (_events) return _events.ToList();
    }

    public void Add(FlowEvent e)
    {
        lock (_events) _events.Add(e);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;
}

/// <summary>When this device last looked at each flow (what counts as new), kept on the device.</summary>
public interface IFlowSeen
{
    DateTimeOffset? LastSeen(string flowId);

    void Seen(string flowId, DateTimeOffset at);
}

public sealed class FlowSeenSettings
{
    public Dictionary<string, DateTimeOffset> Seen { get; set; } = [];
}

public sealed class ToolFlowSeen(IToolSettings settings) : IFlowSeen
{
    private readonly IToolSettingsStore<FlowSeenSettings> _store = settings.Get<FlowSeenSettings>("seen");

    public DateTimeOffset? LastSeen(string flowId) => _store.Current.Seen.TryGetValue(flowId, out var at) ? at : null;

    public void Seen(string flowId, DateTimeOffset at) => _store.Update(s => s.Seen[flowId] = at);
}

/// <summary>For the Gallery and tests.</summary>
public sealed class MemoryFlowSeen : IFlowSeen
{
    private readonly Dictionary<string, DateTimeOffset> _seen = [];

    public DateTimeOffset? LastSeen(string flowId) => _seen.TryGetValue(flowId, out var at) ? at : null;

    public void Seen(string flowId, DateTimeOffset at) => _seen[flowId] = at;
}
