namespace Helm.Tools.Review;

/// <summary>
/// The items on this device, newest first, and what Hùng does to them. Storage (the item folders, the synced saved
/// items) sits behind it; this demo-ready version keeps them in memory.
/// </summary>
public sealed class ReviewBook(Func<DateTimeOffset> now)
{
    /// <summary>A temporary item nobody touched for this long is deleted (by the device that holds it).</summary>
    public static readonly TimeSpan SweepAfter = TimeSpan.FromDays(7);

    private readonly List<ReviewItem> _items = [];

    public event Action? Changed;

    public IReadOnlyList<ReviewItem> Items => _items.OrderByDescending(i => i.ShownAt).ToList();

    public ReviewItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);

    /// <summary>Adds a new item, or shows an item again: the old answer moves to the history.</summary>
    public void Show(ReviewItem item)
    {
        var old = Get(item.Id);
        if (old is not null)
        {
            _items.Remove(old);
            var history = old.Answer is null ? old.History : [.. old.History, old.Answer];
            item = item with { History = history, Saved = old.Saved };
        }
        _items.Add(item with { TouchedAt = item.ShownAt });
        Changed?.Invoke();
    }

    public void Touch(string id) => Update(id, i => i with { TouchedAt = now() }, notify: false);

    /// <summary>Hùng's replies to the item's questions, sent together.</summary>
    public void Answer(string id, IEnumerable<ReviewReply> replies) => Update(id, i => i with
    {
        Answer = new ReviewAnswer(now(), replies
            .Select(r => r with { Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim() })
            .ToList()),
        TouchedAt = now(),
    });

    /// <summary>One question, one choice (tests, demos).</summary>
    public void Answer(string id, string choice, string? note = null) =>
        Answer(id, [new ReviewReply(Get(id)?.Asks.FirstOrDefault()?.Text ?? "", choice, note)]);

    public void Save(string id) => Update(id, i => i with { Saved = true });

    public bool Delete(string id)
    {
        var removed = _items.RemoveAll(i => i.Id == id) > 0;
        if (removed) Changed?.Invoke();
        return removed;
    }

    /// <summary>Deletes temporary items untouched for <see cref="SweepAfter"/>; returns how many.</summary>
    public int Sweep()
    {
        var limit = now() - SweepAfter;
        var count = _items.RemoveAll(i => !i.Saved && i.TouchedAt < limit);
        if (count > 0) Changed?.Invoke();
        return count;
    }

    private void Update(string id, Func<ReviewItem, ReviewItem> change, bool notify = true)
    {
        var index = _items.FindIndex(i => i.Id == id);
        if (index < 0) return;
        _items[index] = change(_items[index]);
        if (notify) Changed?.Invoke();
    }
}
