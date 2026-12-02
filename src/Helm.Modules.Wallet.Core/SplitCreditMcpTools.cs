using System.Globalization;
using System.Text.Json;
using Helm.Core.Mcp;

namespace Helm.Modules.Wallet;

/// <summary>
/// Credits (credit cards, loans paid in instalments) and split sessions (money the user paid for friends until they pay
/// back) for AI agents: read them, add one, link a Wallet transaction (a payment, money paid back), close a session.
/// Transaction ids come from wallet_unfiled or the Wallet's other tools.
/// </summary>
public sealed class SplitCreditMcpTools(CreditBook credits, SplitBook splits, WalletStore store, BillBook? bills = null) : IMcpToolProvider
{
    public string? ModuleId => WalletIds.ModuleId;

    private static TimeZoneInfo Zone => TimeZoneInfo.Local;

    public IEnumerable<McpTool> Tools =>
    [
        new("wallet_credits",
            "The user's credit cards, pay-later (SPayLater) and loans: what is owed, the next payment (amount, due day); a card's or " +
            "pay-later's limit, last bill and its lines, the next bill so far and the purchases in instalments; a loan's rate, method, " +
            "instalments paid, interest left and its real yearly rate (a flat-rate loan costs far more than it says). Purchases on a card " +
            "or pay-later count as spending when made; only interest and instalment fees count when paid.",
            McpArgs.Schema(
                ("include_closed", McpArgs.Flag("Also cards closed and loans paid off."), false),
                ("schedule", McpArgs.Flag("Each loan's instalments (due day, principal, interest, balance after, paid)."), false)),
            (args, _) => Task.FromResult<object?>(ListCredits(args)))
        {
            ReadOnly = true,
            Brief = "Credit cards, pay-later and loans: owed, next payment, bills and their lines, instalment plans, loan rate, real yearly rate.",
            BriefArgs = new Dictionary<string, string> { ["schedule"] = "each loan's instalments" },
            BriefResult = McpTool.Drop("currency", "schedule"),
        },
        new("wallet_credit_add",
            "Add a credit card or a loan. A card: its bank, last digits (its spending is found in the bank's notifications by them), limit, " +
            "statement and due days, what is owed now. A loan: amount, yearly rate, months, how interest is worked out, first due day, " +
            "instalments already paid before.",
            McpArgs.Schema(
                ("kind", McpArgs.OneOf("A credit card, a pay-later limit (SPayLater) or a loan.", "card", "paylater", "loan"), true),
                ("name", McpArgs.Text("What the user calls it: Thẻ VIB, Vay mua xe."), true),
                ("lender", McpArgs.Text("The bank or company (VIB, FE Credit); for a card, as its notifications name the bank."), false),
                ("card_digits", McpArgs.Text("A card's last 4 digits."), false),
                ("limit", McpArgs.Text("A card's limit, in đồng (30tr)."), false),
                ("statement_day", McpArgs.Number("A card's or pay-later's bill day of the month (1-31)."), false),
                ("due_day", McpArgs.Number("A card's or pay-later's payment due day of the month (1-31)."), false),
                ("owed", McpArgs.Text("What is owed on it now, in đồng."), false),
                ("keyword", McpArgs.Text("A pay-later's word for the quick add (spl): \"350k áo spl\"."), false),
                ("fee_rate", McpArgs.Text("A card's or pay-later's fee per instalment, percent of the purchase (SPayLater 2.95)."), false),
                ("principal", McpArgs.Text("A loan's amount, in đồng."), false),
                ("annual_rate", McpArgs.Text("A loan's yearly rate in percent (10.5). A monthly flat rate of 1.5% is 18."), false),
                ("months", McpArgs.Number("A loan's number of monthly instalments."), false),
                ("method", McpArgs.OneOf("How interest is worked out: annuity (dư nợ giảm dần, the same instalment; banks), equal_principal (gốc đều), flat (lãi phẳng, on the whole loan; finance companies). Default annuity.",
                    "annuity", "equal_principal", "flat"), false),
                ("first_due", McpArgs.Text("A loan's first instalment due day: 2026-12-05."), false),
                ("paid_before", McpArgs.Number("Instalments of the loan already paid before it was added."), false)),
            (args, _) => Task.FromResult<object?>(AddCredit(args)))
        {
            Undo = (result, _) =>
            {
                var id = WalletArgs.Id(result);
                McpTool.Undone(credits.Get(id) is not null);
                credits.Delete(id);
                return Task.CompletedTask;
            },
            Brief = "Add a credit card (bank, last digits, limit, statement/due days, owed) or a loan (amount, yearly %, months, method, first due, paid before).",
            BriefArgs = new Dictionary<string, string> { ["kind"] = "card | paylater | loan", ["method"] = "annuity | equal_principal | flat", ["annual_rate"] = "percent a year" },
            BriefResult = McpTool.Keep("id", "name", "owed", "next_payment"),
        },
        new("wallet_credit_pay",
            "A transaction already in the Wallet (money out) pays a credit: a card's payment stops counting as spending (the card's spending " +
            "counted already); a loan's instalment counts only its interest as spending and brings the loan down by the rest.",
            McpArgs.Schema(
                ("transaction", McpArgs.Text("The transaction's id."), true),
                ("credit", McpArgs.Text("The card's or loan's name or id (from wallet_credits)."), true)),
            (args, _) => Task.FromResult<object?>(PayCredit(args)))
        {
            Undo = (result, _) => { McpTool.Undone(credits.Unpay(WalletArgs.Id(result, "transaction"))); return Task.CompletedTask; },
            Brief = "A Wallet transaction (money out) pays a card or a loan's instalment (only the interest counts as spending).",
            BriefResult = McpTool.Keep("credit", "period", "interest", "principal", "owed"),
        },
        new("wallet_paylater_buy",
            "The user bought something with a pay-later (SPayLater): no bank tells of it, so it is saved here. It is spending now, in its " +
            "category, and owed on the pay-later's next bill; with periods above 1 it is paid in instalments at the pay-later's fee.",
            McpArgs.Schema(
                ("amount", McpArgs.Text("What it cost, in đồng (350k)."), true),
                ("description", McpArgs.Text("What it was (áo khoác)."), true),
                ("category", McpArgs.Text("Its spending category (optional)."), false),
                ("periods", McpArgs.Number("Instalments (3, 6, 12); left out: billed whole next time."), false),
                ("credit", McpArgs.Text("The pay-later's name or id; left out: the only one."), false),
                ("when", McpArgs.Text("When, the user's local time (2026-12-02T20:00); left out: now."), false)),
            (args, _) => Task.FromResult<object?>(Buy(args)))
        {
            Undo = (result, _) =>
            {
                var id = WalletArgs.Id(result, "transaction");
                credits.CancelInstalments(id);
                McpTool.Undone(store.Delete(id));
                return Task.CompletedTask;
            },
            Brief = "A purchase with SPayLater (spending now, owed on the next bill); periods > 1: in instalments.",
            BriefResult = McpTool.Keep("transaction", "credit", "periods", "per_instalment", "next_bill"),
        },
        new("wallet_credit_instalments",
            "Turn a purchase already made with a card or pay-later (its transaction) into instalments: it leaves the next bill and comes " +
            "back in equal parts from the bill after, each with the credit's fee (spending when paid).",
            McpArgs.Schema(
                ("transaction", McpArgs.Text("The purchase's id."), true),
                ("periods", McpArgs.Number("How many (2-36)."), true)),
            (args, _) => Task.FromResult<object?>(Instalments(args)))
        {
            Undo = (result, _) => { McpTool.Undone(credits.CancelInstalments(WalletArgs.Id(result, "transaction"))); return Task.CompletedTask; },
            Brief = "Turn a card/pay-later purchase (transaction id) into instalments from the next bill.",
            BriefResult = McpTool.Keep("credit", "periods", "per_instalment", "fee_per_instalment"),
        },
        new("wallet_mandatory",
            "What a month must pay before anything else: every monthly bill (rent, electricity…), every loan instalment and every card or " +
            "pay-later bill due in it, with the total, what is paid and what is left. Default: this month and the next.",
            McpArgs.Schema(("month", McpArgs.Text("A month as 2027-01; left out: this month and the next."), false)),
            (args, _) => Task.FromResult<object?>(Mandatory(args)))
        {
            ReadOnly = true,
            Brief = "A month's must-pays (bills, instalments, card/pay-later bills): total, paid, left. Default this month and next.",
            BriefResult = McpTool.Drop("currency"),
        },
        new("wallet_splits",
            "Split sessions: money the user paid for several people (a dinner, a trip) while they pay it back. Each: who owes what, who paid " +
            "back, what is still waited for, and what the user spends if it is closed now. Open ones are not spending yet.",
            McpArgs.Schema(("include_closed", McpArgs.Flag("Also closed sessions (latest first)."), false)),
            (args, _) => Task.FromResult<object?>(ListSplits(args)))
        {
            ReadOnly = true,
            Brief = "Split sessions (paid for friends, waiting to be paid back): each person's part and payback, waiting, spent if closed now.",
            BriefResult = McpTool.Drop("currency"),
        },
        new("wallet_split_start",
            "The user paid for several people (\"anh trả 2tr4 tiền nhậu, chia 4\"): a transaction already in the Wallet (money out) opens a " +
            "split session. It is not spending until closed; then what was not paid back is. The user's own part is what is left of the total.",
            McpArgs.Schema(
                ("transaction", McpArgs.Text("The payment's id (money out)."), true),
                ("people", McpArgs.List("The others: names (\"Nam\") shared evenly with the user, or with their own part (\"Hà=500k\")."), true),
                ("name", McpArgs.Text("The session's name (Nhậu 2/12). Default: the transaction's description."), false),
                ("category", McpArgs.Text("The spending category the user's part goes in when closed. Default Ăn uống."), false),
                ("session", McpArgs.Text("An open session's name or id: the payment joins it instead (the taxi after the dinner); people are then left as they are."), false)),
            (args, _) => Task.FromResult<object?>(StartSplit(args)))
        {
            Undo = (result, _) =>
            {
                if (result.TryGetProperty("joined", out var joined) && joined.GetBoolean()) McpTool.Undone(splits.Unlink(WalletArgs.Id(result, "transaction")));
                else splits.Delete(WalletArgs.Id(result));
                return Task.CompletedTask;
            },
            Brief = "A payment (transaction id, money out) for several people opens a split session (not spending until closed); or joins an open one.",
            BriefArgs = new Dictionary<string, string> { ["people"] = "\"Nam\" (even) or \"Hà=500k\"", ["session"] = "join this open session instead" },
            BriefResult = McpTool.Keep("id", "name", "mine", "people"),
        },
        new("wallet_split_repay",
            "Money that came in (a transaction already in the Wallet) is someone paying a split session back: it is not income. Without " +
            "session or person, Helm matches them (a name in the bank's words, or the exact amount still waited for).",
            McpArgs.Schema(
                ("transaction", McpArgs.Text("The money in's id."), true),
                ("person", McpArgs.Text("Who paid. Left out: Helm's guess."), false),
                ("session", McpArgs.Text("The open session's name or id. Left out: Helm's guess, or the only open one."), false)),
            (args, _) => Task.FromResult<object?>(Repay(args)))
        {
            Undo = (result, _) => { McpTool.Undone(splits.Unlink(WalletArgs.Id(result, "transaction"))); return Task.CompletedTask; },
            Brief = "Money in (transaction id) pays a split session back (not income); person and session guessed when left out.",
            BriefResult = McpTool.Keep("session", "person", "amount", "waiting"),
        },
        new("wallet_split_close",
            "Close a split session: what was not paid back becomes the user's spending in its category, on the day it was paid. Whoever " +
            "has not paid: the user treats them.",
            McpArgs.Schema(("session", McpArgs.Text("The open session's name or id."), true)),
            (args, _) => Task.FromResult<object?>(CloseSplit(args)))
        {
            Undo = (result, _) => { splits.Reopen(WalletArgs.Id(result)); return Task.CompletedTask; },
            Brief = "Close a split session: what was not paid back is the user's spending; who did not pay is treated.",
            BriefResult = McpTool.Keep("name", "spent"),
        },
    ];

    // ---- Credits ------------------------------------------------------------------------------------------------------

    private object ListCredits(JsonElement args)
    {
        var all = McpArgs.Bool(args, "include_closed") == true ? credits.All() : credits.Open();
        var schedule = McpArgs.Bool(args, "schedule") == true;
        return all.Select(item => Describe(item.Id, item.Value, schedule)).ToList();
    }

    private object Describe(string id, WalletCredit c, bool schedule = false)
    {
        var next = credits.NextDue(c, Zone);
        var nextPayment = next is { } n ? new { amount = n.Amount, due = Day(n.Due) } : null;
        if (c.IsRevolving)
        {
            var s = credits.Card(c, id, Zone);
            object Line(BillLine l) => new { purchase = l.Title, amount = l.Amount, fee = l.Fee, instalment = l.Periods > 0 ? $"{l.Instalment}/{l.Periods}" : null };
            return new
            {
                id, kind = c.Kind == CreditKind.PayLater ? "paylater" : "card", name = c.Name, lender = c.Lender, card_digits = c.CardDigits,
                keyword = c.Keyword, fee_rate = c.FeeRate, closed = !c.IsOpen,
                owed = s.Owed, limit = c.Limit, used = Math.Round(s.Used, 3), statement_day = c.StatementDay, due_day = c.DueDay,
                last_bill = s.StatementDate is { } d ? Day(d) : null, last_bill_amount = s.Statement, still_due = s.StillDue,
                last_bill_lines = s.Lines.Select(Line).ToList(),
                next_bill = s.NextStatementDate is { } nd ? Day(nd) : null, next_bill_so_far = s.NextBill,
                instalment_plans = s.Plans.Select(p => new
                {
                    purchase = p.Title, transaction = p.Plan.TransactionId, amount = p.Plan.Amount, periods = p.Plan.Periods,
                    fee_rate = p.Plan.FeeRate, billed = p.Billed, left = p.Left,
                }).ToList(),
                next_payment = nextPayment, currency = WalletFormat.Currency,
            };
        }
        var l = credits.Loan(c);
        return new
        {
            id, kind = "loan", name = c.Name, lender = c.Lender, closed = !c.IsOpen,
            owed = l.Left, principal = c.Principal, annual_rate = c.AnnualRate, method = Method(c.Method), months = c.Months,
            paid_instalments = l.PaidCount, interest_paid = l.InterestPaid, interest_left = l.InterestLeft,
            real_yearly_rate = Math.Round(l.EffectiveRate * 100, 1),
            next_payment = l.Next is { } p ? new { number = p.Number, amount = p.Amount, principal = p.Principal, interest = p.Interest, due = Day(p.Due) } : null,
            schedule = schedule
                ? LoanMath.Schedule(c).Select(p => new { number = p.Number, due = Day(p.Due), principal = p.Principal, interest = p.Interest, balance_after = p.BalanceAfter, paid = p.Paid }).ToList()
                : null,
            currency = WalletFormat.Currency,
        };
    }

    private object AddCredit(JsonElement args)
    {
        var kind = McpArgs.RequiredString(args, "kind") switch { "loan" => CreditKind.Loan, "paylater" => CreditKind.PayLater, _ => CreditKind.Card };
        var credit = new WalletCredit
        {
            Kind = kind,
            Name = McpArgs.RequiredString(args, "name"),
            Lender = McpArgs.String(args, "lender") ?? "",
            CardDigits = McpArgs.String(args, "card_digits") ?? "",
            Limit = WalletArgs.Amount(args, "limit") ?? 0,
            StatementDay = McpArgs.Int(args, "statement_day") ?? 0,
            DueDay = McpArgs.Int(args, "due_day") ?? 0,
            OpeningOwed = WalletArgs.Amount(args, "owed") ?? 0,
            Principal = WalletArgs.Amount(args, "principal") ?? 0,
            AnnualRate = McpArgs.String(args, "annual_rate") is { } rate && decimal.TryParse(rate.Replace(',', '.').TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var r) ? r : 0,
            Months = McpArgs.Int(args, "months") ?? 0,
            Method = McpArgs.String(args, "method") switch { "flat" => LoanMethod.Flat, "equal_principal" => LoanMethod.EqualPrincipal, _ => LoanMethod.Annuity },
            FirstDue = McpArgs.String(args, "first_due") is { } due && DateOnly.TryParseExact(due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : default,
            PaidBefore = McpArgs.Int(args, "paid_before") ?? 0,
            Keyword = McpArgs.String(args, "keyword") ?? (kind == CreditKind.PayLater ? "spl" : ""),
            FeeRate = McpArgs.String(args, "fee_rate") is { } fee && decimal.TryParse(fee.Replace(',', '.').TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var f) ? f
                : kind == CreditKind.PayLater ? 2.95m : 0,
        };
        var id = Try(() => credits.Add(credit));
        return Describe(id, credits.Get(id)!);
    }

    private object PayCredit(JsonElement args)
    {
        var transaction = Transaction(args);
        var credit = FindCredit(McpArgs.RequiredString(args, "credit"));
        var payment = Try(() => credits.Pay(credit.Id, transaction));
        var updated = credits.Get(credit.Id)!;
        return new
        {
            transaction, credit = updated.Name, credit_id = credit.Id, amount = payment.Amount,
            period = payment.Period > 0 ? payment.Period : (int?)null,
            interest = payment.Period > 0 ? payment.Interest : (decimal?)null,
            principal = payment.Period > 0 ? payment.Principal : (decimal?)null,
            owed = updated.IsRevolving ? credits.Card(updated, credit.Id, Zone).Owed : credits.Loan(updated).Left,
            fee = payment.Period == 0 && payment.Interest > 0 ? payment.Interest : (decimal?)null,
            currency = WalletFormat.Currency,
        };
    }

    private Helm.Core.Sync.SyncedItem<WalletCredit> FindCredit(string wanted)
    {
        var all = credits.All();
        if (all.FirstOrDefault(c => c.Id == wanted) is { } byId) return byId;
        var key = WalletText.Fold(wanted.Trim());
        var named = all.Where(c => c.Value.IsOpen && (WalletText.Fold(c.Value.Name) == key || WalletText.Fold(c.Value.Name).Contains(key, StringComparison.Ordinal))).ToList();
        return named.Count == 1 ? named[0]
            : throw new McpToolException(all.Count == 0 ? "There are no credits yet: add one with wallet_credit_add."
                : $"There is no single credit {wanted}. Credits: {string.Join(", ", all.Where(c => c.Value.IsOpen).Select(c => c.Value.Name))}.");
    }

    private object Buy(JsonElement args)
    {
        var amount = WalletArgs.RequiredAmount(args, "amount");
        var laters = credits.Open().Where(c => c.Value.Kind == CreditKind.PayLater).ToList();
        var credit = McpArgs.String(args, "credit") is { Length: > 0 } wanted ? FindCredit(wanted)
            : laters is [var only] ? only
            : throw new McpToolException(laters.Count == 0 ? "There is no pay-later yet: add it with wallet_credit_add (kind paylater)."
                : "Which pay-later? " + string.Join(", ", laters.Select(c => c.Value.Name)));
        var category = McpArgs.String(args, "category") is { Length: > 0 } name ? Category(name) : null;
        var when = McpArgs.String(args, "when") is { } text ? WalletArgs.When(text, Zone) : store.Now;
        var periods = McpArgs.Int(args, "periods") ?? 1;
        var id = Try(() => credits.Buy(credit.Id, Math.Abs(amount), McpArgs.RequiredString(args, "description"), category, when, periods));
        var plan = credits.PlanOf(id);
        var updated = credits.Get(credit.Id)!;
        return new
        {
            transaction = id, credit = updated.Name, amount = Math.Abs(amount), periods,
            per_instalment = plan is null ? (decimal?)null : plan.Instalment(1).Part + plan.Instalment(1).Fee,
            next_bill = credits.Card(updated, credit.Id, Zone).NextBill, currency = WalletFormat.Currency,
        };
    }

    private object Instalments(JsonElement args)
    {
        var transaction = Transaction(args);
        var credit = credits.MadeWith(store.Get(transaction)!) ?? throw new McpToolException("That purchase was not made with a card or pay-later Helm knows.");
        var plan = Try(() => credits.Instalments(credit.Id, transaction, McpArgs.Int(args, "periods") ?? 0));
        var (part, fee) = plan.Instalment(1);
        return new
        {
            transaction, credit = credit.Value.Name, periods = plan.Periods, per_instalment = part + fee, fee_per_instalment = fee,
            first_bill = Day(plan.FirstStatement), currency = WalletFormat.Currency,
        };
    }

    private object Mandatory(JsonElement args)
    {
        var today = WalletFormat.LocalDay(store.Now, Zone);
        var months = McpArgs.String(args, "month") is { Length: > 0 } text
            ? [DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : throw new McpToolException("month is like 2027-01.")]
            : new[] { today, today.AddMonths(1) };
        return months.Select(m => MandatorySpending.For(m, bills, credits, Zone)).Select(m => new
        {
            month = m.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), total = m.Total, left = m.Left, unknown_amounts = m.Unknown,
            items = m.Items.Select(i => new { what = i.Title, amount = i.Amount, due = Day(i.Due), paid = i.Paid, kind = i.Kind.ToString().ToLowerInvariant() }).ToList(),
            currency = WalletFormat.Currency,
        }).ToList();
    }

    // ---- Splits -------------------------------------------------------------------------------------------------------

    private object ListSplits(JsonElement args)
    {
        var all = McpArgs.Bool(args, "include_closed") == true ? splits.All() : splits.Open();
        return all.Select(item => DescribeSplit(item.Id, item.Value)).ToList();
    }

    private object DescribeSplit(string id, WalletSplit split)
    {
        var s = splits.Status(split);
        return new
        {
            id, name = split.Name, category = store.Category(split.CategoryId)?.Name, open = split.IsOpen,
            paid_out = s.PaidOut, paid_back = s.Back, waiting = s.Waiting, mine = s.Mine, spent_if_closed = s.SpentIfClosed,
            people = split.People.Select(p => new { name = p.Name, share = p.Share, paid_back = split.RepaidBy(p.Name) }).ToList(),
            payments = split.Paid, currency = WalletFormat.Currency,
        };
    }

    private object StartSplit(JsonElement args)
    {
        var transaction = Transaction(args);
        if (McpArgs.String(args, "session") is { Length: > 0 } wanted)
        {
            var open = FindSplit(wanted);
            Try(() => splits.AddPaid(open.Id, transaction));
            return new { id = open.Id, transaction, joined = true, name = open.Value.Name };
        }
        var t = store.Get(transaction) ?? throw new McpToolException("There is no such transaction.");
        var total = -t.Amount;
        var entries = McpArgs.Strings(args, "people").Select(p => p.Split('=', 2)).ToList();
        var even = SplitBook.Evenly(total, entries.Where(e => e.Length == 1).Select(e => e[0]));
        var typed = entries.Where(e => e.Length == 2).Select(e => new SplitPerson
        {
            Name = e[0].Trim(),
            Share = WalletText.TryParseAmount(e[1], out var a) ? a : throw new McpToolException($"\"{e[1]}\" is not an amount."),
        });
        if (entries.Any(e => e.Length == 2) && entries.Any(e => e.Length == 1))
        {
            // Some with their own part: the rest share what is left evenly with the user.
            var left = total - typed.Sum(p => p.Share);
            even = SplitBook.Evenly(Math.Max(0, left), entries.Where(e => e.Length == 1).Select(e => e[0]));
        }
        var people = typed.Concat(even).ToList();
        var category = Category(McpArgs.String(args, "category"));
        var id = Try(() => splits.Start(transaction, McpArgs.String(args, "name") ?? "", category, people));
        var split = splits.Get(id)!;
        return new
        {
            id, transaction, joined = false, name = split.Name, mine = splits.Status(split).Mine,
            people = split.People.Select(p => new { name = p.Name, share = p.Share }).ToList(), currency = WalletFormat.Currency,
        };
    }

    private object Repay(JsonElement args)
    {
        var transaction = Transaction(args);
        var t = store.Get(transaction) ?? throw new McpToolException("There is no such transaction.");
        var guess = splits.Guess(t);
        var session = McpArgs.String(args, "session") is { Length: > 0 } wanted ? FindSplit(wanted).Id
            : guess?.SplitId ?? (splits.Open() is [var only] ? only.Id : throw new McpToolException("Which session? Open ones: " + OpenNames()));
        var person = McpArgs.String(args, "person") is { Length: > 0 } who ? who
            : guess is not null && guess.SplitId == session ? guess.Person
            : throw new McpToolException("Who paid? Ask the user.");
        Try(() => splits.Repay(session, transaction, person));
        var split = splits.Get(session)!;
        return new { transaction, session = split.Name, session_id = session, person, amount = t.Amount, waiting = splits.Status(split).Waiting, currency = WalletFormat.Currency };
    }

    private object CloseSplit(JsonElement args)
    {
        var split = FindSplit(McpArgs.RequiredString(args, "session"));
        var spent = Try(() => splits.Close(split.Id));
        return new { id = split.Id, name = split.Value.Name, spent, currency = WalletFormat.Currency };
    }

    private Helm.Core.Sync.SyncedItem<WalletSplit> FindSplit(string wanted)
    {
        var open = splits.Open();
        if (open.FirstOrDefault(s => s.Id == wanted) is { } byId) return byId;
        var key = WalletText.Fold(wanted.Trim());
        var named = open.Where(s => WalletText.Fold(s.Value.Name).Contains(key, StringComparison.Ordinal)).ToList();
        return named.Count == 1 ? named[0] : throw new McpToolException($"There is no single open session {wanted}. Open ones: {OpenNames()}");
    }

    private string OpenNames() => splits.Open() is { Count: > 0 } open ? string.Join(", ", open.Select(s => s.Value.Name)) : "none.";

    // ---- Shared -------------------------------------------------------------------------------------------------------

    private string Transaction(JsonElement args)
    {
        var id = McpArgs.RequiredString(args, "transaction");
        return store.Get(id) is not null ? id : throw new McpToolException("There is no transaction with that id (wallet_unfiled lists the ones waiting).");
    }

    private string Category(string? name)
    {
        if (name is not { Length: > 0 }) return WalletCategories.Food;
        return store.Categories().FirstOrDefault(c => c.Kind == CategoryKind.Expense && string.Equals(c.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase))?.Id
            ?? throw new McpToolException($"There is no spending category {name}. Use one of: {string.Join(", ", store.Categories().Where(c => c.Kind == CategoryKind.Expense).Select(c => c.Name))}.");
    }

    private static T Try<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new McpToolException(ex.Message.Split(" (Parameter", StringSplitOptions.None)[0]);
        }
    }

    private static void Try(Action action) => Try(() => { action(); return 0; });

    private static string Method(LoanMethod method) => method switch { LoanMethod.Flat => "flat", LoanMethod.EqualPrincipal => "equal_principal", _ => "annuity" };

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
