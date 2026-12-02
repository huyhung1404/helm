using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

/// <summary>
/// How the overview is laid out (synced record in <c>wallet.overview</c>, one for every device): the cards in the order
/// the user put them (card keys: "money", "bill:&lt;id&gt;"…) and the sizes they gave some ("2x1"). A card not in the order is
/// placed where Helm suggests; one not in the sizes has its default size.
/// </summary>
public sealed record OverviewLayout
{
    public IReadOnlyList<string> Order { get; init; } = [];

    public IReadOnlyDictionary<string, string> Sizes { get; init; } = new Dictionary<string, string>();
}

/// <summary>The overview's layout on top of Helm Sync: the latest change wins. Callable from any thread.</summary>
public sealed class OverviewLayoutBook
{
    public const string Collection = "wallet.overview";

    private const string Id = "layout";

    private readonly ISyncedCollection<OverviewLayout> _layouts;
    private readonly object _gate = new();

    public OverviewLayoutBook(ISyncedCollection<OverviewLayout> layouts)
    {
        _layouts = layouts;
        _layouts.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changed here or on another device (any thread).</summary>
    public event EventHandler? Changed;

    public OverviewLayout Current => _layouts.Get(Id) ?? new OverviewLayout();

    /// <summary>Nothing laid out yet (a device's own order can be brought in).</summary>
    public bool IsEmpty => _layouts.Get(Id) is null;

    public void Update(Func<OverviewLayout, OverviewLayout> change)
    {
        lock (_gate)
        {
            var before = Current;
            var after = change(before);
            if (after.Order.SequenceEqual(before.Order) && after.Sizes.Count == before.Sizes.Count && after.Sizes.All(p => before.Sizes.TryGetValue(p.Key, out var v) && v == p.Value))
                return;
            _layouts.Upsert(Id, after);
        }
    }
}
