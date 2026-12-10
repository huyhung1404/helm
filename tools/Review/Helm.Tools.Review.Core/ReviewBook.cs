namespace Helm.Tools.Review;

/// <summary>Where the book keeps items (their folders on disk); nothing in tests and demos.</summary>
public interface IReviewItemSink
{
    void Save(ReviewItem item);

    void Delete(ReviewItem item);
}

/// <summary>
/// The items on this device, newest first, and what Hùng does to them; every change is written through
/// <paramref name="sink"/>. UI thread (the import hands its items over through it).
/// </summary>
public sealed class ReviewBook(Func<DateTimeOffset> now, IReviewItemSink? sink = null)
{
    /// <summary>A temporary item nobody touched for this long is deleted (by the device that holds it).</summary>
    public static readonly TimeSpan SweepAfter = TimeSpan.FromDays(7);

    private readonly List<ReviewItem> _items = [];

    public event Action? Changed;

    public IReadOnlyList<ReviewItem> Items => _items.OrderByDescending(i => i.ShownAt).ToList();

    public ReviewItem? Get(string id) => _items.FirstOrDefault(i => i.Id == id);

    /// <summary>The item that came from that inbox folder ("&lt;project&gt;/&lt;folder&gt;").</summary>
    public ReviewItem? FromSource(string source) => _items.FirstOrDefault(i => string.Equals(i.Source, source, StringComparison.OrdinalIgnoreCase));

    /// <summary>The items found on disk at start (no write back).</summary>
    public void Load(IEnumerable<ReviewItem> items)
    {
        _items.AddRange(items.Where(i => Get(i.Id) is null));
        Changed?.Invoke();
    }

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
        item = item with { TouchedAt = item.ShownAt };
        _items.Add(item);
        sink?.Save(item);
        Changed?.Invoke();
    }

    /// <summary>An item as another device saved it: added, or put in place of this device's copy (no history merge).</summary>
    public void Put(ReviewItem item)
    {
        var at = _items.FindIndex(i => i.Id == item.Id);
        if (at >= 0) _items[at] = item;
        else _items.Add(item);
        sink?.Save(item);
        Changed?.Invoke();
    }

    /// <summary>Something outside the items changed (their files arrived): views redraw.</summary>
    public void Refresh() => Changed?.Invoke();

    public void Touch(string id) => Update(id, i => i with { TouchedAt = now() }, notify: false);

    /// <summary>Hùng's replies to the item's questions, sent together, and his note for Claude (optional).</summary>
    public void Answer(string id, IEnumerable<ReviewReply> replies, string? note = null) => Update(id, i => i with
    {
        Answer = new ReviewAnswer(now(), replies
            .Select(r => r with { Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim() })
            .ToList(), string.IsNullOrWhiteSpace(note) ? null : note.Trim()),
        TouchedAt = now(),
    });

    /// <summary>One question, one choice (tests, demos).</summary>
    public void Answer(string id, string choice, string? note = null) =>
        Answer(id, [new ReviewReply(Get(id)?.Asks.FirstOrDefault()?.Text ?? "", choice, note)]);

    public void Save(string id) => Update(id, i => i with { Saved = true });

    public bool Delete(string id)
    {
        if (Get(id) is not { } item) return false;
        _items.Remove(item);
        sink?.Delete(item);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Deletes temporary items untouched for <see cref="SweepAfter"/>; returns how many.</summary>
    public int Sweep()
    {
        var limit = now() - SweepAfter;
        var old = _items.Where(i => !i.Saved && i.TouchedAt < limit).ToList();
        foreach (var item in old)
        {
            _items.Remove(item);
            sink?.Delete(item);
        }
        if (old.Count > 0) Changed?.Invoke();
        return old.Count;
    }

    private void Update(string id, Func<ReviewItem, ReviewItem> change, bool notify = true)
    {
        var index = _items.FindIndex(i => i.Id == id);
        if (index < 0) return;
        _items[index] = change(_items[index]);
        sink?.Save(_items[index]);
        if (notify) Changed?.Invoke();
    }
}
