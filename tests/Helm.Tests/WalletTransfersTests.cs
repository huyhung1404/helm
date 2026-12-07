using Helm.Modules.Wallet;

namespace Helm.Tests;

/// <summary>
/// Transfers between the user's own accounts (B7): the money that leaves one account arrives in the other, it is never
/// counted as income or spending, and a bank that notifies late (or never) does not make money appear.
/// </summary>
public sealed class WalletTransfersTests
{
    private static readonly TimeZoneInfo Ict = TimeZoneInfo.CreateCustomTimeZone("ICT", TimeSpan.FromHours(7), "ICT", "ICT");
    private static readonly MoneyAccount Tcb = new("Techcombank", "19036688991234");
    private static readonly MoneyAccount Acb = new("ACB", "24681357");

    /// <summary>The two fees of the morning: the only spending.</summary>
    private const decimal Fees = 20_000m;

    private readonly ManualTime _time = new(new DateTimeOffset(2026, 12, 7, 2, 0, 0, TimeSpan.Zero));
    private readonly WalletStore _wallet;
    private readonly CheckBook _book;

    public WalletTransfersTests()
    {
        _wallet = new WalletStore(new MemorySynced<WalletTransaction>(), new MemorySynced<WalletCategory>(), new MemorySynced<WalletBudget>(), _time);
        _book = new CheckBook(new MemorySynced<WalletCheck>(), _wallet);
        // Both banks gave a balance this morning: 20tr at ACB, 5tr at Techcombank.
        Notified(Acb, -10_000, 20_000_000, _time.Now.AddHours(-2), "phi");
        Notified(Tcb, -10_000, 5_000_000, _time.Now.AddHours(-2), "phi");
        _time.Now = _time.Now.AddHours(1);
    }

    private CaptureOutcome Capture(MoneyAccount account, decimal amount, decimal? balance, DateTimeOffset at, string description, bool auto = true) =>
        _wallet.AddCaptured(new ParsedTransaction(account.Bank, account.Account, amount, balance, description, at, description), auto);

    private string Notified(MoneyAccount account, decimal amount, decimal? balance, DateTimeOffset at, string description = "bank") =>
        Capture(account, amount, balance, at, description).Id;

    private decimal Spent() => WalletStats.Month(_wallet.Transactions(), _wallet.Categories(includeHidden: true), new DateOnly(2026, 12, 1), _time.Now, Ict).Spent;

    private decimal Earned() => WalletStats.Month(_wallet.Transactions(), _wallet.Categories(includeHidden: true), new DateOnly(2026, 12, 1), _time.Now, Ict).Income;

    private WalletTransaction? PendingIn(MoneyAccount account) =>
        _wallet.Transactions().Select(t => t.Value).FirstOrDefault(t => t.Pending && account.Holds(t));

    [Fact]
    public void Techcombank_notifies_the_15tr_and_ACB_is_late_then_it_comes()
    {
        Assert.Equal(25_000_000m, _book.Money(Ict));
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        // Not known yet as a transfer: it is money in until the user (or ACB's notification) says otherwise.
        Assert.Equal(40_000_000m, _book.Money(Ict));

        // The user files it as a transfer: ACB's side is written as pending, nothing appeared from nowhere.
        _wallet.SetCategory(tcb, WalletCategories.Transfer);
        var pending = PendingIn(Acb);
        Assert.NotNull(pending);
        Assert.Equal(-15_000_000m, pending!.Amount);
        Assert.Equal(25_000_000m, _book.Money(Ict));
        Assert.Equal(5_000_000m, _book.Expect(Acb).Expected);
        Assert.Equal(0m, Earned());
        Assert.Equal(Fees, Spent());

        // ACB notifies two hours later: its notification takes the pending side's place.
        _time.Now = _time.Now.AddHours(2);
        var acb = Notified(Acb, -15_000_000, 5_000_000, _time.Now, "CK sang TCB");
        Assert.Null(PendingIn(Acb));
        Assert.Equal(WalletCategories.Transfer, _wallet.Get(acb)!.CategoryId);
        Assert.Equal(acb, _wallet.Get(tcb)!.Pair);
        Assert.Equal(tcb, _wallet.Get(acb)!.Pair);
        Assert.Equal(25_000_000m, _book.Money(Ict));
        Assert.Equal(Fees, Spent());
    }

    [Fact]
    public void ACB_never_notifies_and_its_next_balance_already_holds_the_transfer()
    {
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        _wallet.SetCategory(tcb, WalletCategories.Transfer);
        Assert.Equal(25_000_000m, _book.Money(Ict));

        // The next day ACB notifies something else; its balance shows the 15tr gone already.
        _time.Now = _time.Now.AddDays(1);
        Notified(Acb, -200_000, 4_800_000, _time.Now, "GRAB");
        Assert.Equal(4_800_000m, _book.Expect(Acb).Expected);
        Assert.Equal(24_800_000m, _book.Money(Ict));
    }

    [Fact]
    public void Once_filed_the_next_transfer_like_it_is_known_at_once()
    {
        var first = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        _wallet.SetCategory(first, WalletCategories.Transfer);
        _time.Now = _time.Now.AddDays(4);
        Notified(Acb, -1_000_000, 4_000_000, _time.Now.AddHours(-1), "phi");

        // The same words again: Helm files it as a transfer by itself and writes ACB's side.
        var second = Capture(Tcb, 3_000_000, 23_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        Assert.Equal(WalletCategories.Transfer, second.Transaction.CategoryId);
        Assert.NotNull(second.Transaction.Pair);
        Assert.True(_wallet.Get(second.Transaction.Pair!)!.Pending);
        Assert.Equal(1_000_000m, _book.Expect(Acb).Expected);
        Assert.Equal(24_000_000m, _book.Money(Ict));
    }

    [Fact]
    public void Both_banks_notify_an_unfiled_large_amount_and_it_is_taken_for_a_transfer()
    {
        var acb = Notified(Acb, -15_000_000, 5_000_000, _time.Now, "CK");
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now.AddMinutes(30), "chuyen tien");
        Assert.Equal(tcb, _wallet.Get(acb)!.Pair);
        Assert.Equal(WalletCategories.Transfer, _wallet.Get(tcb)!.CategoryId);
        Assert.True(_wallet.Get(tcb)!.AutoCategorized);
        Assert.Equal(Fees, Spent());
        Assert.Equal(0m, Earned());
        Assert.Equal(25_000_000m, _book.Money(Ict));

        // A small amount the other way is not: 50k in and 50k out happen by chance.
        var coffee = Notified(Acb, -50_000, 4_950_000, _time.Now.AddHours(1), "HIGHLANDS");
        var gift = Notified(Tcb, 50_000, 20_050_000, _time.Now.AddHours(1), "Nam gui");
        Assert.Null(_wallet.Get(coffee)!.Pair);
        Assert.Null(_wallet.Get(gift)!.CategoryId);
    }

    [Fact]
    public void Filing_a_transfer_as_something_else_drops_the_pending_side()
    {
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        _wallet.SetCategory(tcb, WalletCategories.Transfer);
        Assert.NotNull(PendingIn(Acb));
        _wallet.SetCategory(tcb, null);
        Assert.Null(PendingIn(Acb));
        Assert.Null(_wallet.Get(tcb)!.Pair);

        // And deleting the side the bank notified takes Helm's side with it.
        _wallet.SetCategory(tcb, WalletCategories.Transfer);
        Assert.NotNull(PendingIn(Acb));
        _wallet.Delete(tcb);
        Assert.Null(PendingIn(Acb));
    }

    [Fact]
    public void Typing_a_transfer_uses_the_sides_already_there()
    {
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        Assert.Equal(1, _wallet.AddTransfer(Acb, Tcb, 15_000_000, _time.Now, ""));
        var acb = _wallet.Get(tcb)!.Pair!;
        Assert.Equal(-15_000_000m, _wallet.Get(acb)!.Amount);
        Assert.False(_wallet.Get(acb)!.Pending);
        Assert.Equal(25_000_000m, _book.Money(Ict));
        // ACB's notification afterwards is the same money: it takes the typed side's place, nothing counts twice.
        var notified = Notified(Acb, -15_000_000, 5_000_000, _time.Now.AddHours(1), "CK sang TCB");
        Assert.Null(_wallet.Get(acb));
        Assert.Equal(tcb, _wallet.Get(notified)!.Pair);
        Assert.Equal(25_000_000m, _book.Money(Ict));
        Assert.Equal(Fees, Spent());
    }

    [Fact]
    public void A_masked_account_number_is_the_same_account()
    {
        var tcb = Notified(Tcb, 15_000_000, 20_000_000, _time.Now, "NGUYEN HUY HUNG chuyen tien");
        _wallet.SetCategory(tcb, WalletCategories.Transfer);
        // ACB's notification masks the number another way.
        Notified(new MoneyAccount("ACB", "xxxx1357"), -15_000_000, 5_000_000, _time.Now.AddHours(1), "CK");
        Assert.Null(PendingIn(Acb));
    }
}
