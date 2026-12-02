using System.Text.Json.Serialization;
using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

/// <summary>One person's part of a split session, and what they paid back.</summary>
public sealed record SplitPerson
{
    public string Name { get; init; } = "";

    /// <summary>What they owe for the session, in đồng.</summary>
    public decimal Share { get; init; }
}

/// <summary>Money paid back into a session: the transaction it came in, who it is from, how much counts for them.</summary>
public sealed record SplitRepayment
{
    public string TransactionId { get; init; } = "";
    public string Person { get; init; } = "";
    public decimal Amount { get; init; }
}

/// <summary>
/// A split session (synced record in <c>wallet.splits</c>): the user paid for several people (a dinner, a trip) and waits
/// for them to pay back. While it is open the money paid out is neither spending nor income
/// (<see cref="WalletCategories.Split"/>); when it is closed, what was not paid back is the user's spending, in the
/// session's category, on the day it was paid. Whoever has not paid by then: the user treats them.
/// </summary>
public sealed record WalletSplit
{
    public string Name { get; init; } = "";

    /// <summary>The spending category the user's part goes in when the session is closed.</summary>
    public string CategoryId { get; init; } = WalletCategories.Food;

    /// <summary>The transactions the user paid with (the bill, the taxi…).</summary>
    public IReadOnlyList<string> Paid { get; init; } = [];

    /// <summary>The others and their parts; the user's part is what is left of the total.</summary>
    public IReadOnlyList<SplitPerson> People { get; init; } = [];

    public IReadOnlyList<SplitRepayment> Repaid { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ClosedAt { get; init; }

    [JsonIgnore]
    public bool IsOpen => ClosedAt is null;

    public decimal RepaidBy(string person) => Repaid.Where(r => DebtLedger.Key(r.Person) == DebtLedger.Key(person)).Sum(r => r.Amount);
}

/// <summary>A session as the pages show it: the money paid out, back and still waited for.</summary>
public sealed record SplitStatus(decimal PaidOut, decimal Back, decimal Waiting, decimal Mine, int PeoplePaid, int People)
{
    /// <summary>What the user spends when the session is closed now.</summary>
    public decimal SpentIfClosed => Math.Max(0, PaidOut - Back);
}

/// <summary>A guess of which session and person money that came in pays back.</summary>
public sealed record SplitMatch(string SplitId, string SessionName, string Person, bool Sure);

/// <summary>The split sessions on top of Helm Sync. Callable from any thread.</summary>
public sealed class SplitBook
{
    public const string Collection = "wallet.splits";

    public const int NameLength = 60;

    private readonly ISyncedCollection<WalletSplit> _splits;
    private readonly WalletStore _wallet;
    private readonly object _gate = new();

    public SplitBook(ISyncedCollection<WalletSplit> splits, WalletStore wallet)
    {
        _splits = splits;
        _wallet = wallet;
        _splits.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    public WalletStore Wallet => _wallet;

    public WalletSplit? Get(string id) => _splits.Get(id);

    /// <summary>The open sessions (oldest first), then the closed ones (latest first).</summary>
    public IReadOnlyList<SyncedItem<WalletSplit>> All()
    {
        var all = _splits.All();
        return all.Where(s => s.Value.IsOpen).OrderBy(s => s.Value.CreatedAt)
            .Concat(all.Where(s => !s.Value.IsOpen).OrderByDescending(s => s.Value.ClosedAt))
            .ToList();
    }

    public IReadOnlyList<SyncedItem<WalletSplit>> Open() => All().Where(s => s.Value.IsOpen).ToList();

    /// <summary>The session a transaction belongs to (paid with it, or paid back with it).</summary>
    public SyncedItem<WalletSplit>? ForTransaction(string transactionId) =>
        _splits.All().FirstOrDefault(s => s.Value.Paid.Contains(transactionId) || s.Value.Repaid.Any(r => r.TransactionId == transactionId));

    public SplitStatus Status(WalletSplit split)
    {
        var paidOut = split.Paid.Sum(id => _wallet.Get(id) is { } t ? -t.Amount : 0);
        var back = split.Repaid.Sum(r => r.Amount);
        var owed = split.People.Sum(p => p.Share);
        var waiting = split.People.Sum(p => Math.Max(0, p.Share - split.RepaidBy(p.Name)));
        var paid = split.People.Count(p => split.RepaidBy(p.Name) >= p.Share);
        return new SplitStatus(paidOut, back, waiting, Math.Max(0, paidOut - owed), paid, split.People.Count);
    }

    /// <summary>
    /// Opens a session for money the user paid out (<paramref name="transactionId"/>), shared with <paramref name="people"/>.
    /// The transaction is left out of spending until the session is closed.
    /// </summary>
    public string Start(string transactionId, string name, string categoryId, IEnumerable<SplitPerson> people)
    {
        var list = Clean(people);
        lock (_gate)
        {
            var t = _wallet.Get(transactionId) ?? throw new InvalidOperationException("Giao dịch này không còn nữa.");
            if (t.Amount >= 0) throw new ArgumentException("Chỉ khoản chi mới ứng trước được.", nameof(transactionId));
            if (ForTransaction(transactionId) is not null) throw new InvalidOperationException("Khoản này đã ở trong một phiên chia tiền.");
            if (list.Sum(p => p.Share) > -t.Amount) throw new ArgumentException("Phần của mọi người nhiều hơn số tiền Anh trả.", nameof(people));
            var split = new WalletSplit
            {
                Name = CleanName(name, t.Description),
                CategoryId = categoryId,
                Paid = [transactionId],
                People = list,
                CreatedAt = _wallet.Now,
            };
            var id = _splits.Add(split);
            _wallet.SetCounted(transactionId, WalletCategories.Split, null);
            return id;
        }
    }

    /// <summary>Adds another payment to an open session (the taxi after the dinner).</summary>
    public void AddPaid(string splitId, string transactionId)
    {
        lock (_gate)
        {
            var split = OpenSplit(splitId);
            if (_wallet.Get(transactionId) is not { Amount: < 0 }) throw new ArgumentException("Chỉ khoản chi mới ứng trước được.", nameof(transactionId));
            if (ForTransaction(transactionId) is not null) throw new InvalidOperationException("Khoản này đã ở trong một phiên chia tiền.");
            _splits.Upsert(splitId, split with { Paid = [.. split.Paid, transactionId] });
            _wallet.SetCounted(transactionId, WalletCategories.Split, null);
        }
    }

    /// <summary>Changes a session's name, category and people (its money stays).</summary>
    public void Edit(string splitId, string name, string categoryId, IEnumerable<SplitPerson> people)
    {
        var list = Clean(people);
        lock (_gate)
        {
            var split = OpenSplit(splitId);
            _splits.Upsert(splitId, split with { Name = CleanName(name, split.Name), CategoryId = categoryId, People = list });
        }
    }

    /// <summary>Money that came in (<paramref name="transactionId"/>) is <paramref name="person"/> paying the session back.</summary>
    public void Repay(string splitId, string transactionId, string person)
    {
        lock (_gate)
        {
            var split = OpenSplit(splitId);
            var t = _wallet.Get(transactionId) ?? throw new InvalidOperationException("Giao dịch này không còn nữa.");
            if (t.Amount <= 0) throw new ArgumentException("Chỉ tiền vào mới là tiền trả lại.", nameof(transactionId));
            if (ForTransaction(transactionId) is not null) throw new InvalidOperationException("Khoản này đã ở trong một phiên chia tiền.");
            var name = DebtLedger.Clean(person);
            if (name.Length == 0) throw new ArgumentException("Ai trả?", nameof(person));
            var people = split.People.Any(p => DebtLedger.Key(p.Name) == DebtLedger.Key(name))
                ? split.People
                : [.. split.People, new SplitPerson { Name = name, Share = 0 }];
            _splits.Upsert(splitId, split with
            {
                People = people,
                Repaid = [.. split.Repaid, new SplitRepayment { TransactionId = transactionId, Person = name, Amount = t.Amount }],
            });
            _wallet.SetCounted(transactionId, WalletCategories.Split, null);
        }
    }

    /// <summary>Takes a transaction out of its session (paid with or paid back): it waits for a category again.</summary>
    public bool Unlink(string transactionId)
    {
        lock (_gate)
        {
            if (ForTransaction(transactionId) is not { } item || !item.Value.IsOpen) return false;
            var split = item.Value;
            _splits.Upsert(item.Id, split with
            {
                Paid = [.. split.Paid.Where(id => id != transactionId)],
                Repaid = [.. split.Repaid.Where(r => r.TransactionId != transactionId)],
            });
            _wallet.SetCounted(transactionId, null, null);
            return true;
        }
    }

    /// <summary>
    /// Closes a session: what was not paid back is the user's spending, in the session's category, spread over what they
    /// paid with (each payment keeps its day). Whoever did not pay: the user treats them.
    /// </summary>
    public decimal Close(string splitId)
    {
        lock (_gate)
        {
            var split = OpenSplit(splitId);
            var spent = Status(split).SpentIfClosed;
            var payments = split.Paid.Select(id => (Id: id, T: _wallet.Get(id))).Where(p => p.T is not null).ToList();
            var total = payments.Sum(p => -p.T!.Amount);
            var left = spent;
            for (var i = 0; i < payments.Count; i++)
            {
                var (id, t) = payments[i];
                var part = i == payments.Count - 1 ? left : total == 0 ? 0 : Math.Round(spent * -t!.Amount / total, 0);
                part = Math.Min(part, -t!.Amount);
                left -= part;
                _wallet.SetCounted(id, split.CategoryId, -part);
            }
            _splits.Upsert(splitId, split with { ClosedAt = _wallet.Now });
            return spent;
        }
    }

    /// <summary>Opens a closed session again: its payments wait as money paid for others until it is closed again.</summary>
    public void Reopen(string splitId)
    {
        lock (_gate)
        {
            if (_splits.Get(splitId) is not { IsOpen: false } split) return;
            foreach (var id in split.Paid) _wallet.SetCounted(id, WalletCategories.Split, null);
            _splits.Upsert(splitId, split with { ClosedAt = null });
        }
    }

    /// <summary>Deletes a session: its transactions wait for a category again.</summary>
    public void Delete(string splitId)
    {
        lock (_gate)
        {
            if (_splits.Get(splitId) is not { } split) return;
            foreach (var id in split.Paid.Concat(split.Repaid.Select(r => r.TransactionId))) _wallet.SetCounted(id, null, null);
            _splits.Delete(splitId);
        }
    }

    /// <summary>
    /// Which open session and person money that came in most likely pays back: a person named in the bank's words, else
    /// the one whose part still waiting is exactly the amount. Null when nothing fits.
    /// </summary>
    public SplitMatch? Guess(WalletTransaction income)
    {
        if (income.Amount <= 0) return null;
        var words = WalletText.Fold(income.Description);
        SplitMatch? byAmount = null;
        foreach (var item in Open())
        {
            foreach (var p in item.Value.People)
            {
                var waiting = p.Share - item.Value.RepaidBy(p.Name);
                if (waiting <= 0) continue;
                var named = WalletText.Fold(p.Name) is { Length: >= 2 } n && words.Contains(n, StringComparison.Ordinal);
                if (named) return new SplitMatch(item.Id, item.Value.Name, p.Name, Sure: waiting == income.Amount);
                if (waiting == income.Amount) byAmount ??= new SplitMatch(item.Id, item.Value.Name, p.Name, Sure: false);
            }
        }
        return byAmount;
    }

    /// <summary>Everyone's part the same, the user's too (round thousands; the user's part takes what rounding leaves).</summary>
    public static IReadOnlyList<SplitPerson> Evenly(decimal total, IEnumerable<string> others)
    {
        var names = others.Select(DebtLedger.Clean).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) return [];
        var (each, _) = BillSplit.Shares(total, names.Count + 1);
        return [.. names.Select(n => new SplitPerson { Name = n, Share = each })];
    }

    private WalletSplit OpenSplit(string id) =>
        _splits.Get(id) is { IsOpen: true } split ? split : throw new InvalidOperationException("Phiên chia tiền này đã đóng hoặc không còn nữa.");

    private static IReadOnlyList<SplitPerson> Clean(IEnumerable<SplitPerson> people)
    {
        var list = people
            .Select(p => p with { Name = DebtLedger.Clean(p.Name), Share = Math.Max(0, decimal.Round(p.Share, 0)) })
            .Where(p => p.Name.Length > 0)
            .GroupBy(p => DebtLedger.Key(p.Name))
            .Select(g => g.First() with { Share = g.Sum(p => p.Share) })
            .ToList();
        if (list.Count == 0) throw new ArgumentException("Thêm ít nhất một người cùng chia.", nameof(people));
        return list;
    }

    private static string CleanName(string name, string fallback)
    {
        var n = name.Trim();
        if (n.Length == 0) n = fallback.Trim();
        if (n.Length == 0) n = "Chia tiền";
        return n.Length > NameLength ? n[..NameLength] : n;
    }
}
