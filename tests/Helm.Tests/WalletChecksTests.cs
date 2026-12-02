using Helm.Modules.Wallet;

namespace Helm.Tests;

/// <summary>
/// The stock-take (Kiểm kê): what each account should hold, what the user counts, the difference written down; and the
/// overview's ordering and the Bills widget, which are pure.
/// </summary>
public sealed class WalletChecksTests
{
    private readonly ManualTime _time = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly WalletStore _wallet;
    private readonly MemorySynced<WalletCheck> _checks = new();
    private readonly CheckBook _book;
    private static readonly MoneyAccount Tcb = new("Techcombank", "19036688991234");

    public WalletChecksTests()
    {
        _wallet = new WalletStore(new MemorySynced<WalletTransaction>(), new MemorySynced<WalletCategory>(), new MemorySynced<WalletBudget>(), _time);
        _book = new CheckBook(_checks, _wallet);
    }

    private void Bank(decimal amount, decimal balance, DateTimeOffset at) =>
        _wallet.AddManual(amount, "bank", at, null, bank: Tcb.Bank, account: Tcb.Account);

    [Fact]
    public void An_account_never_counted_and_without_a_balance_has_no_expectation_yet()
    {
        var cash = _book.Expect(MoneyAccount.Cash);
        Assert.Null(cash.Expected);
        Assert.Contains(MoneyAccount.Cash, _book.Accounts());
    }

    [Fact]
    public void The_expectation_is_the_last_count_plus_every_transaction_of_the_account_since()
    {
        _time.Now = _time.Now.AddDays(-5);
        _book.Save([(MoneyAccount.Cash, 1_000_000m), (Tcb, 5_000_000m)]);
        _time.Now = _time.Now.AddDays(5);
        _wallet.AddManual(-45_000, "cà phê", _time.Now.AddDays(-1), null);
        Bank(-200_000, 0, _time.Now.AddDays(-2));
        // Before the count: not counted again.
        _wallet.AddManual(-99_000, "old", _time.Now.AddDays(-10), null);

        Assert.Equal(955_000m, _book.Expect(MoneyAccount.Cash).Expected);
        Assert.Equal(4_800_000m, _book.Expect(Tcb).Expected);
        Assert.Equal(1, _book.Expect(Tcb).Moves);
        Assert.Contains(Tcb, _book.Accounts());
    }

    [Fact]
    public void A_difference_is_written_down_in_the_row_and_saving_makes_the_new_starting_point()
    {
        _time.Now = _time.Now.AddDays(-3);
        _book.Save([(MoneyAccount.Cash, 500_000m)]);
        _time.Now = _time.Now.AddDays(3);
        var toasts = new List<string>();
        var vm = new ChecksViewModel(_book, new InlineUi(), toasts.Add);
        var cash = vm.Rows.Single(r => r.Account.IsCash);

        cash.ActualText = "380k";
        Assert.True(cash.IsShort);
        Assert.Contains("120,000", cash.DiffText.Replace('.', ','));
        Assert.True(cash.HasGap);

        // One coffee typed in the row, the rest in one tap.
        cash.MoveText = "45k cà phê";
        cash.AddMoveCommand.Execute(null);
        Assert.Equal("", cash.MoveText);
        Assert.Contains("75,000", cash.DiffText.Replace('.', ','));
        cash.WriteRestCommand.Execute(null);
        Assert.True(cash.IsMatched);
        Assert.True(vm.AllMatched);
        // The rest waits for a category.
        Assert.Contains(_wallet.Uncategorized(), t => t.Value.Description == CheckBook.GapDescription && t.Value.Amount == -75_000);

        vm.SaveCommand.Execute(null);
        Assert.Equal(380_000m, _book.Latest()!.Lines.Single(l => l.Bank == "").Actual);
        Assert.Equal(380_000m, _book.Expect(MoneyAccount.Cash).Expected);
        Assert.Equal("", cash.ActualText);
        Assert.True(vm.HasHistory);
    }

    [Fact]
    public void A_late_bank_notification_after_a_count_is_not_a_difference_by_itself()
    {
        _time.Now = _time.Now.AddDays(-1);
        _book.Save([(Tcb, 2_000_000m)]);
        _time.Now = _time.Now.AddDays(1);
        // The payment happened before the count but its notification came after: it is before the count, not after.
        Bank(-150_000, 0, _time.Now.AddDays(-2));
        Assert.Equal(2_000_000m, _book.Expect(Tcb).Expected);
    }

    private static readonly TimeZoneInfo Ict = TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");

    [Fact]
    public void After_a_count_the_money_there_is_now_is_what_was_counted_wherever_it_shows()
    {
        // Months of transactions Helm only half knows: money in minus money out says 3.5M.
        _wallet.AddManual(10_000_000, "lương", _time.Now.AddDays(-40), null);
        _wallet.AddManual(-6_500_000, "chi", _time.Now.AddDays(-20), null);
        Assert.Equal(3_500_000m, _book.Money(Ict));

        // The user counts 8.8M in all.
        _book.Save([(MoneyAccount.Cash, 800_000m), (Tcb, 8_000_000m)]);
        Assert.Equal(8_800_000m, _book.Money(Ict));
        Assert.Equal(8_800_000m, WalletWidgetModel.Build(_wallet, WalletWidgetPeriod.Today, WalletWidgetChart.Categories, _time.Now, Ict, _book.Money(Ict)).Balance);
        var goals = new GoalBook(new MemorySynced<WalletGoal>(), _wallet, checks: _book);
        Assert.Equal(8_800_000m, goals.Available(Ict));
        // The stock-take expects the same, account by account.
        Assert.Equal(8_800_000m, _book.Accounts().Sum(a => _book.Expect(a).Expected ?? 0));
        Assert.Equal([8_000_000m, 800_000m], _book.Holdings().Select(h => h.Amount));

        // Later spending moves it, in its account.
        _time.Now = _time.Now.AddHours(2);
        _wallet.AddManual(-45_000, "cà phê", _time.Now, null);
        Bank(-1_000_000, 0, _time.Now);
        Assert.Equal(7_755_000m, _book.Money(Ict));
    }

    [Fact]
    public void An_account_never_counted_adds_its_transactions_to_the_money_counted_elsewhere()
    {
        _book.Save([(MoneyAccount.Cash, 1_000_000m)]);
        _time.Now = _time.Now.AddHours(1);
        Bank(2_000_000, 0, _time.Now);
        Assert.Equal(3_000_000m, _book.Money(Ict));
    }

    [Theory]
    [InlineData("Techcombank", "", "T")]
    [InlineData("MB Bank", "", "MB")]
    [InlineData("VCB", "0011", "VCB")]
    [InlineData("", "", "₫")]
    public void An_account_without_a_picture_shows_its_initials(string bank, string account, string initials) =>
        Assert.Equal(initials, AccountFace.InitialsOf(new MoneyAccount(bank, account)));

    [Fact]
    public void An_accounts_picture_is_one_record_per_account_on_every_device()
    {
        Assert.Equal(AccountBook.IdOf(new MoneyAccount("TCB", "1")), AccountBook.IdOf(new MoneyAccount("TCB", "1")));
        Assert.NotEqual(AccountBook.IdOf(new MoneyAccount("TCB", "1")), AccountBook.IdOf(new MoneyAccount("TCB", "2")));
        Assert.True(Helm.Core.Sync.SyncIds.IsValidId(AccountBook.IdOf(new MoneyAccount(new string('x', 40), new string('9', 40)))));
    }

    [Fact]
    public void A_new_card_goes_before_the_first_card_that_matters_less_and_the_users_order_stays()
    {
        var a = new AddCard();
        var cards = new List<OverviewCard> { Card("y", 50), Card("x", 70), Card("new", 60), a };
        // The user put y before x (though x matters more): that order stays; new goes before the first that matters
        // less (y); the add card is last.
        var (ordered, save) = OverviewOrdering.Arrange(cards, ["y", "x"]);
        Assert.Equal(["new", "y", "x", "add"], ordered.Select(c => c.Key));
        Assert.Equal(["new", "y", "x"], save!);

        var (again, nothing) = OverviewOrdering.Arrange(cards, save!);
        Assert.Equal(ordered.Select(c => c.Key), again.Select(c => c.Key));
        Assert.Null(nothing);
        Assert.Equal(["x", "new", "y"], OverviewOrdering.Suggested(cards));
    }

    [Fact]
    public void A_late_bill_matters_more_than_one_due_later_and_a_paid_one_least()
    {
        var today = new DateOnly(2026, 12, 10);
        var month = new DateOnly(2026, 12, 1);
        var late = new WalletBill { Name = "a", DueDay = 5, StartMonth = month };
        var soon = new WalletBill { Name = "b", DueDay = 12, StartMonth = month };
        var later = new WalletBill { Name = "c", DueDay = 28, StartMonth = month };
        var paid = later with { PaidMonths = [month] };
        Assert.True(OverviewOrdering.ForBill(late, false, today) > OverviewOrdering.ForBill(soon, false, today));
        Assert.True(OverviewOrdering.ForBill(soon, false, today) > OverviewOrdering.ForBill(later, false, today));
        Assert.True(OverviewOrdering.ForBill(later, false, today) > OverviewOrdering.ForBill(paid, true, today));

        Assert.Equal("Trễ 5 ngày", BillStatus.Of(late, today).StateText);
        Assert.Equal("Còn 2 ngày", BillStatus.Of(soon, today).StateText);
        Assert.Equal("Đã trả", BillStatus.Of(paid, today).StateText);
    }

    [Fact]
    public void The_bills_widget_shows_its_own_bill_or_the_month_late_ones_first()
    {
        var bills = new BillBook(new MemorySynced<WalletBill>(), _wallet, _time);
        var rent = bills.Add("Tiền nhà", 5_000_000, 28);
        var net = bills.Add("Internet", 220_000, 3);
        bills.Pay(net, null, month: new DateOnly(2026, 12, 1));

        var one = BillWidgetModel.Build(bills, rent, _time.Now, TimeZoneInfo.Utc);
        Assert.True(one.IsSingle);
        Assert.Equal("Tiền nhà", one.Rows.Single().Name);

        var all = BillWidgetModel.Build(bills, null, _time.Now, TimeZoneInfo.Utc);
        Assert.False(all.IsSingle);
        Assert.Equal(["Tiền nhà", "Internet"], all.Rows.Select(r => r.Name));
        Assert.Equal("Đã trả 1/2", all.Summary);

        // A bill deleted since: the widget falls back to the month.
        Assert.False(BillWidgetModel.Build(bills, "gone", _time.Now, TimeZoneInfo.Utc).IsSingle);
    }

    private static OverviewCard Card(string key, double score) => new TestCard(key) { Score = score };

    private sealed class TestCard(string key) : OverviewCard(key);
}
