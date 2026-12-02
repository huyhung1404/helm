using System.Text.Json.Serialization;
using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

public enum CreditKind
{
    /// <summary>A credit card: spending on it is spending when it happens; paying it off is moving money.</summary>
    Card,

    /// <summary>A loan paid back in instalments: each instalment's interest is spending, its principal is not.</summary>
    Loan,

    /// <summary>
    /// Buy now, pay later (SPayLater): a limit and one bill a month. Each purchase is typed by hand ("350k áo spl") and is
    /// spending when made; it is billed whole next time, or in instalments with a fee each (the fee is spending when paid).
    /// </summary>
    PayLater,
}

/// <summary>How a loan's interest is worked out.</summary>
public enum LoanMethod
{
    /// <summary>Dư nợ giảm dần, trả đều: the same instalment every month (banks).</summary>
    Annuity,

    /// <summary>Gốc đều, lãi giảm dần: the same principal every month, the interest on what is left.</summary>
    EqualPrincipal,

    /// <summary>Lãi phẳng: interest on the whole loan every month (finance companies, buying on instalments).</summary>
    Flat,
}

/// <summary>A payment linked to a credit: a card paid off, or a loan's instalment split into principal and interest.</summary>
public sealed record CreditPayment
{
    public string TransactionId { get; init; } = "";
    public decimal Amount { get; init; }

    /// <summary>A loan's instalment number (1-based); 0 for a card.</summary>
    public int Period { get; init; }

    public decimal Principal { get; init; }
    public decimal Interest { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>
/// A purchase on a card or a pay-later limit turned into instalments: billed in <see cref="Periods"/> equal parts, each with
/// <see cref="FeeRate"/> percent of the purchase as a fee, from the statement <see cref="FirstStatement"/> on.
/// </summary>
public sealed record CreditPlan
{
    public string TransactionId { get; init; } = "";
    public decimal Amount { get; init; }
    public int Periods { get; init; }

    /// <summary>Percent of the purchase each instalment, as a fee (SPayLater from 2.95; a card's 0% plan 0).</summary>
    public decimal FeeRate { get; init; }

    public DateOnly FirstStatement { get; init; }

    /// <summary>Instalment <paramref name="k"/> (1-based): its part of the purchase (the last takes what rounding leaves) and its fee.</summary>
    public (decimal Part, decimal Fee) Instalment(int k)
    {
        var part = Math.Round(Amount / Periods, 0, MidpointRounding.AwayFromZero);
        if (k == Periods) part = Amount - part * (Periods - 1);
        return (part, Math.Round(Amount * FeeRate / 100m, 0, MidpointRounding.AwayFromZero));
    }
}

/// <summary>
/// A credit card or a loan (synced record in <c>wallet.credits</c>). Its picture is an account's
/// (<see cref="AccountBook"/>, <see cref="CreditBook.FaceKey"/>).
/// </summary>
public sealed record WalletCredit
{
    public CreditKind Kind { get; init; }

    public string Name { get; init; } = "";

    /// <summary>The bank or company (its initials stand in for a picture).</summary>
    public string Lender { get; init; } = "";

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ClosedAt { get; init; }

    public IReadOnlyList<CreditPayment> Payments { get; init; } = [];

    /// <summary>A card's or pay-later's purchases turned into instalments.</summary>
    public IReadOnlyList<CreditPlan> Plans { get; init; } = [];

    /// <summary>A pay-later's word at the end of a quick add that puts a purchase on it ("350k áo spl", "2tr tai nghe spl6").</summary>
    public string Keyword { get; init; } = "";

    /// <summary>The fee per instalment, in percent of the purchase, offered when a purchase is turned into instalments.</summary>
    public decimal FeeRate { get; init; }

    // ---- A card ----

    /// <summary>The card's last digits, as its bank's notifications show the account: its spending is found by them.</summary>
    public string CardDigits { get; init; } = "";

    public decimal Limit { get; init; }

    /// <summary>The day of the month the statement is made (1-31).</summary>
    public int StatementDay { get; init; }

    /// <summary>The day of the month the statement must be paid by.</summary>
    public int DueDay { get; init; }

    /// <summary>What was owed on the card when it was added to Helm.</summary>
    public decimal OpeningOwed { get; init; }

    // ---- A loan ----

    public decimal Principal { get; init; }

    /// <summary>The yearly rate the lender gives, in percent (for a flat loan: the flat rate, per year).</summary>
    public decimal AnnualRate { get; init; }

    public int Months { get; init; }

    public LoanMethod Method { get; init; }

    /// <summary>The first instalment's due day.</summary>
    public DateOnly FirstDue { get; init; }

    /// <summary>Instalments already paid before the loan was added to Helm (as the schedule says).</summary>
    public int PaidBefore { get; init; }

    [JsonIgnore]
    public bool IsOpen => ClosedAt is null;

    /// <summary>A card or a pay-later: purchases, a monthly bill.</summary>
    [JsonIgnore]
    public bool IsRevolving => Kind != CreditKind.Loan;
}

/// <summary>One line of a card's or pay-later's bill: a purchase billed whole, or one instalment of a plan with its fee.</summary>
public sealed record BillLine(string TransactionId, string Title, decimal Amount, decimal Fee, int Instalment, int Periods);

/// <summary>A purchase still being paid in instalments.</summary>
public sealed record PlanStatus(CreditPlan Plan, string Title, int Billed, decimal Left);

/// <summary>One instalment of a loan's schedule.</summary>
public sealed record LoanPeriod(int Number, DateOnly Due, decimal Principal, decimal Interest, decimal BalanceAfter, bool Paid, bool BeforeHelm)
{
    public decimal Amount => Principal + Interest;
}

/// <summary>
/// Where a card or a pay-later stands: owed now, the last bill (<paramref name="Statement"/>: what it added) and what is
/// still to pay of every bill so far, the next bill as it is now, the lines of each and the plans still running.
/// </summary>
public sealed record CardStatus(decimal Owed, decimal Limit, DateOnly? StatementDate, decimal Statement, decimal StillDue, DateOnly? DueDate)
{
    public double Used => Limit <= 0 ? 0 : (double)Math.Clamp(Owed / Limit, 0, 1);

    public decimal NextBill { get; init; }

    public DateOnly? NextStatementDate { get; init; }

    public IReadOnlyList<BillLine> Lines { get; init; } = [];

    public IReadOnlyList<BillLine> NextLines { get; init; } = [];

    public IReadOnlyList<PlanStatus> Plans { get; init; } = [];
}

/// <summary>Where a loan stands: what is left, the next instalment, the interest paid so far.</summary>
public sealed record LoanStatus(decimal Left, int PaidCount, int Months, LoanPeriod? Next, decimal InterestPaid, decimal InterestLeft, double EffectiveRate);

/// <summary>Loan schedules: pure, for tests.</summary>
public static class LoanMath
{
    /// <summary>
    /// The schedule: instalments already paid as they were paid (<paramref name="payments"/>), the ones before Helm as
    /// planned, and the rest planned from what is left (an extra payment shortens what follows).
    /// </summary>
    public static IReadOnlyList<LoanPeriod> Schedule(WalletCredit loan)
    {
        var list = new List<LoanPeriod>();
        if (loan.Principal <= 0 || loan.Months <= 0) return list;
        var r = loan.AnnualRate / 100m / 12m;
        var balance = loan.Principal;
        var byPeriod = loan.Payments.Where(p => p.Period > 0).GroupBy(p => p.Period).ToDictionary(g => g.Key, g => g.ToList());
        for (var k = 1; k <= loan.Months && balance > 0; k++)
        {
            var due = DueOf(loan.FirstDue, k);
            decimal principal, interest;
            var paid = byPeriod.TryGetValue(k, out var payments);
            if (paid)
            {
                principal = payments!.Sum(p => p.Principal);
                interest = payments!.Sum(p => p.Interest);
            }
            else (principal, interest) = Planned(loan, balance, k, r);
            principal = Math.Min(principal, balance);
            balance -= principal;
            list.Add(new LoanPeriod(k, due, principal, interest, balance, paid || k <= loan.PaidBefore, !paid && k <= loan.PaidBefore));
        }
        return list;
    }

    /// <summary>The planned instalment <paramref name="k"/> from <paramref name="balance"/> left.</summary>
    public static (decimal Principal, decimal Interest) Planned(WalletCredit loan, decimal balance, int k, decimal r)
    {
        var left = loan.Months - k + 1;
        // The last one clears what is left.
        if (left <= 1) return (balance, Round((loan.Method == LoanMethod.Flat ? loan.Principal : balance) * r));
        switch (loan.Method)
        {
            case LoanMethod.Flat:
                return (Round(Math.Min(balance, loan.Principal / loan.Months)), Round(loan.Principal * r));
            case LoanMethod.EqualPrincipal:
                return (Round(balance / left), Round(balance * r));
            default:
                var interest = Round(balance * r);
                if (r == 0) return (Round(balance / left), 0);
                var pow = (decimal)Math.Pow((double)(1 + r), left);
                var payment = balance * r * pow / (pow - 1);
                return (Round(payment - interest), interest);
        }
    }

    /// <summary>
    /// The real yearly rate (what each month's payments cost on the money really still owed): for a flat loan it is far
    /// above the rate advertised ("1.5%/tháng lãi phẳng" ≈ 33%/năm).
    /// </summary>
    public static double EffectiveRate(WalletCredit loan)
    {
        var plan = Schedule(loan with { Payments = [], PaidBefore = 0 });
        if (plan.Count == 0) return 0;
        double Present(double monthly) => plan.Select((p, i) => (double)p.Amount / Math.Pow(1 + monthly, i + 1)).Sum();
        double lo = 0, hi = 1;
        var principal = (double)loan.Principal;
        if (Present(0) <= principal) return 0;
        for (var i = 0; i < 80; i++)
        {
            var mid = (lo + hi) / 2;
            if (Present(mid) > principal) lo = mid;
            else hi = mid;
        }
        return lo * 12;
    }

    /// <summary>The <paramref name="k"/>-th due day: the first one's day of the month, clamped to shorter months.</summary>
    public static DateOnly DueOf(DateOnly first, int k)
    {
        var month = new DateOnly(first.Year, first.Month, 1).AddMonths(k - 1);
        return new DateOnly(month.Year, month.Month, Math.Min(first.Day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    private static decimal Round(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);
}

/// <summary>The credit cards and loans on top of Helm Sync. Callable from any thread.</summary>
public sealed class CreditBook
{
    public const string Collection = "wallet.credits";

    public const int NameLength = 40;

    private readonly ISyncedCollection<WalletCredit> _credits;
    private readonly WalletStore _wallet;
    private readonly object _gate = new();

    public CreditBook(ISyncedCollection<WalletCredit> credits, WalletStore wallet)
    {
        _credits = credits;
        _wallet = wallet;
        _credits.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    public WalletStore Wallet => _wallet;

    public WalletCredit? Get(string id) => _credits.Get(id);

    /// <summary>The open ones (cards first, then loans, oldest first), then the closed ones.</summary>
    public IReadOnlyList<SyncedItem<WalletCredit>> All()
    {
        var all = _credits.All();
        return all.Where(c => c.Value.IsOpen).OrderBy(c => c.Value.Kind).ThenBy(c => c.Value.CreatedAt)
            .Concat(all.Where(c => !c.Value.IsOpen).OrderByDescending(c => c.Value.ClosedAt))
            .ToList();
    }

    public IReadOnlyList<SyncedItem<WalletCredit>> Open() => All().Where(c => c.Value.IsOpen).ToList();

    /// <summary>The account a credit's picture is kept under (<see cref="AccountBook"/>).</summary>
    public static MoneyAccount FaceKey(string id) => new("credit", id);

    /// <summary>The credit a transaction pays (linked to it).</summary>
    public SyncedItem<WalletCredit>? ForTransaction(string transactionId) =>
        _credits.All().FirstOrDefault(c => c.Value.Payments.Any(p => p.TransactionId == transactionId));

    /// <summary>The account a pay-later's purchases are saved in (owed, not held).</summary>
    public static string PayLaterAccount(string id) => AccountPrefix + id;

    public const string AccountPrefix = "credit:";

    /// <summary>Whether an account is a credit card's or a pay-later's (its money is owed, not held: the stock-take leaves it out).</summary>
    public bool IsCardAccount(MoneyAccount account) =>
        !account.IsCash && (account.Account.StartsWith(AccountPrefix, StringComparison.Ordinal) || _credits.All().Any(c => OnCard(c.Value, c.Id, account.Bank, account.Account)));

    /// <summary>The card or pay-later a transaction was made with; null when none.</summary>
    public SyncedItem<WalletCredit>? MadeWith(WalletTransaction t) => _credits.All().FirstOrDefault(c => c.Value.IsRevolving && OnCard(c.Value, c.Id, t.Bank, t.Account));

    private static bool OnCard(WalletCredit card, string id, string bank, string account) =>
        card.Kind == CreditKind.PayLater ? account == PayLaterAccount(id)
        : card.Kind == CreditKind.Card && card.CardDigits.Length > 0 && bank.Length > 0
            && string.Equals(bank, card.Lender, StringComparison.OrdinalIgnoreCase)
            && account.EndsWith(card.CardDigits, StringComparison.Ordinal);

    // ---- Adding, editing ----------------------------------------------------------------------------------------

    public string Add(WalletCredit credit)
    {
        var clean = Check(credit) with { CreatedAt = _wallet.Now, Payments = [], Plans = [] };
        lock (_gate) return _credits.Add(clean);
    }

    /// <summary>Changes what the user typed (its payments stay).</summary>
    public void Edit(string id, WalletCredit credit)
    {
        lock (_gate)
        {
            if (_credits.Get(id) is not { } old) throw new InvalidOperationException("Khoản này không còn nữa.");
            _credits.Upsert(id, Check(credit, id) with { CreatedAt = old.CreatedAt, ClosedAt = old.ClosedAt, Payments = old.Payments, Plans = old.Plans });
        }
    }

    public void SetClosed(string id, bool closed)
    {
        lock (_gate)
        {
            if (_credits.Get(id) is not { } c) return;
            _credits.Upsert(id, c with { ClosedAt = closed ? _wallet.Now : null });
        }
    }

    /// <summary>Deletes a credit: the transactions that paid it wait for a category again.</summary>
    public void Delete(string id)
    {
        lock (_gate)
        {
            if (_credits.Get(id) is not { } c) return;
            foreach (var p in c.Payments) _wallet.SetCounted(p.TransactionId, null, null);
            _credits.Delete(id);
        }
    }

    private WalletCredit Check(WalletCredit c, string? id = null)
    {
        var name = c.Name.Trim();
        if (name.Length == 0) throw new ArgumentException("Đặt tên cho khoản này, ví dụ Thẻ VIB hoặc Vay mua xe.", nameof(c));
        if (name.Length > NameLength) name = name[..NameLength];
        var lender = c.Lender.Trim();
        if (c.IsRevolving)
        {
            if (c.StatementDay is < 1 or > 31 || c.DueDay is < 1 or > 31) throw new ArgumentException("Ngày chốt hoá đơn và ngày đến hạn là từ 1 đến 31.", nameof(c));
            if (c.FeeRate is < 0 or > 20) throw new ArgumentException("Phí trả góp là từ 0 đến 20% mỗi kỳ.", nameof(c));
            var keyword = c.Kind == CreditKind.PayLater ? new string(c.Keyword.Trim().ToLowerInvariant().Where(char.IsLetter).ToArray()) : "";
            if (c.Kind == CreditKind.PayLater && keyword.Length == 0) throw new ArgumentException("Đặt một từ để gõ nhanh, ví dụ spl.", nameof(c));
            if (keyword.Length > 0 && _credits.All().Any(o => o.Id != id && o.Value.IsOpen && o.Value.Keyword == keyword))
                throw new ArgumentException($"Từ \"{keyword}\" đã dùng cho khoản khác.", nameof(c));
            return c with
            {
                Name = name, Lender = lender, Keyword = keyword, CardDigits = new string(c.CardDigits.Where(char.IsDigit).ToArray()),
                Limit = Math.Max(0, c.Limit), OpeningOwed = Math.Max(0, c.OpeningOwed),
            };
        }
        if (c.Principal <= 0) throw new ArgumentException("Nhập số tiền vay.", nameof(c));
        if (c.Months is < 1 or > 600) throw new ArgumentException("Số kỳ trả là từ 1 đến 600 tháng.", nameof(c));
        if (c.AnnualRate is < 0 or > 200) throw new ArgumentException("Lãi suất là từ 0 đến 200%/năm.", nameof(c));
        if (c.FirstDue == default) throw new ArgumentException("Nhập ngày trả kỳ đầu.", nameof(c));
        return c with { Name = name, Lender = lender, PaidBefore = Math.Clamp(c.PaidBefore, 0, c.Months) };
    }

    // ---- Where it stands --------------------------------------------------------------------------------------------

    /// <summary>
    /// A card or a pay-later. Each bill (made on the statement day) adds the purchases made since the last one (whole),
    /// and the instalments of the plans due on it with their fees; what was owed when it was added to Helm is on the bill
    /// before. What is still to pay is every bill so far less every payment; owed now also counts purchases not billed yet.
    /// </summary>
    public CardStatus Card(WalletCredit card, TimeZoneInfo zone) => Card(card, IdOf(card), zone);

    public CardStatus Card(WalletCredit card, string id, TimeZoneInfo zone)
    {
        var today = WalletFormat.LocalDay(_wallet.Now, zone);
        var moves = _wallet.Transactions()
            // A card's notifications before it was added are in what was owed then; a pay-later's purchases are only ever
            // typed for it (one typed for yesterday counts too).
            .Where(t => (card.Kind == CreditKind.PayLater || t.Value.OccurredAt >= card.CreatedAt) && OnCard(card, id, t.Value.Bank, t.Value.Account))
            .Select(t => (t.Id, T: t.Value, Day: WalletFormat.LocalDay(t.Value.OccurredAt, zone)))
            .ToList();
        // A payment linked from another account counts unless the card's own notification of it is already there.
        var paidFromElsewhere = card.Payments
            .Where(p => _wallet.Get(p.TransactionId) is { } t && !OnCard(card, id, t.Bank, t.Account)
                && !moves.Any(m => m.T.Amount == p.Amount && Math.Abs((m.T.OccurredAt - t.OccurredAt).TotalDays) <= 3))
            .ToList();
        var planned = card.Plans.Select(p => p.TransactionId).ToHashSet(StringComparer.Ordinal);
        var openingDay = LastDay(WalletFormat.LocalDay(card.CreatedAt, zone), Math.Max(1, card.StatementDay));
        string Title(string transactionId) => _wallet.Get(transactionId) is { } t ? (t.Description.Length > 0 ? t.Description : "Đơn mua") : "Đơn mua";

        // The lines billed on statement s (made after the one before it, up to s).
        List<BillLine> LinesOf(DateOnly s)
        {
            var before = LastDay(s.AddDays(-1), card.StatementDay);
            var lines = new List<BillLine>();
            if (openingDay > before && openingDay <= s && card.OpeningOwed > 0) lines.Add(new BillLine("", "Dư nợ khi thêm vào Helm", card.OpeningOwed, 0, 0, 0));
            foreach (var m in moves.Where(m => m.T.Amount < 0 && m.Day > before && m.Day <= s && !planned.Contains(m.Id)))
                lines.Add(new BillLine(m.Id, Title(m.Id), -m.T.Amount, 0, 0, 0));
            foreach (var plan in card.Plans)
                for (var k = 1; k <= plan.Periods; k++)
                {
                    var due = Shift(plan.FirstStatement, k - 1, card.StatementDay);
                    if (due <= before || due > s) continue;
                    var (part, fee) = plan.Instalment(k);
                    lines.Add(new BillLine(plan.TransactionId, Title(plan.TransactionId), part, fee, k, plan.Periods));
                }
            return lines;
        }
        decimal BilledThrough(DateOnly s)
        {
            var total = openingDay <= s ? card.OpeningOwed : 0;
            total += moves.Where(m => m.T.Amount < 0 && m.Day <= s && !planned.Contains(m.Id)).Sum(m => -m.T.Amount);
            foreach (var plan in card.Plans)
                for (var k = 1; k <= plan.Periods; k++)
                    if (Shift(plan.FirstStatement, k - 1, card.StatementDay) <= s)
                    {
                        var (part, fee) = plan.Instalment(k);
                        total += part + fee;
                    }
            return total;
        }
        var paid = moves.Where(m => m.T.Amount > 0).Sum(m => m.T.Amount) + paidFromElsewhere.Sum(p => p.Amount);
        var statementDate = LastDay(today, card.StatementDay);
        var nextDate = NextDay(statementDate, card.StatementDay);
        var billed = BilledThrough(statementDate);
        var fees = FeesThrough(card, statementDate);
        var owed = card.OpeningOwed + moves.Where(m => m.T.Amount < 0).Sum(m => -m.T.Amount) + fees - paid;
        var plans = card.Plans
            .Select(p =>
            {
                var done = Enumerable.Range(1, p.Periods).Count(k => Shift(p.FirstStatement, k - 1, card.StatementDay) <= statementDate);
                var left = Enumerable.Range(done + 1, Math.Max(0, p.Periods - done)).Sum(k => p.Instalment(k).Part);
                return new PlanStatus(p, Title(p.TransactionId), done, left);
            })
            .Where(p => p.Billed < p.Plan.Periods)
            .ToList();
        return new CardStatus(owed, card.Limit, statementDate, billed - BilledThrough(LastDay(statementDate.AddDays(-1), card.StatementDay)),
            Math.Max(0, billed - paid), NextDay(statementDate, card.DueDay))
        {
            NextBill = BilledThrough(nextDate) - billed,
            NextStatementDate = nextDate,
            Lines = LinesOf(statementDate),
            NextLines = LinesOf(nextDate),
            Plans = plans,
        };
    }

    private string IdOf(WalletCredit credit) => _credits.All().FirstOrDefault(c => ReferenceEquals(c.Value, credit) || c.Value == credit)?.Id ?? "";

    /// <summary>The instalment fees billed up to statement <paramref name="s"/>.</summary>
    private static decimal FeesThrough(WalletCredit card, DateOnly s) =>
        card.Plans.Sum(p => Enumerable.Range(1, p.Periods).Where(k => Shift(p.FirstStatement, k - 1, card.StatementDay) <= s).Sum(k => p.Instalment(k).Fee));

    /// <summary>The statement <paramref name="months"/> after <paramref name="first"/>, on the card's statement day.</summary>
    private static DateOnly Shift(DateOnly first, int months, int day)
    {
        var m = new DateOnly(first.Year, first.Month, 1).AddMonths(months);
        return new DateOnly(m.Year, m.Month, Math.Min(day, DateTime.DaysInMonth(m.Year, m.Month)));
    }

    // ---- Purchases on a card or pay-later ---------------------------------------------------------------------------

    /// <summary>
    /// A purchase on a pay-later (typed by hand: no bank tells of it): spending now, in its category, owed on the limit;
    /// with <paramref name="periods"/> above 1 it is paid in instalments at the credit's fee.
    /// </summary>
    public string Buy(string creditId, decimal amount, string description, string? categoryId, DateTimeOffset when, int periods = 1)
    {
        if (_credits.Get(creditId) is not { Kind: CreditKind.PayLater } credit) throw new InvalidOperationException("Khoản trả sau này không còn nữa.");
        if (amount <= 0) throw new ArgumentException("Nhập số tiền đơn mua.", nameof(amount));
        var id = _wallet.AddManual(-amount, description, when, categoryId, bank: credit.Name, account: PayLaterAccount(creditId));
        if (periods > 1) Instalments(creditId, id, periods);
        return id;
    }

    /// <summary>
    /// Turns a purchase made with a card or a pay-later into <paramref name="periods"/> instalments (at the credit's fee,
    /// or <paramref name="feeRate"/>), billed from the next statement on.
    /// </summary>
    public CreditPlan Instalments(string creditId, string transactionId, int periods, decimal? feeRate = null)
    {
        if (periods is < 2 or > 36) throw new ArgumentException("Trả góp từ 2 đến 36 kỳ.", nameof(periods));
        lock (_gate)
        {
            if (_credits.Get(creditId) is not { IsRevolving: true } credit) throw new InvalidOperationException("Khoản này không trả góp được.");
            var t = _wallet.Get(transactionId) ?? throw new InvalidOperationException("Giao dịch này không còn nữa.");
            if (t.Amount >= 0 || !OnCard(credit, creditId, t.Bank, t.Account)) throw new ArgumentException($"Chỉ đơn mua bằng {credit.Name} mới chuyển trả góp được.", nameof(transactionId));
            if (credit.Plans.Any(p => p.TransactionId == transactionId)) throw new InvalidOperationException("Đơn này đã trả góp rồi.");
            var today = WalletFormat.LocalDay(_wallet.Now, TimeZoneInfo.Local);
            var plan = new CreditPlan
            {
                TransactionId = transactionId,
                Amount = -t.Amount,
                Periods = periods,
                FeeRate = Math.Clamp(feeRate ?? credit.FeeRate, 0, 20),
                FirstStatement = NextDay(Max(today, WalletFormat.LocalDay(t.OccurredAt, TimeZoneInfo.Local)), credit.StatementDay),
            };
            _credits.Upsert(creditId, credit with { Plans = [.. credit.Plans, plan] });
            return plan;
        }
    }

    /// <summary>Back to billed whole (a plan added by mistake).</summary>
    public bool CancelInstalments(string transactionId)
    {
        lock (_gate)
        {
            if (_credits.All().FirstOrDefault(c => c.Value.Plans.Any(p => p.TransactionId == transactionId)) is not { } item) return false;
            _credits.Upsert(item.Id, item.Value with { Plans = [.. item.Value.Plans.Where(p => p.TransactionId != transactionId)] });
            return true;
        }
    }

    /// <summary>The plan a purchase is paid in, if any.</summary>
    public CreditPlan? PlanOf(string transactionId) => _credits.All().SelectMany(c => c.Value.Plans).FirstOrDefault(p => p.TransactionId == transactionId);

    /// <summary>
    /// The pay-later a quick add names at its end ("350k áo spl", "2tr tai nghe spl6", "spl 6"): the credit, the description
    /// without the word, and the instalments asked for (1: billed whole).
    /// </summary>
    public (string CreditId, WalletCredit Credit, string Description, int Periods)? FromQuickText(string description)
    {
        var words = description.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0) return null;
        var periods = 1;
        if (words.Count >= 2 && int.TryParse(words[^1], out var n) && n is >= 1 and <= 36)
        {
            periods = n;
            words.RemoveAt(words.Count - 1);
        }
        var last = words[^1].ToLowerInvariant();
        foreach (var item in Open().Where(c => c.Value.Kind == CreditKind.PayLater && c.Value.Keyword.Length > 0))
        {
            var key = item.Value.Keyword;
            if (!last.StartsWith(key, StringComparison.Ordinal)) continue;
            var rest = last[key.Length..];
            if (rest.Length > 0)
            {
                if (periods != 1 || !int.TryParse(rest, out var p) || p is < 1 or > 36) continue;
                periods = p;
            }
            return (item.Id, item.Value, string.Join(' ', words.Take(words.Count - 1)), periods);
        }
        return null;
    }

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    public LoanStatus Loan(WalletCredit loan)
    {
        var plan = LoanMath.Schedule(loan);
        var paid = plan.Where(p => p.Paid).ToList();
        var left = plan.Count == 0 ? loan.Principal : plan.Where(p => p.Paid).Select(p => p.BalanceAfter).DefaultIfEmpty(loan.Principal).Last();
        var next = plan.FirstOrDefault(p => !p.Paid);
        return new LoanStatus(Math.Max(0, left), paid.Count, loan.Months, next, paid.Where(p => !p.BeforeHelm).Sum(p => p.Interest),
            plan.Where(p => !p.Paid).Sum(p => p.Interest), LoanMath.EffectiveRate(loan));
    }

    /// <summary>What to pay next and when, for reminders and the overview; null when nothing is due.</summary>
    public (decimal Amount, DateOnly Due)? NextDue(WalletCredit credit, TimeZoneInfo zone)
    {
        if (!credit.IsOpen) return null;
        if (credit.IsRevolving)
            return Card(credit, zone) is { StillDue: > 0, DueDate: { } d } s ? (s.StillDue, d) : null;
        return Loan(credit).Next is { } n ? (n.Amount, n.Due) : null;
    }

    // ---- Paying ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// A transaction pays <paramref name="creditId"/>: a card's payment is moved money; a loan's instalment counts only
    /// its interest as spending (<see cref="WalletCategories.Interest"/>), the principal brings the loan down.
    /// </summary>
    public CreditPayment Pay(string creditId, string transactionId)
    {
        lock (_gate)
        {
            if (_credits.Get(creditId) is not { } credit) throw new InvalidOperationException("Khoản này không còn nữa.");
            var t = _wallet.Get(transactionId) ?? throw new InvalidOperationException("Giao dịch này không còn nữa.");
            if (t.Amount >= 0) throw new ArgumentException("Chỉ khoản chi mới trả được nợ.", nameof(transactionId));
            if (ForTransaction(transactionId) is not null) throw new InvalidOperationException("Khoản này đã trả cho một khoản tín dụng.");
            var amount = -t.Amount;
            CreditPayment payment;
            if (credit.IsRevolving)
            {
                // The purchases were spending when made; only instalment fees billed and not paid yet are spending now.
                var statement = LastDay(WalletFormat.LocalDay(_wallet.Now, TimeZoneInfo.Local), credit.StatementDay);
                var unpaidFees = Math.Max(0, FeesThrough(credit, statement) - credit.Payments.Sum(p => p.Interest));
                var fee = Math.Min(amount, unpaidFees);
                payment = new CreditPayment { TransactionId = transactionId, Amount = amount, Principal = amount - fee, Interest = fee, At = t.OccurredAt };
                if (fee > 0) _wallet.SetCounted(transactionId, WalletCategories.Interest, -fee);
                else _wallet.SetCounted(transactionId, WalletCategories.Credit, null);
            }
            else
            {
                var plan = LoanMath.Schedule(credit);
                var next = plan.FirstOrDefault(p => !p.Paid) ?? throw new InvalidOperationException("Khoản vay này đã trả hết.");
                var interest = Math.Min(next.Interest, amount);
                payment = new CreditPayment
                {
                    TransactionId = transactionId, Amount = amount, Period = next.Number, Principal = amount - interest, Interest = interest, At = t.OccurredAt,
                };
                _wallet.SetCounted(transactionId, WalletCategories.Interest, -interest);
            }
            var updated = credit with { Payments = [.. credit.Payments, payment] };
            if (credit.Kind == CreditKind.Loan && Loan(updated).Left <= 0) updated = updated with { ClosedAt = _wallet.Now };
            _credits.Upsert(creditId, updated);
            return payment;
        }
    }

    /// <summary>Takes a payment off its credit: the transaction waits for a category again.</summary>
    public bool Unpay(string transactionId)
    {
        lock (_gate)
        {
            if (ForTransaction(transactionId) is not { } item) return false;
            var credit = item.Value;
            _credits.Upsert(item.Id, credit with { Payments = [.. credit.Payments.Where(p => p.TransactionId != transactionId)], ClosedAt = credit.Kind == CreditKind.Loan ? null : credit.ClosedAt });
            _wallet.SetCounted(transactionId, null, null);
            return true;
        }
    }

    /// <summary>The latest day <paramref name="day"/> of a month on or before <paramref name="today"/>.</summary>
    internal static DateOnly LastDay(DateOnly today, int day)
    {
        var thisMonth = new DateOnly(today.Year, today.Month, Math.Min(day, DateTime.DaysInMonth(today.Year, today.Month)));
        if (thisMonth <= today) return thisMonth;
        var prev = today.AddMonths(-1);
        return new DateOnly(prev.Year, prev.Month, Math.Min(day, DateTime.DaysInMonth(prev.Year, prev.Month)));
    }

    /// <summary>The first day <paramref name="day"/> of a month after <paramref name="after"/>.</summary>
    public static DateOnly NextDay(DateOnly after, int day)
    {
        var thisMonth = new DateOnly(after.Year, after.Month, Math.Min(day, DateTime.DaysInMonth(after.Year, after.Month)));
        if (thisMonth > after) return thisMonth;
        var next = after.AddMonths(1);
        return new DateOnly(next.Year, next.Month, Math.Min(day, DateTime.DaysInMonth(next.Year, next.Month)));
    }
}
