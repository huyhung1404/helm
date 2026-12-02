using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

/// <summary>
/// One account in a stock-take: what was really in it. <see cref="Bank"/> empty is cash; an account the user added by
/// name (MoMo, a piggy bank) has its name as the bank and no account number.
/// </summary>
public sealed record CheckLine
{
    public string Bank { get; init; } = "";
    public string Account { get; init; } = "";
    public decimal Actual { get; init; }
}

/// <summary>
/// A stock-take (synced record in <c>wallet.checks</c>): the money really in every account at one moment. The next one
/// expects each account to hold this plus every transaction of that account since.
/// </summary>
public sealed record WalletCheck
{
    public DateTimeOffset At { get; init; }
    public IReadOnlyList<CheckLine> Lines { get; init; } = [];
}

/// <summary>An account money sits in: a bank account, cash (no bank), or one the user named.</summary>
public sealed record MoneyAccount(string Bank, string Account)
{
    public static readonly MoneyAccount Cash = new("", "");

    public bool IsCash => Bank.Length == 0;

    /// <summary>"Tiền mặt", "Techcombank ··1234", "MoMo".</summary>
    public string Name => IsCash ? "Tiền mặt" : Account.Length >= 4 ? $"{Bank} ··{Account[^4..]}" : Bank;

    public bool Holds(WalletTransaction t) => t.Bank == Bank && (IsCash || t.Account == Account);
}

/// <summary>What Helm expects an account to hold now, and from what.</summary>
/// <param name="Expected">Null on the first stock-take of an account Helm knows no balance of.</param>
/// <param name="Since">The stock-take (or bank balance) it counts from.</param>
/// <param name="Moves">Transactions of the account since then.</param>
public sealed record AccountExpectation(MoneyAccount Account, decimal? Expected, DateTimeOffset? Since, int Moves, bool FromBank);

/// <summary>
/// The stock-takes (<c>wallet.checks</c>): the user types what every account really holds, Helm compares it with the
/// last stock-take plus the transactions since, and the difference is written down by hand on the spot. This replaced
/// the balance-gap reminder, which fired wrongly whenever a bank's notification came late. Callable from any thread.
/// </summary>
public sealed class CheckBook
{
    public const string Collection = "wallet.checks";

    /// <summary>Stock-takes kept (the oldest go).</summary>
    public const int Keep = 60;

    /// <summary>What a difference written down in one tap is called.</summary>
    public const string GapDescription = "Chênh lệch kiểm kê";

    /// <summary>A bank account seen longer ago than this is not offered any more (unless a stock-take has it).</summary>
    private static readonly TimeSpan Forgotten = TimeSpan.FromDays(120);

    private readonly ISyncedCollection<WalletCheck> _checks;
    private readonly WalletStore _wallet;
    private readonly object _gate = new();

    public CheckBook(ISyncedCollection<WalletCheck> checks, WalletStore wallet)
    {
        _checks = checks;
        _wallet = wallet;
    }

    public WalletStore Wallet => _wallet;

    public DateTimeOffset Now => _wallet.Now;

    /// <summary>A stock-take was saved, here or on another device (any thread).</summary>
    public event EventHandler<SyncedChangedEventArgs>? Changed
    {
        add => _checks.Changed += value;
        remove => _checks.Changed -= value;
    }

    /// <summary>Every stock-take, the latest first.</summary>
    public IReadOnlyList<SyncedItem<WalletCheck>> History() => [.. _checks.All().OrderByDescending(c => c.Value.At)];

    public WalletCheck? Latest() => History().FirstOrDefault()?.Value;

    /// <summary>
    /// The accounts to count: cash, every bank account with a transaction lately, every one the last stock-take had,
    /// and those named by hand (by their transactions).
    /// </summary>
    public IReadOnlyList<MoneyAccount> Accounts()
    {
        var since = Now - Forgotten;
        var list = new List<MoneyAccount> { MoneyAccount.Cash };
        void Add(MoneyAccount a)
        {
            if (!list.Contains(a)) list.Add(a);
        }
        if (Latest() is { } last)
            foreach (var line in last.Lines) Add(new MoneyAccount(line.Bank, line.Account));
        foreach (var t in _wallet.Transactions().Select(t => t.Value).Where(t => t.Bank.Length > 0 && t.OccurredAt >= since).OrderByDescending(t => t.OccurredAt))
            Add(new MoneyAccount(t.Bank, t.Account));
        return list;
    }

    /// <summary>
    /// What <paramref name="account"/> should hold now: its last stock-take plus every transaction of it since. An
    /// account never counted starts from the newest balance its bank gave, if any.
    /// </summary>
    public AccountExpectation Expect(MoneyAccount account)
    {
        var transactions = _wallet.Transactions().Select(t => t.Value).Where(account.Holds).ToList();
        foreach (var check in History())
        {
            if (check.Value.Lines.FirstOrDefault(l => l.Bank == account.Bank && l.Account == account.Account) is not { } line) continue;
            var after = transactions.Where(t => t.OccurredAt > check.Value.At).ToList();
            return new AccountExpectation(account, line.Actual + after.Sum(t => t.Amount), check.Value.At, after.Count, false);
        }
        if (transactions.Where(t => t.Balance is not null).OrderByDescending(t => t.OccurredAt).FirstOrDefault() is { Balance: { } balance } newest)
        {
            var after = transactions.Where(t => t.OccurredAt > newest.OccurredAt && t.Balance is null).ToList();
            return new AccountExpectation(account, balance + after.Sum(t => t.Amount), newest.OccurredAt, after.Count, true);
        }
        return new AccountExpectation(account, null, null, transactions.Count, false);
    }

    /// <summary>Writes down money that moved in <paramref name="account"/> without Helm knowing (now, typed by hand).</summary>
    public string AddMove(MoneyAccount account, decimal amount, string description, string? categoryId) =>
        _wallet.AddManual(amount, description.Length > 0 ? description : GapDescription, Now, categoryId, bank: account.Bank, account: account.Account);

    /// <summary>Saves what every account really holds, now.</summary>
    public string Save(IEnumerable<(MoneyAccount Account, decimal Actual)> lines)
    {
        var check = new WalletCheck
        {
            At = Now,
            Lines = [.. lines.Select(l => new CheckLine { Bank = l.Account.Bank, Account = l.Account.Account, Actual = l.Actual })],
        };
        if (check.Lines.Count == 0) throw new ArgumentException("Nhập số tiền của ít nhất một tài khoản.", nameof(lines));
        lock (_gate)
        {
            var id = _checks.Add(check);
            foreach (var old in History().Skip(Keep)) _checks.Delete(old.Id);
            return id;
        }
    }
}
