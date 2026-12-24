using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using Helm.Core.Ui;
using Helm.Gallery;
using Helm.Modules.Wallet;
using Helm.Modules.Wallet.Ui;

namespace Helm.Ui.Tests;

/// <summary>The shared Wallet page (Helm.Modules.Wallet.UI) with its real view models over the Gallery's in-memory stores.</summary>
public sealed class WalletViewTests
{
    private const string OverviewLine = "Việc cần để ý, việc quan trọng trước. Kéo thẻ để đổi chỗ, kéo góc dưới phải để đổi kích thước.";
    private readonly FakeModule _module = new("wallet", "Wallet");

    /// <summary>
    /// Closes the sheets an earlier test left open. Done here, not in a Dispose: the headless runner sets up a fresh
    /// application to dispose a test class, and that set-up sometimes fails on the render loop's thread (CI, 14/12).
    /// </summary>
    public WalletViewTests()
    {
        while (Sheet.CloseTopmost()) { }
    }

    /// <summary>The demo is laid out around its today: a fixed one, so a test reads the same on any day of the month.</summary>
    private const string MidMonth = "2026-11-20 15:00";

    private static (Window Window, WalletView View, WalletViewModel Vm) Show(FakeModule module, WalletStage stage = WalletStage.Money, double width = 1200,
        string now = MidMonth)
    {
        var view = (WalletView)WalletDemo.Create(module, stage, new FixedTime(now));
        var window = new Window { Content = view, Width = width, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        return (window, view, (WalletViewModel)view.DataContext!);
    }

    /// <summary>What is on screen, the page and the sheets over it.</summary>
    private static List<TextBlock> Shown(Window window, string text) =>
        window.GetVisualDescendants().Concat(OverlayLayer.GetOverlayLayer(window)?.GetVisualDescendants() ?? [])
            .OfType<TextBlock>().Where(t => t.Text == text && t.IsEffectivelyVisible).Distinct().ToList();

    private static void Run()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static CardWall Wall(Window window) => window.GetVisualDescendants().OfType<CardWall>().Single();

    /// <summary>The wall's box of a card.</summary>
    private static Control Box(Window window, OverviewCard card) => Wall(window).Children.Single(c => ReferenceEquals(c.DataContext, card));

    /// <summary>The Gallery reads the real clock: a page of it must open early in the day and early in the month too.</summary>
    [AvaloniaTheory]
    [InlineData("2026-12-01 00:05")]
    [InlineData("2026-12-03 07:00")]
    [InlineData("2026-12-24 09:50")]
    [InlineData("2026-12-31 23:55")]
    public void Every_demo_page_opens_at_any_time(string now)
    {
        foreach (var stage in Enum.GetValues<WalletStage>())
        {
            var failed = Record.Exception(() =>
            {
                var (window, _, _) = Show(_module, stage, now: now);
                for (var i = 0; i < 5 && Sheet.CloseTopmost(); i++) { }
                window.Close();
            });
            Assert.True(failed is null, $"{stage}: {failed}");
        }
    }

    [AvaloniaFact]
    public void The_overview_shows_the_money_there_is_now_with_each_account()
    {
        var (window, _, vm) = Show(_module);
        var card = vm.OverviewItems.OfType<MoneyCard>().Single();
        Assert.Single(Shown(window, "TIỀN HIỆN CÓ"));
        Assert.Single(Shown(window, card.AmountText));
        Assert.NotEmpty(card.Lines);
        // A tap opens the stock-take.
        Wall(window).Children.Single(c => ReferenceEquals(c.DataContext, card)).GetVisualDescendants().OfType<Button>().First()
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Run();
        Assert.Contains(Shown(window, "Kiểm kê"), t => t.Classes.Contains("display"));
    }

    [AvaloniaFact]
    public void Money_in_that_pays_a_session_back_is_filed_in_one_tap_and_closing_counts_what_was_not_paid()
    {
        var (window, view, vm) = Show(_module);
        var spentBefore = vm.SpentAmount;
        var ha = vm.ToCategorize.Single(r => r.Title == "TRAN THI HA CK");
        Assert.Equal("Hà · Nhậu tối qua", ha.RepayGuessText);
        ha.ApplyRepayGuessCommand.Execute(null);
        Run();
        Assert.DoesNotContain(vm.ToCategorize, r => r.Title == "TRAN THI HA CK");
        var split = vm.OpenSplits.Single();
        Assert.StartsWith("2/3", split.StatusText);

        view.OpenCardSheet(vm.OverviewItems.OfType<SplitCard>().Single());
        Run();
        Assert.Single(Shown(window, "Đóng phiên"));
        vm.CloseSplit(split.Id);
        Run();
        // Tú never paid: the user treats them; 2.4M paid, 1.2M back.
        Assert.Equal(spentBefore + 1_200_000, vm.SpentAmount);
        Assert.Empty(vm.OpenSplits);
        window.Close();
    }

    [AvaloniaFact]
    public void The_credits_tab_lists_each_card_and_loan_with_what_is_owed()
    {
        var (window, view, vm) = Show(_module);
        view.ShowTab(WalletTab.Credits);
        Run();
        Assert.Equal(4, vm.Credits.Count);
        Assert.Single(Shown(window, "Thẻ VIB Cashback"));
        Assert.Contains(vm.Credits, c => c.HasWarning && c.Name == "iPhone trả góp");
        view.OpenCreditSheet(vm.Credits.First(c => c.IsLoan).Id);
        Run();
        Assert.Single(Shown(window, "Lịch trả"));
        window.Close();
    }

    [AvaloniaFact]
    public void A_loan_is_added_from_its_form_with_its_first_instalment_shown_while_typed()
    {
        var (window, view, vm) = Show(_module);
        view.OpenCreditSheet(null);
        Run();
        var form = vm.CreditForm!;
        Assert.Single(Shown(window, "Khoản tín dụng mới"));
        form.KindIndex = 1;
        form.Name = "Vay tiêu dùng";
        form.Lender = "TPBank";
        form.PrincipalText = "50.000.000";
        form.RateText = "12";
        form.MonthsText = "12";
        Run();
        Assert.StartsWith("Kỳ đầu", form.PreviewText);
        form.SaveCommand.Execute(null);
        Run();
        Assert.Contains(vm.Credits, c => c.Name == "Vay tiêu dùng" && c.IsLoan);
        Assert.Null(vm.CreditForm);
        window.Close();
    }

    [AvaloniaFact]
    public void A_quick_add_ending_in_spl_is_a_pay_later_purchase_in_instalments()
    {
        var (window, _, vm) = Show(_module);
        var spl = vm.Credits.Single(c => c.Name == "SPayLater");
        var before = spl.OwedText;
        vm.QuickText = "1tr2 giày chạy spl3";
        Assert.Contains("SPayLater trả góp 3 kỳ", vm.QuickHint);
        vm.QuickAddCommand.Execute(null);
        Run();
        Assert.NotEqual(before, spl.OwedText);
        Assert.Contains(spl.Plans, p => p.Title == "giày chạy");
        window.Close();
    }

    private sealed class InlineUi : Helm.Core.Services.IUiDispatcher
    {
        public bool CheckAccess() => true;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class OneService(object service) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType.IsInstanceOfType(service) ? service : null;
    }

    [AvaloniaFact]
    public async Task Agents_read_and_rearrange_the_overview_and_can_undo_it()
    {
        var (window, _, vm) = Show(_module);
        var tools = new OverviewMcpTools(new OneService(vm), new InlineUi()).Tools.ToDictionary(t => t.Name);
        static System.Text.Json.JsonElement Json(string text) => System.Text.Json.JsonDocument.Parse(text).RootElement.Clone();
        async Task<System.Text.Json.JsonElement> Call(string name, string args) =>
            System.Text.Json.JsonSerializer.SerializeToElement(await tools[name].Run(Json(args), CancellationToken.None));

        var list = await Call("wallet_overview", "{}");
        Assert.Contains(list.EnumerateArray(), c => c.GetProperty("title").GetString() == "Chi bắt buộc");
        // The sizes the demo gave this device before the layout synced came along.
        Assert.Contains(list.EnumerateArray(), c => c.GetProperty("key").GetString()!.StartsWith("goal:", StringComparison.Ordinal) && c.GetProperty("size").GetString() == "2x1");

        var moved = await Call("wallet_overview_move", """{"card":"chi bat buoc","position":"1"}""");
        Run();
        Assert.Equal("mandatory", vm.OverviewItems[0].Key);
        await tools["wallet_overview_move"].Undo!(moved, CancellationToken.None);
        Run();
        Assert.NotEqual("mandatory", vm.OverviewItems[0].Key);

        var resized = await Call("wallet_overview_resize", """{"card":"Tiền hiện có","columns":4,"rows":2}""");
        Assert.Equal((4, 2), vm.CardSize(vm.FindCard("money")!));
        await tools["wallet_overview_resize"].Undo!(resized, CancellationToken.None);
        Assert.Equal((2, 1), vm.CardSize(vm.FindCard("money")!));

        await Call("wallet_overview_suggested", "{}");
        Run();
        Assert.Equal(OverviewOrdering.Suggested(vm.OverviewItems), vm.OverviewItems.Where(c => c.CanMove).Select(c => c.Key));
        window.Close();
    }

    [AvaloniaFact]
    public void The_goal_widget_opens_its_goal_without_a_crash()
    {
        // A tap on the Goal widget: the page is made, then asked for one goal (WalletContentPage.OpenOfferedGoal).
        var view = (WalletView)WalletDemo.Create(_module, WalletStage.Money, new FixedTime(MidMonth));
        var vm = (WalletViewModel)view.DataContext!;
        var id = vm.Goals!.Rows.First(r => r.IsSaving).Id;
        vm.ShowGoal(id);
        var window = new Window { Content = view, Width = 420, Height = 900 };
        window.Show();
        Run();
        Assert.True(vm.IsGoalsView);
        Assert.Equal(WalletTab.Goals, view.Tab);
        Assert.Equal(WalletPopup.Goal, vm.Popup);

        // And once the page is up (the widget tapped while Helm is open).
        vm.ClosePopupCommand.Execute(null);
        view.ShowTab(WalletTab.Overview);
        Run();
        vm.ShowGoal(id);
        Run();
        Assert.Equal(WalletTab.Goals, view.Tab);
        Assert.Equal(WalletPopup.Goal, vm.Popup);
        window.Close();
    }

    [AvaloniaFact]
    public void Each_tab_replaces_the_whole_page_under_the_tabs()
    {
        var (window, view, vm) = Show(_module);
        Assert.Single(Shown(window, OverviewLine));

        view.ShowTab(WalletTab.Debts);
        Run();
        Assert.True(vm.IsDebtsView);
        Assert.Single(Shown(window, "Còn nợ"));
        Assert.Empty(Shown(window, OverviewLine));

        view.ShowTab(WalletTab.Goals);
        Run();
        Assert.True(vm.IsGoalsView);
        Assert.Single(Shown(window, "Số dư có thể tiêu"));

        view.ShowTab(WalletTab.Insights);
        Run();
        Assert.True(vm.IsMoneyView);
        Assert.Single(Shown(window, "Chi theo danh mục"));

        view.ShowTab(WalletTab.Checks);
        Run();
        Assert.Contains(Shown(window, "Kiểm kê"), t => t.Classes.Contains("display"));

        // Tapping a tab does the same.
        window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "OverviewTab").IsChecked = true;
        Run();
        Assert.Equal(WalletTab.Overview, view.Tab);
        Assert.Single(Shown(window, OverviewLine));
        window.Close();
    }

    [AvaloniaFact]
    public void The_overview_has_one_card_per_bill_goal_and_fund_and_the_add_card_last()
    {
        var (window, _, vm) = Show(_module);
        var items = vm.OverviewItems;
        Assert.Equal(vm.Bills!.Rows.Count, items.OfType<BillCard>().Count());
        Assert.Equal(vm.Goals!.Rows.Count, items.OfType<GoalCard>().Count());
        Assert.Equal(vm.Funds!.Rows.Count, items.OfType<FundCard>().Count());
        Assert.IsType<AddCard>(items[^1]);
        // Every card is on the wall, in the same order.
        Assert.Equal(items, Wall(window).Children.Select(c => (OverviewCard)c.DataContext!));
        window.Close();
    }

    [AvaloniaFact]
    public void New_cards_go_where_they_matter_and_the_dragged_order_is_kept()
    {
        var (window, _, vm) = Show(_module);
        // The suggestion: a late bill before what waits for a category, before this month's spending.
        vm.SortOverviewBySuggestion();
        Run();
        var keys = vm.OverviewItems.Select(c => c.Key).ToList();
        Assert.True(keys.IndexOf("totag") < keys.IndexOf("spent"));
        var late = vm.OverviewItems.OfType<BillCard>().FirstOrDefault(b => b.Bill.IsLate);
        if (late is not null) Assert.True(keys.IndexOf(late.Key) < keys.IndexOf("spent"));

        // The user moves this month's spending to the front: it stays there after a refresh.
        vm.MoveOverviewCard("spent", 0);
        vm.Refresh();
        Run();
        Assert.Equal("spent", vm.OverviewItems[0].Key);
        Assert.Equal("spent", ((OverviewCard)Wall(window).Children[0].DataContext!).Key);
        window.Close();
    }

    [AvaloniaFact]
    public void A_card_has_a_size_of_its_own_the_user_can_change_and_its_layout_follows_it()
    {
        var (window, _, vm) = Show(_module);
        var spent = vm.OverviewItems.OfType<SpentCard>().Single();
        var bill = vm.OverviewItems.OfType<BillCard>().First(b => vm.CardSize(b) == (1, 1));
        Assert.Equal((2, 2), vm.CardSize(spent));
        Assert.Equal((1, 2), vm.CardSize(vm.OverviewItems.OfType<GoalCard>().First(g => vm.CardSize(g).Rows == 2)));

        var box = Box(window, bill);
        Assert.DoesNotContain("w2", box.Classes);
        vm.ResizeCard(bill, 2, 1);
        vm.Refresh();
        Run();
        Assert.Equal((2, 1), vm.CardSize(bill));
        box = Box(window, bill);
        Assert.Equal(2, CardWall.GetColumnSpan(box));
        Assert.Contains("w2", box.Classes);
        Assert.DoesNotContain("h2", box.Classes);

        // Back to its own size: nothing is kept for it.
        vm.ResizeCard(bill, 1, 1);
        Assert.Equal((1, 1), vm.CardSize(bill));
        window.Close();
    }

    [AvaloniaFact]
    public void A_bill_card_shows_its_state_whole_at_the_top_right_on_every_size()
    {
        var (window, _, vm) = Show(_module);
        var bill = vm.OverviewItems.OfType<BillCard>().First();
        foreach (var (cols, rows) in new[] { (1, 1), (2, 1), (1, 2) })
        {
            vm.ResizeCard(bill, cols, rows);
            vm.Refresh();
            Run();
            var box = Box(window, bill);
            var state = box.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("state") && b.IsEffectivelyVisible);
            var text = state.GetVisualDescendants().OfType<TextBlock>().Single();
            var at = ((Avalonia.Visual)state).TranslatePoint(new Avalonia.Point(state.Bounds.Width, 0), box)!.Value;
            Assert.True(box.Bounds.Width - at.X < 30, $"{cols}x{rows}: pinned right ({at.X} of {box.Bounds.Width})");
            Assert.True(at.Y < 30, $"{cols}x{rows}: pinned at the top ({at.Y})");
            Assert.True(text.DesiredSize.Width <= state.Bounds.Width, $"{cols}x{rows}: '{text.Text}' is whole");
        }
        window.Close();
    }

    [AvaloniaFact]
    public void The_floating_add_opens_a_quick_sheet_that_closes_once_saved()
    {
        var (window, view, vm) = Show(_module);
        var sheet = view.OpenQuickAdd();
        Run();
        Assert.NotNull(sheet);
        Assert.Single(Shown(window, "THÊM NHANH"));
        Assert.NotEmpty(vm.QuickPicks);

        var count = vm.Days.Sum(d => d.Rows.Count);
        vm.QuickText = "45k bánh mì";
        Assert.Contains("45,000", vm.QuickHint.Replace('.', ','));
        vm.QuickAddCommand.Execute(null);
        Run();
        Assert.Equal("", vm.QuickText);
        Assert.False(sheet!.IsOpen);
        Assert.StartsWith("Đã thêm", vm.Toast);
        while (vm.TransactionPager.HasMore) vm.TransactionPager.ShowMoreCommand.Execute(null);
        Assert.Contains(vm.Days.SelectMany(d => d.Rows), r => r.Title == "bánh mì");
        Assert.True(vm.Days.Sum(d => d.Rows.Count) >= count);
        window.Close();
    }

    [AvaloniaFact]
    public void The_quick_sheet_files_money_in_on_the_day_picked()
    {
        var (window, view, vm) = Show(_module);
        view.OpenQuickAdd();
        Run();
        vm.QuickIsIncome = true;
        vm.QuickDayCommand.Execute("1");
        vm.QuickText = "2tr thưởng";
        Assert.StartsWith("Thu", vm.QuickHint);
        vm.QuickAddCommand.Execute(null);
        Run();
        Assert.Contains("2,000,000", vm.Toast!.Replace('.', ','));
        while (vm.TransactionPager.HasMore) vm.TransactionPager.ShowMoreCommand.Execute(null);
        var row = vm.Days.SelectMany(d => d.Rows).First(r => r.Title == "thưởng");
        Assert.True(row.IsIncome);
        window.Close();
    }

    [AvaloniaFact]
    public void A_transaction_opened_from_the_list_to_categorize_goes_back_to_it()
    {
        var (window, view, vm) = Show(_module);
        vm.OpenToCategorizeCommand.Execute(null);
        Run();
        var sheet = view.Popup;
        Assert.NotNull(sheet);

        vm.ToCategorize.First(r => r.HasOriginal).OpenCommand.Execute(null);
        Run();
        Assert.Equal(WalletPopup.Details, vm.Popup);
        Assert.Same(sheet, view.Popup);
        Assert.Single(Shown(window, "Thông báo của ngân hàng"));

        // Back (a tap outside, Escape) goes one step back, then closes the sheet.
        Assert.True(Sheet.CloseTopmost());
        Run();
        Assert.Equal(WalletPopup.ToCategorize, vm.Popup);
        Assert.Same(sheet, view.Popup);
        Assert.True(Sheet.CloseTopmost());
        Run();
        Assert.Equal(WalletPopup.None, vm.Popup);
        Assert.Null(view.Popup);
        window.Close();
    }

    [AvaloniaFact]
    public void The_sheet_shows_the_part_of_the_pop_up_and_nothing_else()
    {
        var (window, view, _) = Show(_module, WalletStage.Fund);
        Assert.NotNull(view.Popup);
        var popup = OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<WalletPopupView>().Single();
        Assert.True(popup.Bounds.Height > 200, $"The sheet is drawn ({popup.Bounds})");
        Assert.Single(Shown(window, "Đã chi từ fund tháng này"));
        Assert.Empty(Shown(window, "Thêm giao dịch"));
        window.Close();
    }

    [AvaloniaFact]
    public void The_transactions_tab_lists_the_month_and_filters_it()
    {
        var (window, view, vm) = Show(_module, WalletStage.Transactions);
        Assert.Equal(WalletTab.Transactions, view.Tab);
        Assert.True(vm.HasDays);
        window.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "FilterIncome").IsChecked = true;
        Run();
        Assert.Equal(2, vm.FilterIndex);
        Assert.All(vm.Days.SelectMany(d => d.Rows), r => Assert.True(r.IsIncome));
        window.Close();
    }

    [AvaloniaFact]
    public void The_stock_take_compares_what_is_counted_and_writes_the_rest_down()
    {
        var (window, _, vm) = Show(_module, WalletStage.Checks);
        var checks = vm.Checks!;
        var cash = checks.Rows.Single(r => r.Account.IsCash);
        var bank = checks.Rows.Single(r => r.Account.Bank == "Techcombank");
        Assert.True(cash.IsMatched);
        Assert.True(bank.IsShort);
        Assert.Contains("155,000", bank.DiffText.Replace('.', ','));
        // The money set aside in goals is said to be counted, not taken off.
        Assert.True(checks.HasGoalsHeld);
        // Every transaction waiting for a category is listed here too.
        var list = window.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "ToTagList");
        Assert.Equal(vm.ToCategorize.Count, list.ItemCount);

        var waiting = vm.ToCategorize.Count;
        bank.WriteRestCommand.Execute(null);
        Run();
        Assert.True(bank.IsMatched);
        Assert.Equal(waiting + 1, vm.ToCategorize.Count);

        checks.SaveCommand.Execute(null);
        Run();
        Assert.True(checks.HasHistory);
        Assert.All(checks.Rows, r => Assert.False(r.HasActual));
        window.Close();
    }

    [AvaloniaFact]
    public void A_bill_card_opens_its_sheet_and_paid_marks_this_month()
    {
        var (window, _, vm) = Show(_module);
        var card = vm.OverviewItems.OfType<BillCard>().First(b => b.Bill.CanPay && !b.Bill.Varies);
        var hit = Box(window, card).GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("cardhit"));
        hit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Run();
        Assert.Single(Shown(window, "Đã trả tháng này"));
        var pay = OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PayButton");
        pay.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Run();
        Assert.True(card.Bill.IsPaid);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(MidMonth)]
    [InlineData("2026-12-01 10:00")]
    [InlineData("2026-12-02 07:00")]
    public void Deleting_asks_in_a_glass_sheet_over_the_details(string now)
    {
        var (window, view, vm) = Show(_module, WalletStage.Details, now: now);
        Assert.NotNull(view.Popup);
        vm.Selected!.DeleteCommand.Execute(null);
        Run();
        Assert.Contains(OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.EndsWith('?') == true);
        window.Close();
    }

    [AvaloniaFact]
    public void The_gear_opens_the_settings_sheet_whose_switch_turns_the_tool_off()
    {
        var (window, view, _) = Show(_module);
        Assert.NotNull(view.OpenSettings());
        Run();
        Assert.Single(Shown(window, "Wallet đang bật"));
        // The PC reads nothing itself: it says where that happens.
        Assert.Single(Shown(window, "Thông báo ngân hàng được đọc trên điện thoại"));
        var toggle = OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "EnableSwitch");
        toggle.IsChecked = false;
        Run();

        Assert.False(_module.IsEnabled);
        Assert.Single(Shown(window, "Wallet đang tắt"));
        Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Fab").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void A_phone_without_notification_access_is_asked_for_it_first()
    {
        var (window, _, vm) = Show(_module, WalletStage.PhoneSetup, width: 390);
        Assert.True(vm.NeedsAccess);
        Assert.Single(Shown(window, "Bật quyền đọc thông báo"));
        window.Close();
    }

    [AvaloniaFact]
    public void On_a_phone_a_card_can_become_a_home_screen_widget()
    {
        var (window, _, vm) = Show(_module, WalletStage.PhoneSetup, width: 390);
        Assert.Contains("narrow", ((WalletView)window.Content!).Classes);
        Assert.Equal(WalletWidgetKind.Wallet, vm.WidgetFor(vm.OverviewItems.OfType<SpentCard>().Single()));
        Assert.Equal(WalletWidgetKind.Goal, vm.WidgetFor(vm.OverviewItems.OfType<GoalCard>().First(g => g.Goal.IsSaving)));
        Assert.Equal(WalletWidgetKind.Bills, vm.WidgetFor(vm.OverviewItems.OfType<BillCard>().First()));
        Assert.Null(vm.WidgetFor(vm.OverviewItems.OfType<AddCard>().Single()));
        window.Close();

        // A PC has no home-screen widgets.
        var (pc, _, pcVm) = Show(new FakeModule("wallet", "Wallet"));
        Assert.Null(pcVm.WidgetFor(pcVm.OverviewItems.OfType<SpentCard>().Single()));
        pc.Close();
    }

    [AvaloniaFact]
    public void First_run_shows_the_way_in_instead_of_empty_numbers()
    {
        var (window, _, vm) = Show(_module, WalletStage.FirstRun);
        Assert.True(vm.IsFirstRun);
        Assert.Single(Shown(window, "Biết tiền của Anh đi đâu"));
        Assert.False(Wall(window).IsVisible);
        window.Close();
    }

    /// <summary>A clock stopped at a local time ("2026-12-01 10:00") of this machine's zone, the demo's zone.</summary>
    private sealed class FixedTime(string local) : TimeProvider
    {
        private readonly DateTimeOffset _at = Local(DateTime.Parse(local, global::System.Globalization.CultureInfo.InvariantCulture));

        private static DateTimeOffset Local(DateTime at) => new(at, TimeZoneInfo.Local.GetUtcOffset(at));

        public override DateTimeOffset GetUtcNow() => _at.ToUniversalTime();
    }
}
