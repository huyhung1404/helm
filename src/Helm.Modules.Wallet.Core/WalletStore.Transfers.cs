namespace Helm.Modules.Wallet;

/// <summary>
/// Transfers between the user's own accounts. Each one has two sides, one per account, paired with each other
/// (<see cref="WalletTransaction.Pair"/>), so it is neither spending nor income and the money is never counted twice.
/// When only one bank notified its side (ACB's notification late or never sent, while Techcombank's came at once),
/// Helm writes the other side itself as pending: the money that arrived in one account did leave the other. The bank's
/// notification takes its place when it comes; a newer balance of that bank already holds it either way.
/// </summary>
public sealed partial class WalletStore
{
    /// <summary>How far apart the two sides of one transfer can be (a bank notifies late).</summary>
    public static readonly TimeSpan TransferMatchWindow = TimeSpan.FromDays(3);

    /// <summary>
    /// The least a money in and a money out of the same amount in two own accounts must be to be taken for a transfer
    /// without the user saying so: small amounts match by chance (a 50k coffee, a 50k gift).
    /// </summary>
    public const decimal TransferMinimum = 1_000_000m;

    /// <summary>What a pending side is called.</summary>
    public const string PendingDescription = "chưa báo";

    /// <summary>
    /// The user's own accounts (cash first, credit cards left out): <see cref="CheckBook.Accounts"/> sets it. Without it,
    /// the bank accounts seen in the last 120 days.
    /// </summary>
    public Func<IReadOnlyList<MoneyAccount>>? OwnAccounts { get; set; }

    /// <summary>
    /// Money moved between two of the user's own accounts: it leaves <paramref name="from"/> and arrives in
    /// <paramref name="to"/>, neither spending nor income. A side already there (the bank's notification, or a side Helm
    /// wrote as pending) is that side, filed as a transfer, rather than a second copy. Returns how many sides were there.
    /// </summary>
    /// <exception cref="ArgumentException">No amount, or the same account twice.</exception>
    public int AddTransfer(MoneyAccount from, MoneyAccount to, decimal amount, DateTimeOffset occurredAt, string description, string note = "")
    {
        amount = ClampAmount(Math.Abs(amount));
        if (amount == 0) throw new ArgumentException("Nhập số tiền.", nameof(amount));
        if (from == to) throw new ArgumentException("Chọn hai tài khoản khác nhau.", nameof(to));
        var text = description.Trim().Length > 0 ? description : $"Chuyển {from.Name} → {to.Name}";
        lock (_gate)
        {
            var found = 0;
            var sides = new List<string>(2);
            foreach (var (account, signed) in new[] { (from, -amount), (to, amount) })
            {
                var all = _transactions.All();
                // A side already paired with the other account's is that transfer: use both as they are.
                var same = all
                    .Where(t => Holds(account, t.Value) && t.Value.Amount == signed && Near(t.Value, occurredAt) && IsFree(t.Value)
                        && (t.Value.Pair is null || _transactions.Get(t.Value.Pair) is { } p && Holds(account == from ? to : from, p)))
                    .OrderBy(t => t.Value.Pending ? 1 : 0)
                    .ThenBy(t => (t.Value.OccurredAt - occurredAt).Duration())
                    .FirstOrDefault();
                if (same is not null)
                {
                    found++;
                    sides.Add(same.Id);
                    continue;
                }
                sides.Add(AddManual(signed, text, occurredAt, WalletCategories.Transfer, note, account.Bank, account.Account));
            }
            Link(sides[0], sides[1]);
            return found;
        }
    }

    /// <summary>
    /// Finds the other side of transaction <paramref name="id"/> when it is (or looks like) a transfer between own
    /// accounts, and pairs them: the bank's notification of a side Helm wrote as pending takes its place; a side filed as
    /// a transfer pairs with the same amount the other way in another own account, or gets a pending side in the only
    /// other bank account; an unfiled money in and out of the same large amount (<see cref="TransferMinimum"/>) in two
    /// own accounts within <see cref="TransferMatchWindow"/> are taken for a transfer. Called by every write that can
    /// make one; safe to call again.
    /// </summary>
    public void Pair(string id)
    {
        lock (_gate) PairLocked(id);
    }

    private void PairLocked(string id)
    {
        if (_transactions.Get(id) is not { } t || t.Pending || t.Pair is not null || t.Bank.Length == 0) return;
        var all = _transactions.All().Where(o => o.Id != id).ToList();

        // The bank notified a side written without it (pending, or typed by the user): the notification is that side now.
        if (t.Source == TransactionSource.Notification
            && all.Where(o => (o.Value.Pending || o.Value.Source == TransactionSource.Manual && o.Value.Pair is not null) && Holds(Of(t), o.Value) && o.Value.Amount == t.Amount && Near(o.Value, t.OccurredAt))
                .OrderBy(o => (o.Value.OccurredAt - t.OccurredAt).Duration()).FirstOrDefault() is { } pending)
        {
            var other = pending.Value.Pair;
            _transactions.Delete(pending.Id);
            _transactions.Upsert(id, t with { CategoryId = WalletCategories.Transfer, AutoCategorized = false });
            if (other is not null && _transactions.Get(other) is not null) Link(id, other);
            return;
        }

        var filed = t.CategoryId == WalletCategories.Transfer;
        var looks = !filed && IsUnsure(t) && Math.Abs(t.Amount) >= TransferMinimum;
        if (!filed && !looks) return;

        // The other side is already here: the same amount the other way in another own account, not paired yet.
        var match = all
            .Where(o => !o.Value.Pending && o.Value.Pair is null && o.Value.Bank.Length > 0 && !Holds(Of(t), o.Value)
                && o.Value.Amount == -t.Amount && Near(o.Value, t.OccurredAt)
                && (filed ? IsFree(o.Value) : IsUnsure(o.Value) || o.Value.CategoryId == WalletCategories.Transfer))
            .OrderBy(o => (o.Value.OccurredAt - t.OccurredAt).Duration())
            .FirstOrDefault();
        if (match is not null)
        {
            Link(id, match.Id);
            return;
        }
        if (!filed || !IsNotifying(t.Bank)) return;

        // Filed as a transfer and the other bank said nothing: the money did move there; written as pending.
        var others = BankAccounts().Where(a => !Holds(a, t) && IsNotifying(a.Bank)).ToList();
        if (others.Count != 1) return;
        var to = others[0];
        var from = Of(t);
        var (left, arrived) = t.Amount > 0 ? (to, from) : (from, to);
        var pendingId = _transactions.Add(new WalletTransaction
        {
            Amount = -t.Amount,
            Bank = to.Bank,
            Account = to.Account,
            Description = $"Chuyển {left.Name} → {arrived.Name} · {to.Bank} {PendingDescription}",
            OccurredAt = t.OccurredAt,
            CategoryId = WalletCategories.Transfer,
            Source = TransactionSource.Manual,
            Pending = true,
            Pair = id,
            CreatedAt = Now,
        });
        _transactions.Upsert(id, t with { Pair = pendingId });
    }

    /// <summary>
    /// A side's category changed, or it is about to be deleted (<paramref name="deleted"/>): no longer a transfer, so its
    /// pair lets go (a pending side Helm wrote for it goes); filed as a transfer now, it is paired.
    /// </summary>
    private void Refiled(string id, bool deleted = false)
    {
        if (_transactions.Get(id) is not { } t) return;
        if (!deleted && t.CategoryId == WalletCategories.Transfer)
        {
            PairLocked(id);
            return;
        }
        if (t.Pair is not { } pairId) return;
        if (!deleted) _transactions.Upsert(id, t with { Pair = null });
        if (_transactions.Get(pairId) is not { } pair) return;
        if (pair.Pending && !t.Pending) _transactions.Delete(pairId);
        else _transactions.Upsert(pairId, pair with { Pair = null });
    }

    private void Link(string a, string b)
    {
        if (a == b || _transactions.Get(a) is not { } x || _transactions.Get(b) is not { } y) return;
        // A side Helm turned into a transfer says so (the user can file it otherwise); one already a transfer stays as it was.
        _transactions.Upsert(a, x with { Pair = b, CategoryId = WalletCategories.Transfer, AutoCategorized = x.CategoryId != WalletCategories.Transfer || x.AutoCategorized });
        _transactions.Upsert(b, y with { Pair = a, CategoryId = WalletCategories.Transfer, AutoCategorized = y.CategoryId != WalletCategories.Transfer || y.AutoCategorized });
    }

    /// <summary>
    /// A transfer between own accounts once filed is known the next time: the bank writes the sender's own name ("NGUYEN
    /// HUY HUNG chuyen tien"), so earlier ones with the very same words, all filed as transfers, are enough (one will do,
    /// unlike other categories: a payment to a shop varies, the user's own name does not).
    /// </summary>
    private string? KnownTransfer(string description, decimal amount)
    {
        var words = WalletText.Words(description);
        if (words.Count == 0) return null;
        var same = _transactions.All().Select(t => t.Value)
            .Where(t => !t.Pending && t.CategoryId is not null && Math.Sign(t.Amount) == Math.Sign(amount) && WalletText.Words(t.Description).SetEquals(words))
            .ToList();
        return same.Count > 0 && same.All(t => t.CategoryId == WalletCategories.Transfer) ? WalletCategories.Transfer : null;
    }

    private IReadOnlyList<MoneyAccount> BankAccounts()
    {
        if (OwnAccounts?.Invoke() is { } own) return [.. own.Where(a => !a.IsCash)];
        var since = Now - TimeSpan.FromDays(120);
        return
        [
            .. _transactions.All().Select(t => t.Value).Where(t => t.Bank.Length > 0 && !t.Pending && t.OccurredAt >= since)
                .Select(Of).Distinct(),
        ];
    }

    private static MoneyAccount Of(WalletTransaction t) => new(t.Bank, t.Account);

    /// <summary>A bank Helm reads the notifications of: only its accounts get a pending side (a wallet named by hand does not).</summary>
    private static bool IsNotifying(string bank) => BankSources.All.Any(b => b.Name == bank);

    /// <summary>
    /// Whether <paramref name="t"/> moved in <paramref name="account"/>: the same bank and the same account, or the same
    /// last four digits (one notification masks the number differently from another).
    /// </summary>
    private static bool Holds(MoneyAccount account, WalletTransaction t)
    {
        if (t.Bank != account.Bank) return false;
        if (account.IsCash || t.Account == account.Account) return true;
        var a = Digits(account.Account);
        var b = Digits(t.Account);
        return a.Length >= 4 && b.Length >= 4 && a[^4..] == b[^4..];
    }

    private static string Digits(string account) => new([.. account.Where(char.IsAsciiDigit)]);

    private static bool Near(WalletTransaction t, DateTimeOffset at) => (t.OccurredAt - at).Duration() <= TransferMatchWindow;

    /// <summary>Not filed by the user as anything but a transfer: unfiled, filed by Helm itself, or a transfer.</summary>
    private static bool IsFree(WalletTransaction t) => t.CategoryId is null || t.AutoCategorized || t.CategoryId == WalletCategories.Transfer;

    /// <summary>Unfiled or filed by Helm's guess, and not part of a split or a credit (those set what counts).</summary>
    private static bool IsUnsure(WalletTransaction t) => (t.CategoryId is null || t.AutoCategorized) && t.Counted is null;
}
