using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Helm.Core.Modules;
using Helm.Core.Ui;

namespace Helm.Modules.Wallet.Ui;

/// <summary>The tabs of the Wallet page.</summary>
public enum WalletTab
{
    /// <summary>Tổng quan: the cards (this month, to categorize, funds, bills, goals).</summary>
    Overview,
    /// <summary>Giao dịch: the month's transactions.</summary>
    Transactions,
    /// <summary>Kiểm kê: the stock-take.</summary>
    Checks,
    Debts,
    Goals,
    Insights,
    /// <summary>Tín dụng: credit cards and loans.</summary>
    Credits,
}

/// <summary>
/// Wallet itself, the same view on Windows, Android, macOS and iOS: a glass page with today's line, the tabs (Money,
/// Debts, Goals, Insights) and the gear. Each tab is its own view (<see cref="OverviewView"/>, <see cref="TransactionsView"/>, <see cref="ChecksView"/>, <see cref="DebtsView"/>,
/// <see cref="GoalsView"/>, <see cref="InsightsView"/>). Every pop-up of the view model is one sheet whose content
/// follows it (<see cref="WalletPopupView"/>): a tap outside, Escape or Back goes one step back, as Cancel does. The
/// settings are a sheet behind the gear (<see cref="WalletSettingsView"/>). While the tool is off the page stays
/// visible but read only.
/// </summary>
public partial class WalletView : UserControl
{
    private const double Narrow = 720;
    private readonly IModule? _module;
    private readonly WalletViewModel? _viewModel;
    private readonly IWalletPageHost? _host;
    private readonly OverviewView? _overview;
    private readonly TransactionsView? _transactions;
    private readonly ChecksView? _checks;
    private readonly DebtsView? _debts;
    private readonly GoalsView? _goals;
    private readonly InsightsView? _insights;
    private readonly CreditsView? _credits;
    private SheetHandle? _popup;
    private SheetHandle? _settings;
    private SheetHandle? _quick;
    private WalletTab _tab = WalletTab.Overview;
    private bool _syncingTabs;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public WalletView() => InitializeComponent();

    public WalletView(IModule module, WalletViewModel viewModel, IWalletPageHost host)
    {
        _module = module;
        _viewModel = viewModel;
        _host = host;
        DataContext = viewModel;
        // Deleting asks in the same glass sheet on every platform.
        var dialogs = new GlassDialogs(() => this);
        viewModel.UseDialogs(dialogs);
        InitializeComponent();
        _overview = new OverviewView(viewModel, ShowTab, OpenCard) { PinZone = PinZone };
        _overview.Carried += OnCarried;
        _transactions = new TransactionsView(viewModel);
        if (viewModel.Checks is { } checks) _checks = new ChecksView(checks, viewModel);
        if (viewModel.Debts is { } debts) _debts = new DebtsView(debts);
        if (viewModel.Goals is { } goals) _goals = new GoalsView(goals);
        _insights = new InsightsView(viewModel);
        if (viewModel.HasCredits) _credits = new CreditsView(viewModel, OpenCredit);
        viewModel.TransactionAction += OnTransactionAction;
        TabHost.Content = _overview;
    }

    /// <summary>The tab shown.</summary>
    public WalletTab Tab => _tab;

    /// <summary>The sheet over the page (a transaction, a form, a fund…), while it is open.</summary>
    public SheetHandle? Popup => _popup;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        Classes.Set("narrow", narrow);
        Page.Margin = narrow ? new Thickness(16, 18, 16, 100) : new Thickness(40, 28, 40, 110);
        Fab.Margin = narrow ? new Thickness(0, 0, 18, 22) : new Thickness(0, 0, 40, 28);
        Toast.Margin = narrow ? new Thickness(16, 0, 90, 30) : new Thickness(16, 0, 110, 34);
        MenuRow.IsVisible = _host?.OpenMenu is not null;
        // Tabs and gear beside today's line on a wide page, on their own line under it on a phone, on the left (as on every page).
        Grid.SetColumn(Tabs, narrow ? 0 : 1);
        Grid.SetRow(Tabs, narrow ? 1 : 0);
        Grid.SetColumnSpan(Tabs, narrow ? 2 : 1);
        Tabs.Margin = narrow ? new Thickness(0, 12, 0, 0) : default;
        Tabs.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
    }

    /// <summary>Each tab replaces the whole page under the tabs, from its title down, and scrolls to the top.</summary>
    private void Tab_Changed(object? sender, RoutedEventArgs e)
    {
        if (_syncingTabs || sender is not RadioButton { IsChecked: true } button) return;
        ShowTab(ReferenceEquals(button, DebtsTab) ? WalletTab.Debts
            : ReferenceEquals(button, GoalsTab) ? WalletTab.Goals
            : ReferenceEquals(button, InsightsTab) ? WalletTab.Insights
            : ReferenceEquals(button, TransactionsTab) ? WalletTab.Transactions
            : ReferenceEquals(button, ChecksTab) ? WalletTab.Checks
            : ReferenceEquals(button, CreditsTab) ? WalletTab.Credits
            : WalletTab.Overview);
    }

    /// <summary>Opens a tab (as tapping it does).</summary>
    public void ShowTab(WalletTab tab)
    {
        if (_viewModel is null) return;
        if (tab == WalletTab.Debts && _debts is null || tab == WalletTab.Goals && _goals is null || tab == WalletTab.Checks && _checks is null
            || tab == WalletTab.Credits && _credits is null) tab = WalletTab.Overview;
        switch (tab)
        {
            case WalletTab.Debts:
                _viewModel.ShowDebtsCommand.Execute(null);
                break;
            case WalletTab.Goals:
                _viewModel.ShowGoalsCommand.Execute(null);
                break;
            default:
                _viewModel.ShowMoneyCommand.Execute(null);
                break;
        }
        Show(tab);
    }

    private void Show(WalletTab tab)
    {
        var changed = tab != _tab;
        _tab = tab;
        _syncingTabs = true;
        (tab switch
        {
            WalletTab.Debts => DebtsTab,
            WalletTab.Goals => GoalsTab,
            WalletTab.Insights => InsightsTab,
            WalletTab.Transactions => TransactionsTab,
            WalletTab.Checks => ChecksTab,
            WalletTab.Credits => CreditsTab,
            _ => OverviewTab,
        }).IsChecked = true;
        _syncingTabs = false;
        Control? view = tab switch
        {
            WalletTab.Debts => _debts,
            WalletTab.Goals => _goals,
            WalletTab.Insights => _insights,
            WalletTab.Transactions => _transactions,
            WalletTab.Checks => _checks,
            WalletTab.Credits => _credits,
            _ => _overview,
        };
        if (!ReferenceEquals(TabHost.Content, view))
        {
            TabHost.Content = view;
            if (view is not null) Motion.Enter(view);
        }
        if (changed) Scroller.Offset = default;
    }

    /// <summary>The floating +: the quick sheet. Its + turns into an × while the sheet is open.</summary>
    private void Fab_Click(object? sender, RoutedEventArgs e) => OpenQuickAdd();

    /// <summary>Opens the floating add's sheet (as tapping the + does).</summary>
    public SheetHandle? OpenQuickAdd()
    {
        if (_viewModel is null || _module?.IsEnabled == false) return null;
        if (_quick is { IsOpen: true }) return _quick;
        SheetHandle? sheet = null;
        var body = new QuickAddSheet(_viewModel, () => sheet?.Close());
        sheet = Sheet.Show(this, body, 460);
        if (sheet is null) return null;
        _quick = sheet;
        TurnFab(45);
        sheet.Closed += () =>
        {
            if (ReferenceEquals(_quick, sheet)) _quick = null;
            TurnFab(0);
        };
        return sheet;
    }

    private SheetHandle? _cardSheet;

    /// <summary>A bill's card opens its sheet; the add card asks what to add.</summary>
    private void OpenCard(OverviewCard card)
    {
        if (_viewModel is null || _cardSheet is { IsOpen: true }) return;
        SheetHandle? sheet = null;
        void Close() => sheet?.Close();
        Control? body = card switch
        {
            BillCard b when _viewModel.Bills is { } bills => new BillSheet(bills, b.Bill, Close),
            CreditItemCard c => new CreditSheet(_viewModel, c.Credit.Id, Close),
            SplitCard s => new SplitSheet(_viewModel, s.Split, Close),
            MandatoryCard m => new MandatorySheet(m, Close),
            AddCard => new AddCardSheet(_viewModel.Bills is not null, _viewModel.Funds is not null, _viewModel.Goals is not null, Add, Close, _viewModel.HasCredits),
            _ => null,
        };
        if (body is null) return;
        sheet = Sheet.Show(this, body, 460);
        _cardSheet = sheet;

        void Add(string what)
        {
            sheet?.Close();
            switch (what)
            {
                case "bill" when _viewModel.Bills is { } bills:
                    SheetHandle? billSheet = null;
                    billSheet = Sheet.Show(this, new BillSheet(bills, null, () => billSheet?.Close()), 460);
                    _cardSheet = billSheet;
                    break;
                case "fund":
                    _viewModel.Funds?.OpenAddCommand.Execute(null);
                    break;
                case "goal":
                    _viewModel.Goals?.OpenAddCommand.Execute(null);
                    break;
                case "credit":
                    OpenCredit(null);
                    break;
            }
        }
    }

    /// <summary>Opens a credit's sheet (as tapping it does).</summary>
    public void OpenCreditSheet(string? id) => OpenCredit(id);

    /// <summary>Opens an overview card's sheet (as tapping it does).</summary>
    public void OpenCardSheet(OverviewCard card) => OpenCard(card);

    /// <summary>A credit's sheet (null: a new one).</summary>
    private void OpenCredit(string? id)
    {
        if (_viewModel is null || _cardSheet is { IsOpen: true }) return;
        SheetHandle? sheet = null;
        sheet = Sheet.Show(this, new CreditSheet(_viewModel, id, () => sheet?.Close()), 480);
        _cardSheet = sheet;
    }

    /// <summary>
    /// What a transaction's sheet asks for: share it with friends, file money that came in as paid back, pay a credit,
    /// or open the session or credit it belongs to. The transaction's sheet makes way for it.
    /// </summary>
    private void OnTransactionAction(TransactionRow row, string action)
    {
        if (_viewModel is not { } vm) return;
        vm.ClosePopupCommand.Execute(null);
        SheetHandle? sheet = null;
        void Close() => sheet?.Close();
        Control? body = null;
        switch (action)
        {
            case "split" when vm.BeginSplit(row) is { } form:
                body = new SplitFormSheet(form, Close);
                void OnFormChanged(object? s, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName != nameof(WalletViewModel.SplitForm) || vm.SplitForm is not null) return;
                    vm.PropertyChanged -= OnFormChanged;
                    Close();
                }
                vm.PropertyChanged += OnFormChanged;
                break;
            case "repay":
                body = new PickSheet("TIỀN TRẢ LẠI", $"{row.AmountText} là ai trả?", "Chọn phiên và người trả. Khoản này không tính là thu nhập.",
                    [.. vm.RepayChoices(row).Select(c => new PickSheet.Choice(c.Title, c.Detail, null, c.Guessed, () =>
                    {
                        if (vm.Repay(row, c)) Close();
                    }))], Close);
                break;
            case "credit":
                body = new PickSheet("TRẢ NỢ TÍN DỤNG", $"{row.AmountText} trả cho khoản nào?", "Thẻ: không tính là chi lần nữa. Trả góp: chỉ phần lãi tính là chi.",
                    [.. vm.CreditChoices(row).Select((c, i) => new PickSheet.Choice(c.Title, c.Detail, c.Face, i == 0, () =>
                    {
                        if (vm.PayCredit(row, c)) Close();
                    }))], Close);
                break;
            case "instalments":
                body = new PickSheet("CHUYỂN TRẢ GÓP", $"{row.AmountText} chia mấy kỳ?", "Tính từ hoá đơn sau. Phí trả góp tính là chi khi Anh trả hoá đơn.",
                    [.. vm.InstalmentChoices(row).Select((c, i) => new PickSheet.Choice(c.Title, c.Detail, null, false, () =>
                    {
                        if (vm.Instalments(row, c.Periods)) Close();
                    }))], Close);
                break;
            case "open-link":
                if (row.SplitId is { } splitId && vm.SplitRowFor(splitId) is { } split) body = new SplitSheet(vm, split, Close);
                else if (row.CreditId is { } creditId) body = new CreditSheet(vm, creditId, Close);
                break;
        }
        if (body is null) return;
        sheet = Sheet.Show(this, body, 480);
        _cardSheet = sheet;
    }

    /// <summary>A card lifted (null: put down): on the phone the widget zone takes the add button's place.</summary>
    private void OnCarried(OverviewCard? card)
    {
        var show = card is not null && _viewModel?.WidgetFor(card) is not null;
        if (show == PinZone.IsVisible) return;
        PinZone.IsVisible = show;
        PinZone.Classes.Set("hot", false);
        Fab.IsVisible = !show && _module?.IsEnabled != false;
        if (show) Motion.Enter(PinZone, 0.9);
    }

    private void TurnFab(double angle)
    {
        if (FabIcon.RenderTransform is RotateTransform turn) turn.Angle = angle;
    }

    private void Menu_Click(object? sender, RoutedEventArgs e) => _host?.OpenMenu?.Invoke(this);

    private void Settings_Click(object? sender, RoutedEventArgs e) => OpenSettings();

    /// <summary>The gear: Wallet's settings as a sheet over the page, not a page to navigate to.</summary>
    public SheetHandle? OpenSettings()
    {
        if (_viewModel is null || _module is null || _host is null) return null;
        SheetHandle? sheet = null;
        var view = new WalletSettingsView(_viewModel, _module, _host, () => sheet?.Close());
        sheet = Sheet.Show(this, view, 520);
        _settings = sheet;
        return sheet;
    }

    // The module and view model outlive the page: listen only while shown.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_module is null || _viewModel is null) return;
        _module.PropertyChanged += OnModuleChanged;
        _viewModel.PropertyChanged += OnViewModelChanged;
        _viewModel.ToCategorize.CollectionChanged += OnToCategorizeChanged;
        ApplyEnabled();
        SyncTab();
        Shown();
        Dispatcher.UIThread.Post(UpdatePopup, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_module is not null) _module.PropertyChanged -= OnModuleChanged;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.ToCategorize.CollectionChanged -= OnToCategorizeChanged;
        }
        ClosePopup();
        _quick?.Close();
        _quick = null;
        _cardSheet?.Close();
        _cardSheet = null;
        // The settings sheet goes with the page (another page in its place must not open under it).
        _settings?.Close();
        _settings = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// On screen again (opened, or back at the app on it): transactions the phone saved meanwhile, "today" after
    /// midnight. The platform calls it when the window or the app comes back.
    /// </summary>
    public void Shown()
    {
        if (_viewModel is null) return;
        _viewModel.TransactionPager.Reset();
        _viewModel.Refresh();
        UpdateTodayLine();
        try
        {
            _host?.Opened();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Wallet page check failed: {ex}");
        }
    }

    private void OnToCategorizeChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(UpdateTodayLine);

    /// <summary>"Thursday 26 November · 3 to categorize".</summary>
    private void UpdateTodayLine()
    {
        if (_viewModel is null) return;
        TodayLine.Text = _viewModel.HasToCategorize ? _viewModel.ToCategorizeTitle.ToUpper(CultureInfo.CurrentCulture) : "";
        TodayLine.IsVisible = TodayLine.Text.Length > 0;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            // One pop-up closing as another opens (an editor back to its details): look once both are done.
            case nameof(WalletViewModel.Popup):
                Dispatcher.UIThread.Post(UpdatePopup, DispatcherPriority.Loaded);
                break;
            // The view model moved to the debts or the goals (a transaction's "Open", the Goal widget).
            case nameof(WalletViewModel.IsDebtsView) or nameof(WalletViewModel.IsGoalsView):
                Dispatcher.UIThread.Post(SyncTab);
                break;
            case nameof(WalletViewModel.ToCategorizeTitle):
                Dispatcher.UIThread.Post(UpdateTodayLine);
                break;
        }
    }

    /// <summary>The tab the view model wants (the money's tabs stay while it is on the money).</summary>
    private void SyncTab()
    {
        if (_viewModel is null) return;
        var tab = _viewModel.IsDebtsView ? WalletTab.Debts : _viewModel.IsGoalsView ? WalletTab.Goals
            : _tab is WalletTab.Debts or WalletTab.Goals ? WalletTab.Overview : _tab;
        if (tab != _tab || TabHost.Content is null) Show(tab);
    }

    /// <summary>Opens the sheet while the view model has a pop-up, closes it when it has none.</summary>
    private void UpdatePopup()
    {
        if (_viewModel is null) return;
        if (_viewModel.Popup == WalletPopup.Charts)
        {
            // Every chart has its own tab now.
            _viewModel.ClosePopupCommand.Execute(null);
            ShowTab(WalletTab.Insights);
            return;
        }
        if (!_viewModel.HasPopup || VisualRoot is null)
        {
            ClosePopup();
            return;
        }
        if (_popup is { IsOpen: true }) return;
        var vm = _viewModel;
        // A tap outside, Escape and Back go one step back, as Cancel and the X do; the sheet closes when none is left.
        var handle = Sheet.Show(this, new WalletPopupView(vm, Sheet.IsPhone(this)), 500, canClose: () =>
        {
            if (vm.HasPopup) vm.DismissPopupCommand.Execute(null);
            return !vm.HasPopup;
        });
        if (handle is null) return;
        _popup = handle;
        handle.Closed += () =>
        {
            if (ReferenceEquals(_popup, handle)) _popup = null;
            if (vm.HasPopup) vm.ClosePopupCommand.Execute(null);
        };
    }

    private void ClosePopup()
    {
        var popup = _popup;
        _popup = null;
        popup?.Close();
    }

    private void OnModuleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IModule.IsEnabled)) Dispatcher.UIThread.Post(ApplyEnabled);
    }

    private void ApplyEnabled()
    {
        if (_module is null) return;
        Body.IsEnabled = _module.IsEnabled;
        Fab.IsVisible = _module.IsEnabled;
        OffBar.IsVisible = !_module.IsEnabled;
        if (!_module.IsEnabled) _viewModel?.ClosePopupCommand.Execute(null);
    }
}
