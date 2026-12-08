namespace Helm.Tools.Flow.Tests;

/// <summary>An in-memory log, as Helm's synced collection would keep it.</summary>
internal sealed class MemoryLog : IFlowLog
{
    private readonly List<FlowEvent> _events = [];

    public IReadOnlyList<FlowEvent> All() => _events.ToList();

    public void Add(FlowEvent e)
    {
        _events.Add(e);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Another device's events arriving by sync, in their place in the log.</summary>
    public void Insert(int index, FlowEvent e)
    {
        _events.Insert(index, e);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public int Count => _events.Count;

    public event EventHandler? Changed;
}

/// <summary>A clock that moves a minute on each read, so every event has its own time.</summary>
internal sealed class StepClock(DateTimeOffset start)
{
    private DateTimeOffset _now = start;

    public DateTimeOffset Next()
    {
        _now = _now.AddMinutes(1);
        return _now;
    }

    public DateTimeOffset Peek => _now;
}
