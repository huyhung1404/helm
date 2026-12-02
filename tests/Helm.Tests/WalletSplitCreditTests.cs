using System.Text.Json;
using Helm.Modules.Wallet;

namespace Helm.Tests;

/// <summary>
/// Split sessions (money paid for friends until they pay it back) and credits (cards, loans): what counts as the user's
/// spending, and when.
/// </summary>
public sealed class WalletSplitCreditTests
{
    private static readonly TimeZoneInfo Ict = TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");
    private readonly ManualTime _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly WalletStore _wallet;
    private readonly SplitBook _splits;
    private readonly CreditBook _credits;

    public WalletSplitCreditTests()
    {
        _wallet = new WalletStore(new MemorySynced<WalletTransaction>(), new MemorySynced<WalletCategory>(), new MemorySynced<WalletBudget>(), _time);
        _splits = new SplitBook(new MemorySynced<WalletSplit>(), _wallet);
        _credits = new CreditBook(new MemorySynced<WalletCredit>(), _wallet);
    }

    private decimal SpentThisMonth() =>
        WalletStats.Month(_wallet.Transactions(), _wallet.Categories(includeHidden: true), new DateOnly(2026, 12, 1), _time.Now, Ict).Spent;

    private decimal EarnedThisMonth() =>
        WalletStats.Month(_wallet.Transactions(), _wallet.Categories(includeHidden: true), new DateOnly(2026, 12, 1), _time.Now, Ict).Income;

    [Fact]
    public void Money_paid_for_friends_is_not_spending_until_the_session_is_closed_then_only_what_was_not_paid_back()
    {
        var bill = _wallet.AddManual(-2_000_000, "Nhậu", _time.Now.AddHours(-3), null);
        var people = SplitBook.Evenly(2_000_000, ["Nam", "Hà", "Tú", "Long"]);
        Assert.All(people, p => Assert.Equal(400_000m, p.Share));
        var split = _splits.Start(bill, "Nhậu 2/12", WalletCategories.Food, people);
        Assert.Equal(0m, SpentThisMonth());

        var nam = _wallet.AddManual(400_000, "NGUYEN VAN NAM chuyen tien", _time.Now, null);
        var guess = _splits.Guess(_wallet.Get(nam)!);
        Assert.Equal(("Nam", true), (guess!.Person, guess.Sure));
        _splits.Repay(split, nam, guess.Person);
        var ha = _wallet.AddManual(400_000, "CK", _time.Now, null);
        // Nobody named: the amount fits the first one still waiting.
        Assert.Equal(("Hà", false), (_splits.Guess(_wallet.Get(ha)!)!.Person, _splits.Guess(_wallet.Get(ha)!)!.Sure));
        _splits.Repay(split, ha, "Hà");
        Assert.Equal(0m, EarnedThisMonth());
        Assert.Equal(new SplitStatus(2_000_000, 800_000, 800_000, 400_000, 2, 4), _splits.Status(_splits.Get(split)!));

        // Tú and Long never pay: the user treats them.
        Assert.Equal(1_200_000m, _splits.Close(split));
        Assert.Equal(1_200_000m, SpentThisMonth());
        Assert.Equal(WalletCategories.Food, _wallet.Get(bill)!.CategoryId);
        Assert.Equal(-2_000_000m, _wallet.Get(bill)!.Amount);
        Assert.Equal(0m, EarnedThisMonth());

        _splits.Reopen(split);
        Assert.Equal(0m, SpentThisMonth());
        _splits.Delete(split);
        Assert.Null(_wallet.Get(bill)!.CategoryId);
        Assert.Null(_wallet.Get(nam)!.CategoryId);
    }

    [Fact]
    public void Two_payments_in_one_session_share_what_is_spent()
    {
        var dinner = _wallet.AddManual(-1_500_000, "Nhậu", _time.Now.AddHours(-3), null);
        var taxi = _wallet.AddManual(-500_000, "Taxi", _time.Now.AddHours(-1), null);
        var split = _splits.Start(dinner, "", WalletCategories.Food, [new SplitPerson { Name = "Nam", Share = 1_000_000 }]);
        _splits.AddPaid(split, taxi);
        Assert.Equal("Nhậu", _splits.Get(split)!.Name);
        // Nam never paid back: all of it is the user's, each payment its own part.
        _splits.Close(split);
        Assert.Equal((-1_500_000m, -500_000m), (_wallet.Get(dinner)!.Counts, _wallet.Get(taxi)!.Counts));
        Assert.Throws<InvalidOperationException>(() => _splits.Repay(split, _wallet.AddManual(100, "x", _time.Now, null), "Nam"));
    }

    [Fact]
    public void A_bank_loan_has_the_same_instalment_every_month_and_its_principal_adds_up()
    {
        var loan = new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "Vay mua xe", Principal = 100_000_000, AnnualRate = 12, Months = 12,
            Method = LoanMethod.Annuity, FirstDue = new DateOnly(2027, 1, 5),
        };
        var plan = LoanMath.Schedule(loan);
        Assert.Equal(12, plan.Count);
        Assert.Equal(1_000_000m, plan[0].Interest);
        Assert.InRange(plan[0].Amount, 8_884_000m, 8_886_000m);
        Assert.InRange(plan[5].Amount, 8_884_000m, 8_886_000m);
        Assert.Equal(100_000_000m, plan.Sum(p => p.Principal));
        Assert.Equal(0m, plan[^1].BalanceAfter);
        Assert.Equal(new DateOnly(2027, 2, 5), plan[1].Due);
        Assert.InRange(LoanMath.EffectiveRate(loan), 0.1199, 0.1201);
    }

    [Fact]
    public void A_flat_rate_costs_far_more_than_it_says()
    {
        // "1.5%/tháng": 18%/năm on the whole loan, every month.
        var loan = new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "Trả góp điện thoại", Principal = 12_000_000, AnnualRate = 18, Months = 12,
            Method = LoanMethod.Flat, FirstDue = new DateOnly(2027, 1, 10),
        };
        var plan = LoanMath.Schedule(loan);
        Assert.All(plan, p => Assert.Equal(180_000m, p.Interest));
        Assert.All(plan, p => Assert.Equal(1_000_000m, p.Principal));
        Assert.InRange(LoanMath.EffectiveRate(loan), 0.31, 0.34);
    }

    [Fact]
    public void Only_an_instalments_interest_is_spending_and_a_loan_added_halfway_starts_from_where_it_is()
    {
        var id = _credits.Add(new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "Vay", Lender = "VPBank", Principal = 12_000_000, AnnualRate = 12, Months = 12,
            Method = LoanMethod.EqualPrincipal, FirstDue = new DateOnly(2026, 8, 5), PaidBefore = 4,
        });
        var status = _credits.Loan(_credits.Get(id)!);
        Assert.Equal(8_000_000m, status.Left);
        Assert.Equal(5, status.Next!.Number);
        Assert.Equal(1_000_000m, status.Next.Principal);
        Assert.Equal(80_000m, status.Next.Interest);

        var paid = _wallet.AddManual(-1_080_000, "VPBANK TRA NO", _time.Now, null);
        var payment = _credits.Pay(id, paid);
        Assert.Equal((5, 1_000_000m, 80_000m), (payment.Period, payment.Principal, payment.Interest));
        Assert.Equal(80_000m, SpentThisMonth());
        Assert.Equal(WalletCategories.Interest, _wallet.Get(paid)!.CategoryId);
        Assert.Equal(7_000_000m, _credits.Loan(_credits.Get(id)!).Left);

        // Unlinked: a payment waiting for a category, all of it spending again until it gets one.
        _credits.Unpay(paid);
        Assert.Equal(1_080_000m, SpentThisMonth());
        Assert.Null(_wallet.Get(paid)!.CategoryId);
    }

    [Fact]
    public void A_cards_spending_counts_when_made_and_paying_it_off_is_not_spending_again()
    {
        var checks = new CheckBook(new MemorySynced<WalletCheck>(), _wallet, _credits);
        var id = _credits.Add(new WalletCredit
        {
            Kind = CreditKind.Card, Name = "Thẻ VIB", Lender = "VIB", CardDigits = "4321", Limit = 20_000_000,
            StatementDay = 25, DueDay = 10, OpeningOwed = 2_000_000,
        });
        _time.Now = _time.Now.AddHours(1);
        _wallet.AddManual(-500_000, "SHOPEE", _time.Now, WalletCategories.Shopping, bank: "VIB", account: "4111xxxx4321");
        Assert.Equal(2_500_000m, _credits.Card(_credits.Get(id)!, Ict).Owed);
        Assert.Equal(500_000m, SpentThisMonth());
        // The card holds debt, not money: the stock-take leaves it out.
        Assert.DoesNotContain(checks.Accounts(), a => a.Bank == "VIB");

        var payoff = _wallet.AddManual(-1_000_000, "TT THE VIB", _time.Now, null, bank: "Techcombank", account: "1903");
        _credits.Pay(id, payoff);
        var card = _credits.Card(_credits.Get(id)!, Ict);
        Assert.Equal(1_500_000m, card.Owed);
        Assert.Equal(500_000m, SpentThisMonth());
        // Added after the last statement (25/11): what was owed then is due on 10/12, less what was paid since.
        Assert.Equal((new DateOnly(2026, 11, 25), 2_000_000m, 1_000_000m, new DateOnly(2026, 12, 10)), (card.StatementDate, card.Statement, card.StillDue, card.DueDate));
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private async Task<JsonElement> Call(Dictionary<string, Helm.Core.Mcp.McpTool> tools, string name, string args) =>
        JsonSerializer.SerializeToElement(await tools[name].Run(Json(args), CancellationToken.None));

    [Fact]
    public async Task Agents_open_a_session_file_money_paid_back_by_guess_and_close_it()
    {
        var tools = new SplitCreditMcpTools(_credits, _splits, _wallet).Tools.ToDictionary(t => t.Name);
        var bill = _wallet.AddManual(-2_000_000, "Nhậu", _time.Now.AddHours(-3), null);
        var start = await Call(tools, "wallet_split_start", $$"""{"transaction":"{{bill}}","people":["Nam","Hà=800k"],"name":"Nhậu 2/12"}""");
        // Hà has her own part; Nam and the user share the rest evenly.
        Assert.Equal(600_000m, start.GetProperty("mine").GetDecimal());

        var nam = _wallet.AddManual(600_000, "NGUYEN VAN NAM ck", _time.Now, null);
        var repay = await Call(tools, "wallet_split_repay", $$"""{"transaction":"{{nam}}"}""");
        Assert.Equal(("Nam", 800_000m), (repay.GetProperty("person").GetString(), repay.GetProperty("waiting").GetDecimal()));

        var list = await Call(tools, "wallet_splits", "{}");
        Assert.Equal(1_400_000m, list[0].GetProperty("spent_if_closed").GetDecimal());

        var close = await Call(tools, "wallet_split_close", """{"session":"nhau"}""");
        Assert.Equal(1_400_000m, close.GetProperty("spent").GetDecimal());
        await tools["wallet_split_close"].Undo!(close, CancellationToken.None);
        Assert.True(_splits.Get(start.GetProperty("id").GetString()!)!.IsOpen);
    }

    [Fact]
    public async Task Agents_add_a_flat_loan_see_its_real_rate_and_pay_an_instalment()
    {
        var tools = new SplitCreditMcpTools(_credits, _splits, _wallet).Tools.ToDictionary(t => t.Name);
        var added = await Call(tools, "wallet_credit_add",
            """{"kind":"loan","name":"iPhone trả góp","lender":"FE Credit","principal":"12tr","annual_rate":"18","months":12,"method":"flat","first_due":"2026-12-10"}""");
        Assert.InRange(added.GetProperty("real_yearly_rate").GetDouble(), 31, 34);
        var paid = _wallet.AddManual(-1_180_000, "FE CREDIT", _time.Now, null);
        var pay = await Call(tools, "wallet_credit_pay", $$"""{"transaction":"{{paid}}","credit":"iphone"}""");
        Assert.Equal((1, 180_000m, 11_000_000m), (pay.GetProperty("period").GetInt32(), pay.GetProperty("interest").GetDecimal(), pay.GetProperty("owed").GetDecimal()));
        await tools["wallet_credit_pay"].Undo!(pay, CancellationToken.None);
        Assert.Null(_credits.ForTransaction(paid));

        var list = await Call(tools, "wallet_credits", """{"schedule":true}""");
        Assert.Equal(12, list[0].GetProperty("schedule").GetArrayLength());
    }

    [Fact]
    public void A_pay_later_bills_purchases_whole_or_in_instalments_and_only_the_fees_are_spent_again()
    {
        // 2/12 noon UTC; the bill is made on the 25th, due on the 10th.
        var spl = _credits.Add(new WalletCredit
        {
            Kind = CreditKind.PayLater, Name = "SPayLater", Lender = "Shopee", Keyword = "SPL", Limit = 10_000_000,
            StatementDay = 25, DueDay = 10, FeeRate = 2.95m,
        });
        Assert.Equal("spl", _credits.Get(spl)!.Keyword);
        var quick = _credits.FromQuickText("tai nghe spl6")!.Value;
        Assert.Equal(("tai nghe", 6), (quick.Description, quick.Periods));
        Assert.Equal(("áo khoác", 1), (_credits.FromQuickText("áo khoác spl")!.Value.Description, _credits.FromQuickText("áo khoác spl")!.Value.Periods));
        Assert.Equal(3, _credits.FromQuickText("áo spl 3")!.Value.Periods);
        Assert.Null(_credits.FromQuickText("splash mountain"));

        var coat = _credits.Buy(spl, 350_000, "áo khoác", WalletCategories.Shopping, _time.Now);
        var phones = _credits.Buy(spl, 2_000_000, "tai nghe", WalletCategories.Shopping, _time.Now, periods: 4);
        // Spending when bought, all of it; nothing left any account (the stock-take does not count the pay-later).
        Assert.Equal(2_350_000m, SpentThisMonth());
        Assert.DoesNotContain(new CheckBook(new MemorySynced<WalletCheck>(), _wallet, _credits).Accounts(), a => a.Bank == "SPayLater");

        var now = _credits.Card(_credits.Get(spl)!, spl, Ict);
        Assert.Equal(2_350_000m, now.Owed);
        // The coat whole and the first quarter of the headphones with its fee, on the bill of 25/12.
        Assert.Equal(new DateOnly(2026, 12, 25), now.NextStatementDate);
        Assert.Equal(350_000m + 500_000m + 59_000m, now.NextBill);
        Assert.Equal(2, now.NextLines.Count);
        Assert.Single(now.Plans);

        // 26/12: the bill is out, due 10/1; paying it counts only the fee as spending.
        _time.Now = new DateTimeOffset(2026, 12, 26, 3, 0, 0, TimeSpan.Zero);
        var bill = _credits.Card(_credits.Get(spl)!, spl, Ict);
        Assert.Equal((909_000m, 909_000m, new DateOnly(2027, 1, 10)), (bill.Statement, bill.StillDue, bill.DueDate!.Value));
        var pay = _wallet.AddManual(-909_000, "SHOPEE SPAYLATER", _time.Now, null, bank: "Techcombank", account: "1903");
        var payment = _credits.Pay(spl, pay);
        Assert.Equal(59_000m, payment.Interest);
        Assert.Equal(-59_000m, _wallet.Get(pay)!.Counts);
        var after = _credits.Card(_credits.Get(spl)!, spl, Ict);
        Assert.Equal((0m, 1_500_000m), (after.StillDue, after.Owed));
        Assert.Equal(500_000m + 59_000m, after.NextBill);
        Assert.Equal(phones, after.Plans.Single().Plan.TransactionId);
    }

    [Fact]
    public void A_card_purchase_turned_into_instalments_leaves_the_bill_and_comes_back_in_parts()
    {
        var card = _credits.Add(new WalletCredit
        {
            Kind = CreditKind.Card, Name = "Thẻ VIB", Lender = "VIB", CardDigits = "4321", StatementDay = 25, DueDay = 10,
        });
        _time.Now = _time.Now.AddHours(1);
        var laptop = _wallet.AddManual(-12_000_000, "LAPTOP", _time.Now, WalletCategories.Shopping, bank: "VIB", account: "4111xxxx4321");
        Assert.Equal(12_000_000m, _credits.Card(_credits.Get(card)!, card, Ict).NextBill);
        var plan = _credits.Instalments(card, laptop, 6);
        Assert.Equal(0m, plan.FeeRate);
        Assert.Equal(2_000_000m, _credits.Card(_credits.Get(card)!, card, Ict).NextBill);
        Assert.Equal(12_000_000m, SpentThisMonth());
        Assert.True(_credits.CancelInstalments(laptop));
        Assert.Equal(12_000_000m, _credits.Card(_credits.Get(card)!, card, Ict).NextBill);
    }

    [Fact]
    public async Task Agents_save_a_pay_later_purchase_in_instalments_and_can_undo_it()
    {
        var tools = new SplitCreditMcpTools(_credits, _splits, _wallet).Tools.ToDictionary(t => t.Name);
        await Call(tools, "wallet_credit_add", """{"kind":"paylater","name":"SPayLater","lender":"Shopee","statement_day":25,"due_day":10}""");
        var buy = await Call(tools, "wallet_paylater_buy", """{"amount":"3tr","description":"tai nghe","periods":3}""");
        Assert.Equal(1_000_000m + 88_500m, buy.GetProperty("per_instalment").GetDecimal());
        Assert.Equal(3_000_000m, SpentThisMonth());
        await tools["wallet_paylater_buy"].Undo!(buy, CancellationToken.None);
        Assert.Equal(0m, SpentThisMonth());
    }

    [Fact]
    public void A_months_mandatory_payments_are_its_bills_instalments_and_card_bills()
    {
        var bills = new BillBook(new MemorySynced<WalletBill>(), _wallet, _time);
        bills.Add("Tiền nhà", 6_000_000, 5, null);
        bills.Add("Tiền điện", null, 15, null);
        _credits.Add(new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "Vay", Principal = 12_000_000, AnnualRate = 12, Months = 12, Method = LoanMethod.EqualPrincipal,
            FirstDue = new DateOnly(2027, 1, 8),
        });
        var spl = _credits.Add(new WalletCredit { Kind = CreditKind.PayLater, Name = "SPayLater", Keyword = "spl", StatementDay = 25, DueDay = 10 });
        _credits.Buy(spl, 500_000, "áo", null, _time.Now);

        var next = MandatorySpending.For(new DateOnly(2027, 1, 1), bills, _credits, Ict);
        // Rent, the loan's first instalment, the pay-later bill of 25/12 due 10/1; electricity not known yet.
        Assert.Equal(6_000_000m + 1_120_000m + 500_000m, next.Total);
        Assert.Equal(1, next.Unknown);
        Assert.Equal(["Tiền nhà", "Vay · kỳ 1", "SPayLater · hoá đơn 25/12 (tới giờ)", "Tiền điện"], next.Items.Select(i => i.Title));
    }
}
