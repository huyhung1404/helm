using Avalonia.Controls;
using Avalonia.Threading;
using Helm.Core.Settings;
using Helm.Modules.Wallet;
using Helm.Modules.Wallet.Ui;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Gallery;

/// <summary>Which Wallet a Gallery entry shows.</summary>
internal enum WalletStage
{
    /// <summary>Tổng quan of a busy month: the month in charts, transactions waiting for a category, funds, bills, goals.</summary>
    Money,
    /// <summary>The Giao dịch tab.</summary>
    Transactions,
    /// <summary>The Kiểm kê tab, half counted: the bank account is short, cash matches.</summary>
    Checks,
    /// <summary>The floating add's sheet.</summary>
    QuickAdd,
    /// <summary>The sheet with every transaction waiting for a category.</summary>
    ToCategorize,
    /// <summary>The add form, opened from the quick add's options with what was typed.</summary>
    Add,
    /// <summary>A bank transaction's details (its category one tap away, the bank's notification).</summary>
    Details,
    /// <summary>A transaction's money into the debt book.</summary>
    DebtForm,
    /// <summary>A fund that went over.</summary>
    Fund,
    /// <summary>A new fund.</summary>
    FundForm,
    /// <summary>The Debts tab.</summary>
    Debts,
    /// <summary>A person in the debt book.</summary>
    Person,
    /// <summary>A new debt.</summary>
    AddDebt,
    /// <summary>The Goals tab.</summary>
    Goals,
    /// <summary>A savings goal, setting money aside.</summary>
    Goal,
    /// <summary>The Insights tab.</summary>
    Insights,
    /// <summary>The settings sheet (the gear), on a PC.</summary>
    Settings,
    /// <summary>The phone before notification access is on, and its settings.</summary>
    PhoneSetup,
    /// <summary>The settings sheet on the phone (bank notifications, the widget).</summary>
    PhoneSettings,
    /// <summary>No transaction yet.</summary>
    FirstRun,
    /// <summary>No savings goal yet.</summary>
    GoalsFirstRun,
    /// <summary>The Tín dụng tab: a card, a bank loan, a flat-rate instalment plan.</summary>
    Credits,
    /// <summary>A loan's sheet: its schedule.</summary>
    Credit,
    /// <summary>An open split session's sheet.</summary>
    Split,
    /// <summary>The SPayLater sheet: its bill, its instalment plans.</summary>
    PayLater,
    /// <summary>Sharing a payment with friends (a new session).</summary>
    SplitForm,
}

/// <summary>The real Wallet view over in-memory stores: six months of a Hà Nội office worker's money, in VND.</summary>
internal static class WalletDemo
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Local;

    /// <param name="time">The clock the seed and the stores read (null: the real one); the seed is laid out around its today.</param>
    public static Control Create(FakeModule module, WalletStage stage, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        var transactions = new MemorySynced<WalletTransaction>();
        var store = new WalletStore(transactions, new MemorySynced<WalletCategory>(), new MemorySynced<WalletBudget>(), time);
        var debtBook = new DebtBook(new MemorySynced<WalletDebt>(), store, time);
        var fundBook = new FundBook(new MemorySynced<WalletFund>(), store);
        var billBook = new BillBook(new MemorySynced<WalletBill>(), store, time);
        var checks = new MemorySynced<WalletCheck>();
        var creditBook = new CreditBook(new MemorySynced<WalletCredit>(), store);
        var splitBook = new SplitBook(new MemorySynced<WalletSplit>(), store);
        var checkBook = new CheckBook(checks, store, creditBook);
        var goalBook = new GoalBook(new MemorySynced<WalletGoal>(), store, checks: checkBook);
        var accountBook = new AccountBook(new MemorySynced<WalletAccountLook>());
        var seed = stage is not (WalletStage.FirstRun);
        if (seed) Seed(store, transactions, fundBook, billBook, debtBook, goalBook, goals: stage != WalletStage.GoalsFirstRun);
        if (seed) SeedCheck(store, checks);
        if (seed) SeedCredits(store, creditBook, splitBook);

        var dir = Path.Combine(Path.GetTempPath(), "helm-gallery", Guid.NewGuid().ToString("N"));
        var settings = new SettingsStoreFactory(new HelmPaths(dir));
        var phone = stage is WalletStage.PhoneSetup or WalletStage.PhoneSettings;
        if (phone)
        {
            settings.Get<WalletSettings>(WalletIds.ModuleId).Update(s =>
            {
                s.ListenEnabled = true;
                s.Unread.Add(new UnreadNotification
                {
                    At = store.Now.AddHours(-3),
                    Bank = "Techcombank",
                    Title = "Techcombank",
                    Text = "Quy khach da thanh toan thanh cong 1.250.000 VND cho don hang Shopee 2611XYZ. Cam on quy khach.",
                });
            });
        }
        if (seed && stage == WalletStage.Money)
        {
            // Some cards resized by hand, as a user would: a wide bill, a tall fund, a low goal.
            settings.Get<WalletSettings>(WalletIds.ModuleId).Update(s =>
            {
                if (billBook.All().FirstOrDefault() is { } bill) s.OverviewSizes["bill:" + bill.Id] = "2x1";
                if (fundBook.All().FirstOrDefault() is { } fund) s.OverviewSizes["fund:" + fund.Id] = "1x2";
                if (goalBook.Saving().FirstOrDefault() is { } goal) s.OverviewSizes["goal:" + goal.Id] = "2x1";
            });
        }
        var ui = new AvaloniaUi();
        var dialogs = new YesDialogs();
        var services = new Services
        {
            [typeof(DebtsViewModel)] = new DebtsViewModel(debtBook, ui, dialogs, NullLogger<DebtsViewModel>.Instance),
            [typeof(FundBook)] = fundBook,
            [typeof(BillBook)] = billBook,
            [typeof(GoalBook)] = goalBook,
            [typeof(CheckBook)] = checkBook,
            [typeof(AccountBook)] = accountBook,
            [typeof(CreditBook)] = creditBook,
            [typeof(SplitBook)] = splitBook,
            [typeof(OverviewLayoutBook)] = new OverviewLayoutBook(new MemorySynced<OverviewLayout>()),
        };
        if (phone) services[typeof(IWalletPlatform)] = new PhonePlatform();
        var vm = new WalletViewModel(store, new WalletCapture(store, settings), settings, ui, dialogs, new NoClipboard(), services,
            NullLogger<WalletViewModel>.Instance);
        var view = new WalletView(module, vm, new Host(phone));

        void Later(Action action) => view.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(action, DispatcherPriority.Background);
        switch (stage)
        {
            case WalletStage.Transactions:
                view.ShowTab(WalletTab.Transactions);
                break;
            case WalletStage.Checks:
                view.ShowTab(WalletTab.Checks);
                if (vm.Checks is { } c)
                {
                    // Cash counted and right; the bank account short of a coffee and a parking fee nobody wrote down.
                    foreach (var row in c.Rows)
                    {
                        if (row.Account.IsCash && row.HasExpected) row.ActualText = WalletFormat.Money(Expected(checkBook, row.Account)).Replace(" " + WalletFormat.Currency, "");
                        else if (row.Account.Bank == "Techcombank") row.ActualText = WalletFormat.Money(Expected(checkBook, row.Account) - 155_000).Replace(" " + WalletFormat.Currency, "");
                    }
                }
                break;
            case WalletStage.QuickAdd:
                Later(() =>
                {
                    view.OpenQuickAdd();
                    vm.QuickText = "65k bánh mì";
                });
                break;
            case WalletStage.ToCategorize:
                vm.OpenToCategorizeCommand.Execute(null);
                break;
            case WalletStage.Add:
                vm.QuickText = "65k bánh mì Huỳnh Hoa";
                vm.OpenQuickOptionsCommand.Execute(null);
                break;
            case WalletStage.Details:
                while (vm.TransactionPager.HasMore) vm.TransactionPager.ShowMoreCommand.Execute(null);
                bool Filed(TransactionRow r) => r.HasOriginal && r.IsCategorized && !r.IsDebt;
                // On the first morning of a month nothing is filed yet: the month before.
                if (!vm.Days.SelectMany(d => d.Rows).Any(Filed)) vm.PreviousMonthCommand.Execute(null);
                while (vm.TransactionPager.HasMore) vm.TransactionPager.ShowMoreCommand.Execute(null);
                vm.Days.SelectMany(d => d.Rows).First(Filed).OpenCommand.Execute(null);
                break;
            case WalletStage.DebtForm:
                // Nam's transfer comes at 10:05: before that, whatever waits.
                (vm.ToCategorize.FirstOrDefault(r => r.Title.Contains("NGUYEN VAN NAM", StringComparison.Ordinal)) ?? vm.ToCategorize[0]).OpenDebtFormCommand.Execute(null);
                break;
            case WalletStage.Fund:
                // Early in the month no fund is over yet.
                (vm.Funds!.Rows.FirstOrDefault(r => r.IsOver) ?? vm.Funds.Rows[0]).OpenCommand.Execute(null);
                break;
            case WalletStage.FundForm:
                vm.Funds!.OpenAddCommand.Execute(null);
                vm.Funds.FormName = "Cà phê & đi chơi";
                vm.Funds.FormAmount = "800.000";
                break;
            case WalletStage.Debts:
                view.ShowTab(WalletTab.Debts);
                break;
            case WalletStage.Person:
                view.ShowTab(WalletTab.Debts);
                vm.Debts!.People.First().OpenCommand.Execute(null);
                break;
            case WalletStage.AddDebt:
                view.ShowTab(WalletTab.Debts);
                vm.Debts!.OpenAddCommand.Execute(null);
                break;
            case WalletStage.Goals or WalletStage.GoalsFirstRun:
                view.ShowTab(WalletTab.Goals);
                break;
            case WalletStage.Goal:
                view.ShowTab(WalletTab.Goals);
                vm.Goals!.Rows.First().OpenCommand.Execute(null);
                vm.Goals.PutAmount = "500.000";
                break;
            case WalletStage.Insights:
                view.ShowTab(WalletTab.Insights);
                break;
            case WalletStage.Settings or WalletStage.PhoneSettings:
                Later(() => view.OpenSettings());
                break;
            case WalletStage.Credits:
                view.ShowTab(WalletTab.Credits);
                break;
            case WalletStage.Credit:
                view.ShowTab(WalletTab.Credits);
                Later(() => view.OpenCreditSheet(vm.Credits.First(c => c.IsLoan).Id));
                break;
            case WalletStage.PayLater:
                view.ShowTab(WalletTab.Credits);
                Later(() => view.OpenCreditSheet(vm.Credits.First(c => c.Name == "SPayLater").Id));
                break;
            case WalletStage.Split:
                Later(() => view.OpenCardSheet(vm.OverviewItems.OfType<SplitCard>().First()));
                break;
            case WalletStage.SplitForm:
                Later(() =>
                {
                    vm.ToCategorize.First(r => r.CanSplit && r.Title.Contains("HIGHLANDS", StringComparison.Ordinal)).StartSplitCommand.Execute(null);
                    if (vm.SplitForm is { } form)
                    {
                        form.Name = "Cà phê team";
                        form.NewPerson = "Minh, Lan, Quân";
                        form.AddPersonCommand.Execute(null);
                    }
                });
                break;
        }
        return view;
    }

    private static decimal Expected(CheckBook book, MoneyAccount account) => book.Expect(account).Expected ?? 0;

    /// <summary>
    /// A VIB credit card (spent on it this week), a bank car loan two instalments in, a phone bought on a flat-rate plan,
    /// and last night's dinner paid for four: Nam has paid back, Hà's transfer waits to be filed.
    /// </summary>
    private static void SeedCredits(WalletStore store, CreditBook credits, SplitBook splits)
    {
        var now = store.Now;
        var today = WalletFormat.LocalDay(now, Zone);
        credits.Add(new WalletCredit
        {
            Kind = CreditKind.Card, Name = "Thẻ VIB Cashback", Lender = "VIB", CardDigits = "4321", Limit = 30_000_000,
            StatementDay = 25, DueDay = 10, OpeningOwed = 4_200_000,
        });
        store.AddManual(-1_350_000, "SHOPEE VN", now.AddDays(-2), WalletCategories.Shopping, bank: "VIB", account: "4111xxxx4321");
        var car = credits.Add(new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "Vay mua xe", Lender = "VPBank", Principal = 120_000_000, AnnualRate = 10.5m, Months = 36,
            Method = LoanMethod.Annuity, FirstDue = today.AddMonths(-2).AddDays(3 - today.Day + 1), PaidBefore = 1,
        });
        var instalment = store.AddManual(-3_900_000, "VPBANK THU NO VAY", now.AddDays(-20), null, bank: "Techcombank", account: "19036688991234");
        credits.Pay(car, instalment);
        credits.Add(new WalletCredit
        {
            Kind = CreditKind.Loan, Name = "iPhone trả góp", Lender = "FE Credit", Principal = 24_000_000, AnnualRate = 18, Months = 12,
            Method = LoanMethod.Flat, FirstDue = today.AddMonths(-3).AddDays(15 - today.Day), PaidBefore = 3,
        });

        var spl = credits.Add(new WalletCredit
        {
            Kind = CreditKind.PayLater, Name = "SPayLater", Lender = "Shopee", Keyword = "spl", Limit = 8_000_000,
            StatementDay = 25, DueDay = 10, FeeRate = 2.95m, OpeningOwed = 640_000,
        });
        credits.Buy(spl, 389_000, "Áo khoác gió", WalletCategories.Shopping, now.AddHours(-30));
        credits.Buy(spl, 2_490_000, "Tai nghe chống ồn", WalletCategories.Shopping, now.AddHours(-26), periods: 6);
        credits.Buy(spl, 156_000, "Sữa rửa mặt", WalletCategories.Health, now.AddHours(-5));

        var dinner = store.AddManual(-2_400_000, "Lẩu Phan Trần Duy Hưng", now.AddDays(-1), null, bank: "Techcombank", account: "19036688991234");
        var split = splits.Start(dinner, "Nhậu tối qua", WalletCategories.Food, SplitBook.Evenly(2_400_000, ["Nam", "Hà", "Tú"]));
        var nam = store.AddManual(600_000, "NGUYEN VAN NAM chuyen tien lau", now.AddHours(-10), null, bank: "Techcombank", account: "19036688991234");
        splits.Repay(split, nam, "Nam");
        store.AddManual(600_000, "TRAN THI HA CK", now.AddHours(-2), null, bank: "Techcombank", account: "19036688991234");
        store.AddManual(-276_000, "HIGHLANDS COFFEE", now.AddHours(-1), null, bank: "Techcombank", account: "19036688991234");
    }

    /// <summary>A stock-take six days ago: every account as its bank said then, cash 5.200.000 ₫.</summary>
    private static void SeedCheck(WalletStore store, MemorySynced<WalletCheck> checks)
    {
        var at = store.Now.AddDays(-6);
        var lines = new List<CheckLine> { new() { Actual = 5_200_000 } };
        foreach (var account in store.Transactions().Select(t => t.Value).Where(t => t.Bank.Length > 0 && t.Balance is not null && t.OccurredAt <= at)
                     .GroupBy(t => (t.Bank, t.Account)))
            lines.Add(new CheckLine { Bank = account.Key.Bank, Account = account.Key.Account, Actual = account.OrderBy(t => t.OccurredAt).Last().Balance!.Value });
        checks.Add(new WalletCheck { At = at, Lines = lines });
    }

    private static DateTimeOffset At(DateOnly day, int hour, int minute) =>
        new(day.ToDateTime(new TimeOnly(hour, minute)), Zone.GetUtcOffset(day.ToDateTime(new TimeOnly(hour, minute))));

    private static void Seed(WalletStore store, MemorySynced<WalletTransaction> transactions, FundBook funds, BillBook bills, DebtBook debts, GoalBook goalBook,
        bool goals = true)
    {
        var now = TimeZoneInfo.ConvertTime(store.Now, Zone);
        var today = DateOnly.FromDateTime(now.DateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        var random = new Random(11);
        var coffee = store.AddCategory("Cà phê", CategoryKind.Expense, "DrinkCoffee", 9);
        decimal balance = 3_150_000;

        void Bank(DateOnly day, int hour, int minute, decimal amount, string description, string? category, string bank = "Techcombank", bool auto = false,
            string note = "")
        {
            var at = At(day, hour, minute);
            if (at > now) return;
            balance += amount;
            var account = bank == "ACB" ? "2458 6677" : "1903 6688 991234";
            var sign = amount < 0 ? "-" : "+";
            transactions.Add(new WalletTransaction
            {
                Amount = amount,
                Bank = bank,
                Account = account.Replace(" ", "", StringComparison.Ordinal),
                Balance = balance,
                Description = description,
                OccurredAt = at,
                CategoryId = category,
                AutoCategorized = auto,
                Note = note,
                Source = TransactionSource.Notification,
                Original = bank == "ACB"
                    ? $"ACB: TK {account[..4]}xxxx({at:dd/MM/yy HH:mm}) {sign}{Math.Abs(amount):#,0}VND. GD: {description}. So du: {balance:#,0}VND"
                    : $"TK {account[..4]}xxxx{account[^4..]} So tien GD:{sign}{Math.Abs(amount):#,0} So du:{balance:#,0} {description}",
                CreatedAt = at,
            });
        }

        void Cash(DateOnly day, int hour, int minute, decimal amount, string description, string? category, string note = "")
        {
            var at = At(day, hour, minute);
            if (at > now) return;
            transactions.Add(new WalletTransaction
            {
                Amount = amount,
                Description = description,
                OccurredAt = at,
                CategoryId = category,
                Note = note,
                Source = TransactionSource.Manual,
                CreatedAt = at,
            });
        }

        // Five months before this one: the six-month chart and the comparison have something to show.
        for (var m = 5; m >= 1; m--)
        {
            var first = month.AddMonths(-m);
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            Bank(first.AddDays(4), 9, 12, 21_500_000, "CTY TNHH AN PHAT TRA LUONG", WalletCategories.Salary, "ACB");
            Bank(first, 8, 5, -5_000_000, "CK tien nha thang " + first.Month, WalletCategories.Housing);
            for (var d = 0; d < days; d++)
            {
                var day = first.AddDays(d);
                Bank(day, 7, 40 + random.Next(15), -random.Next(30, 60) * 1000, "THANH TOAN QR PHO THIN", WalletCategories.Food, auto: true);
                if (random.NextDouble() < 0.6) Bank(day, 12, 10, -random.Next(40, 90) * 1000, "GRABFOOD", WalletCategories.Food);
                if (random.NextDouble() < 0.5) Bank(day, 18, 30, -random.Next(25, 80) * 1000, "GRAB*TRIP", WalletCategories.Transport);
                if (random.NextDouble() < 0.12) Bank(day, 20, 15, -random.Next(150, 900) * 1000, "SHOPEEPAY*SHOPEE", WalletCategories.Shopping);
                if (random.NextDouble() < 0.15) Bank(day, 19, 5, -random.Next(180, 450) * 1000, "BACH HOA XANH", WalletCategories.Groceries);
            }
            Bank(first.AddDays(9), 10, 0, -random.Next(900, 1400) * 1000, "EVN HANOI TIEN DIEN", WalletCategories.Bills);
        }

        // This month, day by day.
        Bank(month, 8, 5, -5_000_000, "CK tien nha thang " + month.Month, WalletCategories.Housing, note: "Tiền nhà tháng " + month.Month);
        Bank(month.AddDays(4), 9, 12, 21_500_000, "CTY TNHH AN PHAT TRA LUONG", WalletCategories.Salary, "ACB");
        Bank(month.AddDays(14), 15, 40, 2_000_000, "THUONG DU AN QUY 4", WalletCategories.Bonus, "ACB");
        for (var d = 0; d < today.Day; d++)
        {
            var day = month.AddDays(d);
            Bank(day, 7, 45, -random.Next(35, 55) * 1000, "THANH TOAN QR PHO THIN", WalletCategories.Food, auto: true);
            if (d % 2 == 0) Cash(day, 9, 30, -random.Next(25, 45) * 1000, "Cà phê Cộng", coffee);
            if (random.NextDouble() < 0.55) Bank(day, 12, 15, -random.Next(45, 95) * 1000, "GRABFOOD", WalletCategories.Food);
            if (random.NextDouble() < 0.45) Bank(day, 18, 40, -random.Next(28, 75) * 1000, "GRAB*TRIP", WalletCategories.Transport);
            if (random.NextDouble() < 0.12) Bank(day, 19, 20, -random.Next(180, 420) * 1000, "BACH HOA XANH", WalletCategories.Groceries);
        }
        Bank(month.AddDays(6), 21, 10, -489_000, "SHOPEEPAY*SHOPEE", WalletCategories.Shopping);
        Bank(month.AddDays(11), 20, 5, -790_000, "UNIQLO VINCOM BA TRIEU", WalletCategories.Shopping);
        Bank(month.AddDays(17), 22, 30, -360_000, "CGV VINCOM", WalletCategories.Entertainment);
        Cash(today, 8, 10, -30_000, "Gửi xe", WalletCategories.Transport);

        // Waiting for a category: what the bank said, nothing Helm knows yet.
        Bank(today, 11, 42, -186_000, "QR - CONG TY CP DICH VU DI DONG TRUC TUYEN", null);
        Bank(today, 10, 5, -1_250_000, "CK den NGUYEN VAN NAM", null);
        Bank(today.AddDays(-1), 21, 18, -420_000, "THE DIEN THOAI VIETTEL", null);
        Bank(today.AddDays(-1), 13, 2, -95_000, "PETSHOP MEOMEO", null);
        Bank(today.AddDays(-2), 17, 30, 350_000, "TRAN THI HA chuyen tien", null, "ACB");

        // Funds: eating is low, shopping went over.
        funds.Add("Ăn uống", 5_500_000, true, month, [WalletCategories.Food, WalletCategories.Groceries, coffee], alertPercent: 80);
        funds.Add("Đi lại", 1_200_000, true, month, [WalletCategories.Transport]);
        funds.Add("Nhà & hoá đơn", 7_000_000, true, month, [WalletCategories.Housing, WalletCategories.Bills]);
        funds.Add("Mua sắm & vui chơi", 1_400_000, true, month, [WalletCategories.Shopping, WalletCategories.Entertainment], carryOver: true);
        store.SetMonthlyBudget(15_000_000);

        // Bills: rent and internet paid, electricity paid (it varies), English late, Netflix coming.
        // Paid only once their day has come: early in the month a payment ahead of today would stand first in the list.
        void Pay(string bill, decimal? amount, DateTimeOffset at)
        {
            if (at <= now) bills.Pay(bill, amount, at);
        }
        var internet = bills.Add("Internet Viettel", 220_000, 5, WalletCategories.Bills);
        Pay(internet, null, At(month.AddDays(4), 20, 0));
        var power = bills.Add("Tiền điện", null, 10, WalletCategories.Bills);
        Pay(power, 1_184_000, At(month.AddDays(9), 19, 30));
        // Due three days ago and not paid: late (it started two months ago).
        var english = bills.Add("Học phí tiếng Anh", 1_800_000, Math.Max(1, today.Day - 3), WalletCategories.Education);
        bills.Restore(english, bills.Get(english)! with { StartMonth = month.AddMonths(-2), PaidMonths = [month.AddMonths(-2), month.AddMonths(-1)] });
        bills.Add("Netflix", 260_000, Math.Min(28, today.Day + 2), WalletCategories.Entertainment);

        // The debt book.
        debts.Add("Nam", 500_000, DebtEntryKind.OwesMe, "Tiền vé xem bóng đá", At(today.AddDays(3), 18, 0));
        debts.Add("Linh", 1_200_000, DebtEntryKind.IOwe, "Mượn mua quà sinh nhật mẹ", At(today.AddDays(-2), 18, 0));
        debts.Add("Tuấn", 2_000_000, DebtEntryKind.OwesMe, "Cho mượn sửa xe", At(today.AddDays(12), 18, 0));
        debts.Add("Tuấn", 500_000, DebtEntryKind.Repayment, "Trả trước một phần");
        debts.Add("Hà", 300_000, DebtEntryKind.OwesMe, "Ăn lẩu");
        debts.Add("Hà", 300_000, DebtEntryKind.Repayment);

        if (!goals) return;
        var pc = goalBook.Add("Mini PC Beelink", 12_990_000, today.AddMonths(3), 5_000_000, Zone);
        goalBook.Put(pc, 1_500_000, Zone);
        goalBook.Put(pc, 1_300_000, Zone);
        var trip = goalBook.Add("Vé máy bay Đà Lạt", 3_200_000, today.AddDays(20), 2_000_000, Zone);
        goalBook.Put(trip, 1_200_000, Zone);
        goalBook.Add("Tai nghe Sony WH-1000XM5", 6_490_000, null, 1_200_000, Zone);
        var keyboard = goalBook.Add("Bàn phím cơ", 1_890_000, null, 1_890_000, Zone);
        goalBook.Buy(keyboard, 1_850_000, WalletCategories.Shopping, Zone);
    }

    /// <summary>The services the view model looks up (its optional parts).</summary>
    private sealed class Services : Dictionary<Type, object>, IServiceProvider
    {
        public object? GetService(Type serviceType) => TryGetValue(serviceType, out var service) ? service : null;
    }

    /// <summary>A phone that has not been given notification access yet.</summary>
    private sealed class PhonePlatform : IWalletPlatform
    {
        public bool HasNotificationAccess => false;

        public void OpenNotificationAccess() { }

        public bool MayRestrictNotificationAccess => true;

        public void OpenAppDetails() { }

        public bool CanPinWidget => true;

        public void PinWidget(WalletWidgetKind kind = WalletWidgetKind.Wallet, string? item = null) { }
    }

    private sealed class Host(bool phone) : IWalletPageHost
    {
        public void Opened() { }

        public void ExportCsv(string csv) { }

        public string ExportText => phone ? "Share CSV" : "Export…";

        public string QuickCaptureHint => phone
            ? "In Quick Capture (Share → Save to Helm, or the Quick Settings tile), type /s 50k coffee for money out or /s +2tr bonus for money in."
            : "In Quick Capture (Win+Alt+N), type /s 50k coffee for money out or /s +2tr bonus for money in.";
    }
}
