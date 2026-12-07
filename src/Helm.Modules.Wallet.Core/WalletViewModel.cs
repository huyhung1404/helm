using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Core.Services;
using Helm.Core.Settings;
using Helm.Core.Ui;
using Helm.Shell.Services;
using Microsoft.Extensions.Logging;

namespace Helm.Modules.Wallet;

/// <summary>
/// The Wallet pages, shared by the Windows and Android apps: the month and its numbers, the transactions waiting for a
/// category, the spending by category, the month's transactions, adding one by hand, and the settings both apps have.
/// All members are used on the UI thread; store changes are posted through <see cref="IUiDispatcher"/>.
/// </summary>
public sealed partial class WalletViewModel : ObservableObject
{
    /// <summary>Transactions to categorize listed at once (the rest wait their turn).</summary>
    public const int ToCategorizeShown = 20;

    private const int SuggestionCount = 4;

    private readonly WalletStore _store;
    private readonly WalletCapture _capture;
    private readonly ISettingsStore<WalletSettings> _settings;
    private readonly IUiDispatcher _ui;
    private IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IWalletPlatform? _platform;
    private readonly ILogger<WalletViewModel> _logger;
    private readonly DebtsViewModel? _debts;
    private readonly TimeZoneInfo _zone;
    private readonly Dictionary<string, TransactionRow> _rows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CategoryEditRow> _categoryRows = new(StringComparer.Ordinal);
    private int _refreshQueued;
    private bool _loading;
    private DateOnly _month;
    private IReadOnlyList<string> _similarIds = [];
    private string? _similarCategory;

    /// <summary>The debt book is shown instead of the month.</summary>
    [ObservableProperty] private bool _isDebtsView;

    /// <summary>The savings goals are shown instead of the month.</summary>
    [ObservableProperty] private bool _isGoalsView;

    [ObservableProperty] private string _monthTitle = "";
    [ObservableProperty] private bool _canGoNext;
    [ObservableProperty] private bool _isCurrentMonth;

    /// <summary>A problem or a notice about the last action; null when there is nothing to say.</summary>
    [ObservableProperty] private string? _message;

    // The month in numbers
    [ObservableProperty] private string _spentText = "";
    [ObservableProperty] private string _incomeText = "";
    [ObservableProperty] private string _netText = "";
    [ObservableProperty] private bool _isNetNegative;
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private string _compareText = "";
    [ObservableProperty] private string _spentTodayText = "";

    // The phone's month card: short amounts ("9.84M ₫", "+18.5M ₫") and one line under them
    // ("604,000 ₫ today · 12% less than September by this day").
    [ObservableProperty] private string _spentShort = "";
    [ObservableProperty] private string _incomeShort = "";
    [ObservableProperty] private string _netShort = "";
    [ObservableProperty] private string _monthLine = "";

    // The budget
    [ObservableProperty] private bool _hasBudget;
    [ObservableProperty] private double _budgetPercent;
    [ObservableProperty] private bool _isOverBudget;
    [ObservableProperty] private string _budgetText = "";
    [ObservableProperty] private string _budgetDetail = "";

    // To categorize
    [ObservableProperty] private string _toCategorizeTitle = "";
    [ObservableProperty] private string _moreToCategorizeText = "";
    [ObservableProperty] private string _similarText = "";

    // The month's transactions
    [ObservableProperty] private int _filterIndex;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _emptyText = "";

    // Adding a transaction by hand
    [ObservableProperty] private string _newAmount = "";
    [ObservableProperty] private bool _newIsIncome;

    /// <summary>0 spending, 1 money in, 2 between my own accounts.</summary>
    [ObservableProperty] private int _newKindIndex;

    /// <summary>The "New category" chip is open: <see cref="AddCategoryName"/> names one for this transaction.</summary>
    [ObservableProperty] private bool _isNewCategoryOpen;
    [ObservableProperty] private string _newNote = "";
    [ObservableProperty] private string _newDescription = "";
    [ObservableProperty] private DateTime? _newDate;
    [ObservableProperty] private CategoryChoice? _newCategory;

    /// <summary>The time of day (Android's time picker); <see cref="NewTimeText"/> is the same as typed text (PC).</summary>
    [ObservableProperty] private TimeSpan? _newTime;
    [ObservableProperty] private string _newTimeText = "";

    /// <summary>A category to make for this transaction instead of picking one.</summary>
    [ObservableProperty] private string _addCategoryName = "";

    // Settings
    [ObservableProperty] private string _monthlyBudgetText = "";
    [ObservableProperty] private bool _listenEnabled;
    [ObservableProperty] private bool _techcombankEnabled;
    [ObservableProperty] private bool _acbEnabled;
    [ObservableProperty] private bool _askForCategory;
    [ObservableProperty] private bool _autoCategorize;
    [ObservableProperty] private bool _askForMissing;
    [ObservableProperty] private bool _warnFunds;
    [ObservableProperty] private int _transactionPageIndex;
    [ObservableProperty] private int _widgetChartIndex;
    [ObservableProperty] private int _widgetBackgroundIndex;
    [ObservableProperty] private int _widgetOpacity = 100;
    [ObservableProperty] private int _widgetTextIndex;
    [ObservableProperty] private bool _widgetHideBalance;
    [ObservableProperty] private bool _hasNotificationAccess;
    [ObservableProperty] private string _newCategoryName = "";
    [ObservableProperty] private int _newCategoryKindIndex;
    [ObservableProperty] private string _testText = "";
    [ObservableProperty] private int _testBankIndex;
    [ObservableProperty] private string _testResult = "";
    [ObservableProperty] private bool _testOk;

    public WalletViewModel(
        WalletStore store,
        WalletCapture capture,
        ISettingsStoreFactory settings,
        IUiDispatcher ui,
        IDialogService dialogs,
        IClipboardService clipboard,
        IServiceProvider services,
        ILogger<WalletViewModel> logger)
        // The phone's notification access and widget; none on Windows.
        : this(store, capture, settings, ui, dialogs, clipboard, services.GetService(typeof(IWalletPlatform)) as IWalletPlatform, logger, TimeZoneInfo.Local,
            services.GetService(typeof(DebtsViewModel)) as DebtsViewModel, services.GetService(typeof(FundBook)) as FundBook,
            services.GetService(typeof(BillBook)) as BillBook, services.GetService(typeof(GoalBook)) as GoalBook,
            services.GetService(typeof(IGoalPhotos)) as IGoalPhotos, services.GetService(typeof(CheckBook)) as CheckBook,
            services.GetService(typeof(AccountBook)) as AccountBook, services.GetService(typeof(SplitBook)) as SplitBook,
            services.GetService(typeof(CreditBook)) as CreditBook, services.GetService(typeof(OverviewLayoutBook)) as OverviewLayoutBook)
    {
    }

    internal WalletViewModel(
        WalletStore store,
        WalletCapture capture,
        ISettingsStoreFactory settings,
        IUiDispatcher ui,
        IDialogService dialogs,
        IClipboardService clipboard,
        IWalletPlatform? platform,
        ILogger<WalletViewModel> logger,
        TimeZoneInfo zone,
        DebtsViewModel? debts = null,
        FundBook? funds = null,
        BillBook? bills = null,
        GoalBook? goals = null,
        IGoalPhotos? photos = null,
        CheckBook? checks = null,
        AccountBook? accounts = null,
        SplitBook? splits = null,
        CreditBook? credits = null,
        OverviewLayoutBook? layout = null)
    {
        _store = store;
        _capture = capture;
        _settings = settings.Get<WalletSettings>(WalletIds.ModuleId);
        _ui = ui;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _platform = platform;
        _logger = logger;
        _zone = zone;
        _debts = debts;
        _month = WalletFormat.MonthOf(store.Now, zone);
        TransactionPager = new ListPager(() => RefreshDays(Categories()), _settings.Current.TransactionsShown);

        LoadSettings();
        _store.Changed += (_, _) => ScheduleRefresh();
        // A transaction shows the debt entry made from it; the debt book's forms open in the Wallet pop-up.
        if (_debts is not null)
        {
            _debts.Book.Changed += (_, _) => ScheduleRefresh();
            _debts.Host = this;
        }
        if (funds is not null)
        {
            Funds = new FundsViewModel(funds, this, dialogs, zone);
            funds.Changed += (_, _) => ScheduleRefresh();
        }
        if (bills is not null) Bills = new BillsViewModel(bills, ui, zone);
        _billBook = bills;
        _photos = photos;
        Faces = new AccountFaces(accounts, ui);
        if (checks is not null)
        {
            _checkBook = checks;
            Checks = new ChecksViewModel(checks, ui, ShowToast, goals, Faces);
            // A stock-take sets the money there is now (the overview's first card).
            checks.Changed += (_, _) => ScheduleRefresh();
        }
        _splitBook = splits;
        _creditBook = credits;
        if (layout is not null) UseLayout(layout);
        if (splits is not null) splits.Changed += (_, _) => ScheduleRefresh();
        if (credits is not null) credits.Changed += (_, _) => ScheduleRefresh();
        if (goals is not null)
        {
            Goals = new GoalsViewModel(goals, this, dialogs, photos, _settings, ui, zone, hasWidget: platform is not null);
            goals.Changed += (_, _) => ScheduleRefresh();
        }
        // Unread notifications arrive from the listener; toggles may change on the other page.
        _settings.Changed += (_, _) => _ui.Post(() =>
        {
            LoadSettings();
            RefreshUnread();
        });
        Refresh();
    }

    public static IReadOnlyList<string> FilterNames { get; } = ["Tất cả", "Chi", "Thu"];

    public static IReadOnlyList<string> KindNames { get; } = ["Chi", "Thu", "Chuyển giữa tài khoản"];

    public static IReadOnlyList<string> TestBankNames { get; } = BankSources.All.Select(b => b.Name).ToList();

    /// <summary>The month's transactions are listed a page at a time (<see cref="WalletSettings.TransactionsShown"/>).</summary>
    public ListPager TransactionPager { get; }

    public static IReadOnlyList<string> WidgetChartNames => WalletWidgetModel.ChartNames;

    public static IReadOnlyList<string> WidgetBackgroundNames => WidgetLook.BackgroundNames;

    public static IReadOnlyList<string> WidgetTextNames => WidgetLook.TextNames;

    /// <summary>Raised after the widget's look changed, so the platform redraws its widgets.</summary>
    public event EventHandler? WidgetStyleChanged;

    public static string KindName(CategoryKind kind) => kind switch
    {
        CategoryKind.Expense => "Chi",
        CategoryKind.Income => "Thu",
        _ => "Chuyển giữa tài khoản",
    };

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    partial void OnMessageChanged(string? value) => OnPropertyChanged(nameof(HasMessage));

    /// <summary>The month's spending by category: the donut and its legend (largest first, at most six plus Other).</summary>
    [ObservableProperty] private DonutModel _spendingDonut = DonutModel.Empty;

    /// <summary>The month's money in, spent and net as bars on one scale.</summary>
    [ObservableProperty] private IReadOnlyList<CashFlowRow> _cashFlow = [];

    /// <summary>What was spent each day of the month, with the budget per day.</summary>
    [ObservableProperty] private BarChartModel _dailyChart = BarChartModel.Empty;

    /// <summary>The last six months' spending, the month shown in the accent; a click opens a month.</summary>
    [ObservableProperty] private BarChartModel _monthsChart = BarChartModel.Empty;

    /// <summary>How far into the month today is (0–100), the budget meter's "on track" mark; -1 outside the current month.</summary>
    [ObservableProperty] private double _budgetPacePercent = -1;

    /// <summary>The money in by category, largest first.</summary>
    public ObservableCollection<CategorySpendRow> Earning { get; } = [];

    public ObservableCollection<TransactionRow> ToCategorize { get; } = [];

    public ObservableCollection<DayGroup> Days { get; } = [];

    /// <summary>Categories for a transaction typed by hand (in its direction).</summary>
    public ObservableCollection<CategoryChoice> NewCategories { get; } = [];

    public ObservableCollection<CategoryEditRow> CategoryRows { get; } = [];

    public ObservableCollection<UnreadRow> Unread { get; } = [];

    public bool HasSpending => !SpendingDonut.IsEmpty;

    public bool HasDailyChart => !DailyChart.IsEmpty;

    public bool HasMonthsChart => !MonthsChart.IsEmpty;

    partial void OnSpendingDonutChanged(DonutModel value) => OnPropertyChanged(nameof(HasSpending));

    partial void OnDailyChartChanged(BarChartModel value) => OnPropertyChanged(nameof(HasDailyChart));

    partial void OnMonthsChartChanged(BarChartModel value) => OnPropertyChanged(nameof(HasMonthsChart));

    public bool HasEarning => Earning.Count > 0;

    public bool HasToCategorize => ToCategorize.Count > 0;

    public bool HasMoreToCategorize => MoreToCategorizeText.Length > 0;

    public bool HasSimilar => SimilarText.Length > 0;

    public bool HasDays => Days.Count > 0;

    public bool HasUnread => Unread.Count > 0;

    public bool HasSpentToday => SpentTodayText.Length > 0;

    public bool HasCompare => CompareText.Length > 0;

    public bool HasTestResult => TestResult.Length > 0;

    /// <summary>Whether this device reads bank notifications (the phone); the PC only shows what the phone saved.</summary>
    public bool CanListen => _platform is not null;

    public bool CanPinWidget => _platform?.CanPinWidget == true;

    /// <summary>Notification access is missing while listening is on: the page asks for it first.</summary>
    public bool NeedsAccess => CanListen && ListenEnabled && !HasNotificationAccess;

    /// <summary>The banner also explains how to get past Android's "Restricted setting" block.</summary>
    public bool ShowRestrictedHelp => NeedsAccess && _platform?.MayRestrictNotificationAccess == true;

    public string AccessText => HasNotificationAccess
        ? "Helm đọc được thông báo. Giao dịch mới từ ngân hàng của Anh tự được lưu."
        : "Helm chưa đọc được thông báo. Anh bật Helm trong Quyền truy cập thông báo.";

    partial void OnSimilarTextChanged(string value) => OnPropertyChanged(nameof(HasSimilar));

    partial void OnMoreToCategorizeTextChanged(string value) => OnPropertyChanged(nameof(HasMoreToCategorize));

    partial void OnSpentTodayTextChanged(string value) => OnPropertyChanged(nameof(HasSpentToday));

    partial void OnCompareTextChanged(string value) => OnPropertyChanged(nameof(HasCompare));

    partial void OnTestResultChanged(string value) => OnPropertyChanged(nameof(HasTestResult));

    // ---- Money or debts ------------------------------------------------------------------------------------------

    /// <summary>The debt book (who owes whom); null where the app has none.</summary>
    public DebtsViewModel? Debts => _debts;

    public bool HasDebts => _debts is not null;

    public bool IsMoneyView => !IsDebtsView && !IsGoalsView;

    /// <summary>The savings goals; null where the app has none (tests).</summary>
    public GoalsViewModel? Goals { get; }

    public bool HasGoals => Goals is not null;

    /// <summary>More than the money to show: the Money / Debts / Goals switch is shown.</summary>
    public bool HasViews => HasDebts || HasGoals;

    partial void OnIsDebtsViewChanged(bool value)
    {
        if (value) IsGoalsView = false;
        OnPropertyChanged(nameof(IsMoneyView));
        OnPropertyChanged(nameof(ShowToCategorizeButton));
        if (value) _debts?.Refresh();
    }

    partial void OnIsGoalsViewChanged(bool value)
    {
        if (value) IsDebtsView = false;
        OnPropertyChanged(nameof(IsMoneyView));
        OnPropertyChanged(nameof(ShowToCategorizeButton));
        if (value) Goals?.Update();
    }

    [RelayCommand]
    private void ShowMoney()
    {
        IsDebtsView = false;
        IsGoalsView = false;
    }

    [RelayCommand]
    private void ShowDebts() => IsDebtsView = _debts is not null;

    [RelayCommand]
    private void ShowGoals() => IsGoalsView = Goals is not null;

    /// <summary>Opens a savings goal (the Goal widget): the goals are shown and its pop-up opens.</summary>
    public void ShowGoal(string id)
    {
        if (Goals is null) return;
        IsGoalsView = true;
        if (!Goals.Open(id)) ClosePopup();
    }

    /// <summary>Opens the debt book on a person (a linked note, the Tracker's calendar, a transaction).</summary>
    public void ShowPerson(string key)
    {
        if (_debts is null) return;
        IsDebtsView = true;
        _debts.ShowPerson(key);
    }

    /// <summary>A transaction's money goes in the debt book (lent, borrowed or paid back).</summary>
    internal bool AddDebt(TransactionRow row, string person, DebtEntryKind kind, string note)
    {
        if (_debts is null) return false;
        if (!_debts.AddFromTransaction(row.Id, person, kind, note))
        {
            Say(_debts.Message ?? "Không ghi được vào sổ nợ.");
            _debts.Message = null;
            return false;
        }
        Message = null;
        Refresh();
        ShowToast("Đã ghi vào sổ nợ: " + row.DebtText);
        return true;
    }

    internal IReadOnlyList<string> DebtNames() => _debts?.PersonNames.ToList() ?? [];

    // ---- The month -----------------------------------------------------------------------------------------------

    [RelayCommand]
    private void PreviousMonth()
    {
        _month = _month.AddMonths(-1);
        Refresh();
    }

    [RelayCommand]
    private void NextMonth()
    {
        if (!CanGoNext) return;
        _month = _month.AddMonths(1);
        Refresh();
    }

    [RelayCommand]
    private void ThisMonth()
    {
        _month = WalletFormat.MonthOf(_store.Now, _zone);
        Refresh();
    }

    partial void OnFilterIndexChanged(int value) => RefreshDays(Categories());

    partial void OnSearchTextChanged(string value) => RefreshDays(Categories());

    [RelayCommand]
    private void DismissMessage() => Message = null;

    // ---- Categorizing --------------------------------------------------------------------------------------------

    internal void Categorize(TransactionRow row, string? categoryId)
    {
        try
        {
            if (!_store.SetCategory(row.Id, categoryId)) return;
            if (categoryId is not null && _store.Category(categoryId) is { } picked) ShowToast($"Đã xếp vào {picked.Name}" + FundNote(categoryId));
            // "The same for similar ones": other transactions to categorize with a description like this one.
            var similar = categoryId is null ? [] : _store.SimilarUncategorized(row.Id);
            _similarIds = similar;
            _similarCategory = categoryId;
            SimilarText = similar.Count == 0 || _store.Category(categoryId!) is not { } c
                ? ""
                : $"Xếp luôn {similar.Count} giao dịch tương tự vào {c.Name}?";
            Refresh();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Report(ex, "Không đổi được danh mục.");
        }
    }

    [RelayCommand]
    private void ApplySimilar()
    {
        if (_similarCategory is not { } category) return;
        foreach (var id in _similarIds) _store.SetCategory(id, category);
        DismissSimilar();
        Refresh();
    }

    [RelayCommand]
    private void DismissSimilar()
    {
        _similarIds = [];
        _similarCategory = null;
        SimilarText = "";
    }

    internal bool SaveEdit(TransactionRow row)
    {
        if (!WalletText.TryParseAmount(row.EditAmount, out var amount))
        {
            Say("Nhập số tiền, ví dụ 50000, 50k hoặc 1.5tr.");
            return false;
        }
        if (!WalletText.TryParseTime(row.EditTimeText, out var typed))
        {
            Say("Nhập giờ dạng 14:30.");
            return false;
        }
        var date = row.EditDate?.Date ?? LocalDate(row.Transaction.OccurredAt);
        // No time given: keep the one it had.
        var at = At(date, typed ?? row.EditTime, LocalTime(row.Transaction.OccurredAt));
        try
        {
            _store.Update(row.Id, row.EditIsIncome ? amount : -amount, row.EditDescription, at, row.EditNote);
            Message = null;
            Refresh();
            ShowToast("Đã lưu" + (row.Transaction.CategoryId is { } c ? FundNote(c) : ""));
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Report(ex, "Không lưu được giao dịch.");
            return false;
        }
    }

    internal async Task DeleteAsync(TransactionRow row)
    {
        var what = $"{WalletFormat.Signed(row.Transaction.Amount)} · {row.Title}";
        if (!await _dialogs.ConfirmAsync("Xoá giao dịch này?", $"{what}\nGiao dịch bị xoá trên mọi thiết bị của Anh.", "Xoá")) return;
        try
        {
            _store.Delete(row.Id);
            if (Selected == row) SelectedGone();
            Refresh();
            ShowToast("Đã xoá giao dịch");
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không xoá được giao dịch.");
        }
    }

    internal void CopyText(string text)
    {
        if (text.Length == 0) return;
        _clipboard.SetText(text);
        Message = "Đã chép.";
    }

    internal DateTime LocalDate(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _zone).Date;

    internal TimeSpan LocalTime(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _zone).TimeOfDay;

    private DateTimeOffset ToInstant(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        try
        {
            return new DateTimeOffset(unspecified, _zone.GetUtcOffset(unspecified));
        }
        catch (ArgumentException)
        {
            return _store.Now;
        }
    }

    // ---- Adding by hand ------------------------------------------------------------------------------------------

    public bool CanAdd => WalletText.TryParseAmount(NewAmount, out _);

    /// <summary>"= 1,200,000 ₫" under the amount box while it reads as an amount, else how to type one.</summary>
    public string NewAmountHint => WalletText.TryParseAmount(NewAmount, out var a) ? "= " + WalletFormat.Money(a) : "Gõ 50k, 1.5tr hoặc 1tr2";

    public bool NewAmountReads => WalletText.TryParseAmount(NewAmount, out _);

    /// <summary>Spending and money in have categories; a transfer between own accounts has none to pick.</summary>
    public bool NewHasCategories => NewKindIndex != 2;

    /// <summary>The categories of the new transaction's direction, as chips.</summary>
    public ObservableCollection<CategoryPick> NewPicks { get; } = [];

    /// <summary>The account the money moved in (cash first); for a transfer, the one it left.</summary>
    public ObservableCollection<CategoryPick> NewAccountPicks { get; } = [];

    /// <summary>A transfer's other side: the account the money arrived in.</summary>
    public ObservableCollection<CategoryPick> NewToPicks { get; } = [];

    public bool NewIsTransfer => NewKindIndex == 2;

    /// <summary>"Tài khoản", or "Từ tài khoản" for a transfer.</summary>
    public string NewAccountLabel => NewIsTransfer ? "Từ tài khoản" : "Tài khoản";

    private readonly List<MoneyAccount> _newAccounts = [];

    private void RefreshNewAccounts()
    {
        _newAccounts.Clear();
        _newAccounts.AddRange(_checkBook?.Accounts() ?? [MoneyAccount.Cash]);
        NewAccountPicks.Clear();
        NewToPicks.Clear();
        for (var i = 0; i < _newAccounts.Count; i++)
        {
            var a = _newAccounts[i];
            var icon = a.IsCash ? "Money" : "BuildingBank";
            NewAccountPicks.Add(new CategoryPick(i.ToString(CultureInfo.InvariantCulture), a.Name, icon, 0, p => PickOne(NewAccountPicks, p)) { IsSelected = i == 0 });
            NewToPicks.Add(new CategoryPick(i.ToString(CultureInfo.InvariantCulture), a.Name, icon, 0, p => PickOne(NewToPicks, p)) { IsSelected = i == 1 });
        }
    }

    private static void PickOne(IEnumerable<CategoryPick> picks, CategoryPick pick)
    {
        foreach (var p in picks) p.IsSelected = p == pick;
    }

    private MoneyAccount? Picked(IEnumerable<CategoryPick> picks) =>
        picks.FirstOrDefault(p => p.IsSelected) is { } p && int.TryParse(p.Id, CultureInfo.InvariantCulture, out var i) && i < _newAccounts.Count ? _newAccounts[i] : null;

    partial void OnNewAmountChanged(string value)
    {
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(NewAmountHint));
        OnPropertyChanged(nameof(NewAmountReads));
        PopupError = null;
    }

    partial void OnNewIsIncomeChanged(bool value) => RefreshNewCategories(Categories());

    partial void OnNewKindIndexChanged(int value)
    {
        NewIsIncome = value == 1;
        NewCategory = null;
        IsNewCategoryOpen = false;
        OnPropertyChanged(nameof(NewHasCategories));
        OnPropertyChanged(nameof(NewIsTransfer));
        OnPropertyChanged(nameof(NewAccountLabel));
        RefreshNewCategories(Categories());
    }

    [RelayCommand]
    private void ToggleNewCategory()
    {
        IsNewCategoryOpen = !IsNewCategoryOpen;
        if (IsNewCategoryOpen) NewCategory = null;
        else AddCategoryName = "";
        foreach (var p in NewPicks) p.IsSelected = false;
    }

    [RelayCommand]
    private void OpenAdd()
    {
        NewAmount = "";
        NewDescription = "";
        NewNote = "";
        NewKindIndex = 0;
        NewIsIncome = false;
        NewDate = LocalDate(_store.Now);
        var now = TimeZoneInfo.ConvertTime(_store.Now, _zone).TimeOfDay;
        NewTime = new TimeSpan(now.Hours, now.Minutes, 0);
        NewCategory = null;
        AddCategoryName = "";
        IsNewCategoryOpen = false;
        RefreshNewCategories(Categories());
        RefreshNewAccounts();
        ShowPopup(WalletPopup.Add, stack: false);
    }

    private bool _syncingTime;

    partial void OnNewTimeChanged(TimeSpan? value)
    {
        if (_syncingTime) return;
        _syncingTime = true;
        NewTimeText = value is { } t ? WalletText.FormatTime(t) : "";
        _syncingTime = false;
    }

    partial void OnNewTimeTextChanged(string value)
    {
        if (_syncingTime || !WalletText.TryParseTime(value, out var time)) return;
        _syncingTime = true;
        NewTime = time;
        _syncingTime = false;
    }

    /// <summary>A day and a time of day (the zone's) as an instant; no time keeps the time it already had, or now.</summary>
    internal DateTimeOffset At(DateTime day, TimeSpan? time, TimeSpan fallback) => ToInstant(day.Date + (time ?? fallback));

    [RelayCommand]
    private void CancelAdd() => DismissPopup();

    [RelayCommand]
    private void Add()
    {
        if (!WalletText.TryParseAmount(NewAmount, out var amount))
        {
            Say("Nhập số tiền, ví dụ 50000, 50k hoặc 1.5tr.");
            return;
        }
        if (!WalletText.TryParseTime(NewTimeText, out var typed))
        {
            Say("Nhập giờ dạng 14:30 (hoặc để trống là bây giờ).");
            return;
        }
        var now = TimeZoneInfo.ConvertTime(_store.Now, _zone);
        var day = NewDate?.Date ?? now.Date;
        var at = At(day, typed ?? NewTime, now.TimeOfDay);
        try
        {
            var signed = NewIsIncome ? amount : -amount;
            var account = Picked(NewAccountPicks) ?? MoneyAccount.Cash;
            string? category;
            if (NewKindIndex == 2)
            {
                // Between the user's own accounts: it leaves one and arrives in the other, neither spending nor income.
                if (Picked(NewToPicks) is not { } to)
                {
                    Say("Chọn tài khoản nhận tiền.");
                    return;
                }
                var found = _store.AddTransfer(account, to, amount, at, NewDescription, NewNote);
                Message = null;
                _month = new DateOnly(day.Year, day.Month, 1);
                DismissPopup();
                Refresh();
                ShowToast($"Đã chuyển {WalletFormat.Money(amount)}: {account.Name} → {to.Name}"
                    + (found > 0 ? " (dùng thông báo ngân hàng đã có, không ghi trùng)" : ""));
                return;
            }
            else if (IsNewCategoryOpen && AddCategoryName.Trim().Length > 0)
            {
                // A new category for it, of its direction.
                category = _store.AddCategory(AddCategoryName, NewIsIncome ? CategoryKind.Income : CategoryKind.Expense);
                AddCategoryName = "";
            }
            else
            {
                category = NewCategory?.Id ?? _store.SureCategory(NewDescription, signed);
            }
            _store.AddManual(signed, NewDescription, at, category, NewNote, account.Bank, account.Account);
            Message = null;
            // Show the month it went in.
            _month = new DateOnly(day.Year, day.Month, 1);
            DismissPopup();
            Refresh();
            ShowToast($"Đã thêm {WalletFormat.Money(amount)}" + (category is { } c ? FundNote(c) : ""));
        }
        catch (ArgumentException ex)
        {
            // A new category whose name is taken, or no amount: say so as it is.
            Say(ex.Message.Split(" (Parameter", StringSplitOptions.None)[0]);
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không lưu được giao dịch.");
        }
    }

    private void RefreshNewCategories(IReadOnlyList<CategoryInfo> categories)
    {
        var selected = NewCategory?.Id;
        var sign = NewIsIncome ? 1m : -1m;
        NewCategories.Clear();
        // Transfers have their own button (the third kind); debts come from the debt book.
        var fitting = categories.Where(c => c.Fits(sign) && !c.Hidden && c.Kind != CategoryKind.Transfer).ToList();
        foreach (var c in fitting) NewCategories.Add(new CategoryChoice(c.Id, c.Name, c.Icon, c.Color));
        NewCategory = NewCategories.FirstOrDefault(c => c.Id == selected);
        NewPicks.Clear();
        foreach (var p in CategoryPick.For(fitting, NewCategory?.Id, PickNew)) NewPicks.Add(p);
    }

    /// <summary>A category chip in the add form: picks it, or unpicks it on a second tap.</summary>
    private void PickNew(CategoryPick pick)
    {
        var on = !pick.IsSelected;
        foreach (var p in NewPicks) p.IsSelected = on && p == pick;
        NewCategory = on ? NewCategories.FirstOrDefault(c => c.Id == pick.Id) : null;
        if (on)
        {
            IsNewCategoryOpen = false;
            AddCategoryName = "";
        }
    }

    // ---- Notices -------------------------------------------------------------------------------------------------

    /// <summary>A short notice that goes by itself ("Added 50,000 ₫ · Eating: 120,000 ₫ left"); null when none.</summary>
    [ObservableProperty] private string? _toast;

    private int _toastId;

    public bool HasToast => !string.IsNullOrEmpty(Toast);

    partial void OnToastChanged(string? value) => OnPropertyChanged(nameof(HasToast));

    internal void ShowToast(string text)
    {
        Toast = text;
        var id = Interlocked.Increment(ref _toastId);
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => _ui.Post(() =>
        {
            if (_toastId == id) Toast = null;
        }), TaskScheduler.Default);
    }

    /// <summary>A problem with what was typed: in the pop-up when one is open, else on the page.</summary>
    private void Say(string text)
    {
        if (HasPopup) PopupError = text;
        else Message = text;
    }

    /// <summary>" · Eating: 120,000 ₫ left" (or "is over by …") for the fund a category's spending comes off; empty outside funds.</summary>
    private string FundNote(string categoryId) => Funds?.NoteFor(categoryId, _month, _store.Transactions(), _store.Now) ?? "";

    // ---- Refresh -------------------------------------------------------------------------------------------------

    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
        _ui.Post(() =>
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
            Refresh();
        });
    }

    private IReadOnlyList<CategoryInfo> Categories() => _store.Categories(includeHidden: true);

    /// <summary>Reads everything again (the pages call it when shown: the phone may have saved transactions meanwhile).</summary>
    public void Refresh()
    {
        try
        {
            var categories = Categories();
            var now = _store.Now;
            var current = WalletFormat.MonthOf(now, _zone);
            if (_month > current) _month = current;
            MonthTitle = $"Tháng {_month.Month}, {_month.Year}";
            IsCurrentMonth = _month == current;
            CanGoNext = _month < current;

            var transactions = _store.Transactions();
            IsFirstRun = transactions.Count == 0;
            var summary = WalletStats.Month(transactions, categories, _month, now, _zone);
            SpentText = WalletFormat.Money(summary.Spent);
            IncomeText = WalletFormat.Money(summary.Income);
            NetText = WalletFormat.Signed(summary.Net);
            IsNetNegative = summary.Net < 0;
            CountText = $"{summary.Count} giao dịch";
            SpentTodayText = IsCurrentMonth && summary.SpentToday > 0 ? $"Hôm nay {WalletFormat.Money(summary.SpentToday)}" : "";
            CompareText = Compare(summary);
            SpentShort = WalletFormat.Compact(summary.Spent);
            IncomeShort = (summary.Income > 0 ? "+" : "") + WalletFormat.Compact(summary.Income);
            NetShort = (summary.Net > 0 ? "+" : summary.Net < 0 ? "−" : "") + WalletFormat.Compact(summary.Net);
            MonthLine = string.Join(" · ", new[]
            {
                IsCurrentMonth && summary.SpentToday > 0 ? $"Hôm nay chi {WalletFormat.Money(summary.SpentToday)}" : "",
                CompareText,
            }.Where(s => s.Length > 0));
            RefreshBudget(summary, now);
            Funds?.Update(transactions, categories, _month, now);
            // A new day may make a bill due or late.
            Bills?.Refresh();
            Goals?.Update();
            OnPropertyChanged(nameof(ShowBudgetCard));
            RefreshFlow(summary);
            CashFlow = WalletCharts.CashFlow(summary);
            SpendingDonut = WalletCharts.Spending(summary, categories);
            // The funds, when there are any, are the month's budget.
            var monthBudget = Funds is { HasFunds: true } f ? f.Rows.Sum(r => r.State.Budget) : _store.MonthlyBudget;
            DailyChart = WalletCharts.Daily(transactions, categories, _month, now, _zone, monthBudget);
            MonthsChart = WalletCharts.Months(transactions, categories, _month, now, _zone, 6, OpenMonth);
            Fill(Earning, summary.Earning.Select(s => Row(s, categories)).ToList());
            OnPropertyChanged(nameof(HasEarning));

            RefreshToCategorize(transactions, categories);
            RefreshDays(categories, transactions);
            RefreshCredits();
            RefreshSplits();
            RefreshOverview();
            RefreshFundRows(transactions, categories);
            RefreshNewCategories(categories);
            RefreshQuickPicks();
            RefreshCategoryRows(categories);
            RefreshBudgetText();
            RefreshUnread();
            RefreshAccess();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not refresh Wallet");
            Message = "Không đọc được giao dịch. Anh thử lại sau giây lát.";
        }
    }

    private static CategorySpendRow Row(CategorySpend s, IReadOnlyList<CategoryInfo> categories)
    {
        var c = s.CategoryId is { } id ? categories.FirstOrDefault(x => x.Id == id) : null;
        return new CategorySpendRow(
            s.Name,
            c?.Icon ?? WalletIcons.Uncategorized,
            c?.Color ?? 0,
            WalletFormat.Money(s.Amount),
            Math.Round(s.Share * 100, 1),
            s.Share > 0 && s.Share < 0.005 ? "<1%" : $"{Math.Round(s.Share * 100):0}%",
            $"{s.Count} giao dịch");
    }

    /// <summary>A month picked on the six-month chart.</summary>
    private void OpenMonth(DateOnly month)
    {
        _month = month;
        Refresh();
    }

    private string Compare(MonthSummary summary)
    {
        var previous = $"tháng {summary.Month.AddMonths(-1).Month}";
        if (IsCurrentMonth)
        {
            if (summary.PreviousSpentSameDay <= 0) return "";
            var diff = summary.Spent - summary.PreviousSpentSameDay;
            var percent = Math.Abs(Math.Round(diff * 100 / summary.PreviousSpentSameDay));
            return diff switch
            {
                0 => $"Bằng {previous} cùng kỳ",
                < 0 => $"Ít hơn {previous} cùng kỳ {percent}%",
                _ => $"Nhiều hơn {previous} cùng kỳ {percent}%",
            };
        }
        return summary.PreviousSpent > 0 ? $"Tháng {summary.Month.AddMonths(-1).Month}: {WalletFormat.Money(summary.PreviousSpent)}" : "";
    }

    private void RefreshBudget(MonthSummary summary, DateTimeOffset now)
    {
        var budget = WalletStats.Budget(_store.MonthlyBudget, summary, now, _zone);
        HasBudget = budget is not null;
        if (budget is null)
        {
            BudgetPercent = 0;
            BudgetPacePercent = -1;
            IsOverBudget = false;
            BudgetText = "";
            BudgetDetail = "";
            return;
        }
        BudgetPercent = budget.Percent;
        var today = WalletFormat.LocalDay(now, _zone);
        BudgetPacePercent = IsCurrentMonth ? Math.Round(today.Day * 100.0 / DateTime.DaysInMonth(today.Year, today.Month), 1) : -1;
        IsOverBudget = budget.IsOver;
        BudgetText = $"{WalletFormat.Money(budget.Spent)} / {WalletFormat.Money(budget.Budget)}";
        BudgetDetail = budget.IsOver
            ? $"Vượt ngân sách {WalletFormat.Money(-budget.Left)}"
            : budget.DaysLeft > 0 && IsCurrentMonth
                ? $"Còn {WalletFormat.Money(budget.Left)} · {WalletFormat.Money(budget.PerDay)}/ngày trong {budget.DaysLeft} ngày"
                : $"Còn {WalletFormat.Money(budget.Left)}";
    }

    private void RefreshToCategorize(IReadOnlyList<Helm.Core.Sync.SyncedItem<WalletTransaction>> transactions, IReadOnlyList<CategoryInfo> categories)
    {
        var waiting = transactions.Where(t => !t.Value.IsCategorized).ToList();
        var rows = new List<TransactionRow>();
        foreach (var t in waiting.Take(ToCategorizeShown))
        {
            var row = RowFor(t.Id, t.Value, categories);
            row.SetSuggestions(_store.SuggestSureFirst(t.Value, t.Id, SuggestionCount).Categories);
            rows.Add(row);
        }
        Fill(ToCategorize, rows);
        ToCategorizeTitle = waiting.Count == 0 ? "" : $"{waiting.Count} chờ gắn danh mục";
        MoreToCategorizeText = waiting.Count > ToCategorizeShown ? $"Còn {waiting.Count - ToCategorizeShown} giao dịch nữa" : "";
        OnPropertyChanged(nameof(HasToCategorize));
        OnPropertyChanged(nameof(ShowToCategorizeButton));
        if (_similarIds.Count > 0 && !_similarIds.Any(id => waiting.Any(w => w.Id == id))) DismissSimilar();
    }

    private void RefreshDays(IReadOnlyList<CategoryInfo> categories, IReadOnlyList<Helm.Core.Sync.SyncedItem<WalletTransaction>>? transactions = null)
    {
        transactions ??= _store.Transactions();
        var search = WalletText.Fold(SearchText.Trim());
        var inMonth = transactions.Where(t =>
        {
            var day = WalletFormat.LocalDay(t.Value.OccurredAt, _zone);
            if (day.Year != _month.Year || day.Month != _month.Month) return false;
            if (FilterIndex == 1 && t.Value.Amount > 0 || FilterIndex == 2 && t.Value.Amount < 0) return false;
            if (search.Length == 0) return true;
            var category = t.Value.CategoryId is { } c ? categories.FirstOrDefault(x => x.Id == c)?.Name ?? "" : "";
            return WalletText.Fold(t.Value.Description + " " + t.Value.Note + " " + t.Value.Bank + " " + category).Contains(search, StringComparison.Ordinal);
        }).ToList();

        // A day cut short still shows what was spent on the whole day.
        var spentOn = inMonth
            .Where(t => t.Value.Amount < 0)
            .GroupBy(t => WalletFormat.LocalDay(t.Value.OccurredAt, _zone))
            .ToDictionary(g => g.Key, g => -g.Sum(t => t.Value.Amount));
        var today = WalletFormat.LocalDay(_store.Now, _zone);
        // Only the newest ones get rows (newest first, as the store lists them).
        var groups = TransactionPager.Take(inMonth, (_month, FilterIndex, search))
            .GroupBy(t => WalletFormat.LocalDay(t.Value.OccurredAt, _zone))
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var spent = spentOn.GetValueOrDefault(g.Key);
                var rows = g.Select(t => RowFor(t.Id, t.Value, categories)).ToList();
                return new DayGroup(WalletFormat.Day(g.Key, today), spent > 0 ? $"−{WalletFormat.Money(spent)}" : "", rows);
            })
            .ToList();
        Days.Clear();
        foreach (var g in groups) Days.Add(g);
        EmptyText = search.Length > 0 || FilterIndex != 0
            ? "Không có giao dịch nào khớp."
            : CanListen ? "Tháng này chưa có giao dịch. Chúng hiện ở đây khi ngân hàng gửi thông báo." : "Tháng này chưa có giao dịch.";
        OnPropertyChanged(nameof(HasDays));
        // Rows no longer shown are let go.
        var shown = new HashSet<string>(groups.SelectMany(g => g.Rows).Concat(ToCategorize).Concat(Funds?.SelectedRows ?? []).Select(r => r.Id), StringComparer.Ordinal);
        if (Selected is { } selected) shown.Add(selected.Id);
        foreach (var id in _rows.Keys.Where(id => !shown.Contains(id)).ToList()) _rows.Remove(id);
    }

    private TransactionRow RowFor(string id, WalletTransaction t, IReadOnlyList<CategoryInfo> categories)
    {
        if (!_rows.TryGetValue(id, out var row)) _rows[id] = row = new TransactionRow(this, id);
        if (row.IsEditing) return row;
        var category = t.CategoryId is { } c ? categories.FirstOrDefault(x => x.Id == c) : null;
        var title = t.Description.Length > 0 ? t.Description : t.Bank.Length > 0 ? t.Bank : "Tiền mặt";
        var parts = new List<string> { WalletFormat.Time(t.OccurredAt, _zone) };
        if (t.Bank.Length > 0) parts.Add(t.Bank);
        else if (t.Source == TransactionSource.Manual) parts.Add(t.Bank.Length > 0 ? t.Bank : "Ghi tay");
        var choices = categories.Where(x => x.Fits(t.Amount) && (!x.Hidden || x.Id == t.CategoryId)).ToList();
        row.Update(t, title, string.Join(" · ", parts), category, choices);
        var local = TimeZoneInfo.ConvertTime(t.OccurredAt, _zone);
        var day = WalletFormat.Day(DateOnly.FromDateTime(local.DateTime), WalletFormat.LocalDay(_store.Now, _zone));
        row.WhenText = $"{(t.Amount > 0 ? "Thu" : "Chi")} · {day} · {WalletFormat.Time(t.OccurredAt, _zone)}";
        row.AccountText = t.Bank.Length == 0 ? t.Source == TransactionSource.Manual ? "Tiền mặt (ghi tay)" : "—"
            : t.Account.StartsWith(CreditBook.AccountPrefix, StringComparison.Ordinal) ? t.Bank
            : t.Account.Length > 0 ? $"{t.Bank} ·· {t.Account[^Math.Min(4, t.Account.Length)..]}" : t.Bank;
        var debt = _debts?.Book.ForTransaction(id)?.Value;
        row.SetDebt(debt, _debts is not null);
        LinkRow(row, id, t, debt is not null);
        return row;
    }

    private static void Fill<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        if (target.SequenceEqual(items)) return;
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private void Report(Exception ex, string message)
    {
        _logger.LogWarning(ex, "Wallet: {Message}", message);
        Message = message;
    }

    // ---- Settings ------------------------------------------------------------------------------------------------

    private void LoadSettings()
    {
        _loading = true;
        var s = _settings.Current;
        ListenEnabled = s.ListenEnabled;
        TechcombankEnabled = s.IsBankEnabled(BankSources.Techcombank.Id);
        AcbEnabled = s.IsBankEnabled(BankSources.Acb.Id);
        AskForCategory = s.AskForCategory;
        AutoCategorize = s.AutoCategorize;
        AskForMissing = s.AskForMissing;
        WarnFunds = s.WarnFunds;
        TransactionPageIndex = ListPager.IndexOf(s.TransactionsShown);
        if (TransactionPager.PageSize != s.TransactionsShown) TransactionPager.PageSize = s.TransactionsShown;
        WidgetChartIndex = (int)s.WidgetChart;
        WidgetBackgroundIndex = (int)s.WidgetBackground;
        WidgetOpacity = Math.Clamp(s.WidgetOpacity, 0, 100);
        WidgetTextIndex = (int)s.WidgetText;
        WidgetHideBalance = s.WidgetHideBalance;
        _loading = false;
        RefreshBudgetText();
    }

    /// <summary>The budget box, when the budget changed elsewhere (typed text that means the same is left alone).</summary>
    private void RefreshBudgetText()
    {
        var budget = _store.MonthlyBudget;
        var shown = WalletText.TryParseAmount(MonthlyBudgetText, out var typed) ? typed : 0;
        if (shown == budget) return;
        _loading = true;
        MonthlyBudgetText = budget > 0 ? budget.ToString("#,0", CultureInfo.CurrentCulture) : "";
        _loading = false;
    }

    partial void OnListenEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(NeedsAccess));
        OnPropertyChanged(nameof(ShowRestrictedHelp));
        if (!_loading) _settings.Update(s => s.ListenEnabled = value);
    }

    partial void OnTechcombankEnabledChanged(bool value) => SetBank(BankSources.Techcombank.Id, value);

    partial void OnAcbEnabledChanged(bool value) => SetBank(BankSources.Acb.Id, value);

    private void SetBank(string id, bool enabled)
    {
        if (_loading) return;
        _settings.Update(s =>
        {
            s.DisabledBanks.RemoveAll(b => b == id);
            if (!enabled) s.DisabledBanks.Add(id);
        });
    }

    partial void OnAskForCategoryChanged(bool value)
    {
        if (!_loading) _settings.Update(s => s.AskForCategory = value);
    }

    partial void OnAutoCategorizeChanged(bool value)
    {
        if (!_loading) _settings.Update(s => s.AutoCategorize = value);
    }

    partial void OnAskForMissingChanged(bool value)
    {
        if (!_loading) _settings.Update(s => s.AskForMissing = value);
    }

    partial void OnWarnFundsChanged(bool value)
    {
        if (!_loading) _settings.Update(s => s.WarnFunds = value);
    }

    partial void OnTransactionPageIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        var size = ListPager.SizeAt(value);
        _settings.Update(s => s.TransactionsShown = size);
        TransactionPager.PageSize = size;
        RefreshDays(Categories());
    }

    partial void OnWidgetChartIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        UpdateWidget(s => s.WidgetChart = (WalletWidgetChart)Math.Clamp(value, 0, WidgetChartNames.Count - 1));
    }

    partial void OnWidgetBackgroundIndexChanged(int oldValue, int newValue)
    {
        if (_loading || newValue < 0) return;
        var background = (WidgetBackground)Math.Clamp(newValue, 0, WidgetBackgroundNames.Count - 1);
        var opacity = WidgetLook.OpacityAfter((WidgetBackground)Math.Max(oldValue, 0), background, WidgetOpacity);
        if (opacity != WidgetOpacity)
        {
            _loading = true;
            WidgetOpacity = opacity;
            _loading = false;
        }
        UpdateWidget(s =>
        {
            s.WidgetBackground = background;
            s.WidgetOpacity = opacity;
        });
    }

    partial void OnWidgetOpacityChanged(int value)
    {
        if (!_loading) UpdateWidget(s => s.WidgetOpacity = Math.Clamp(value, 0, 100));
    }

    partial void OnWidgetTextIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        UpdateWidget(s => s.WidgetText = (WidgetText)Math.Clamp(value, 0, WidgetTextNames.Count - 1));
    }

    partial void OnWidgetHideBalanceChanged(bool value)
    {
        if (!_loading) UpdateWidget(s => s.WidgetHideBalance = value);
    }

    private void UpdateWidget(Action<WalletSettings> change)
    {
        _settings.Update(change);
        WidgetStyleChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnMonthlyBudgetTextChanged(string value)
    {
        if (_loading) return;
        try
        {
            if (string.IsNullOrWhiteSpace(value))
                _store.SetMonthlyBudget(0);
            else if (WalletText.TryParseAmount(value, out var amount))
                _store.SetMonthlyBudget(amount);
            else
            {
                Message = "Nhập ngân sách là số tiền, ví dụ 10000000 hoặc 10tr.";
                return;
            }
            Message = null;
            LoadSettings();
            Refresh();
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không lưu được ngân sách.");
        }
    }

    partial void OnHasNotificationAccessChanged(bool value)
    {
        OnPropertyChanged(nameof(NeedsAccess));
        OnPropertyChanged(nameof(ShowRestrictedHelp));
        OnPropertyChanged(nameof(AccessText));
    }

    /// <summary>Reads notification access again (the user comes back from Android's settings).</summary>
    public void RefreshAccess()
    {
        try
        {
            HasNotificationAccess = _platform?.HasNotificationAccess == true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read the notification access");
        }
    }

    [RelayCommand]
    private void OpenNotificationAccess() => _platform?.OpenNotificationAccess();

    [RelayCommand]
    private void OpenAppDetails() => _platform?.OpenAppDetails();

    [RelayCommand]
    private void PinWidget() => _platform?.PinWidget();

    // Categories

    private void RefreshCategoryRows(IReadOnlyList<CategoryInfo> categories)
    {
        var rows = new List<CategoryEditRow>();
        foreach (var c in categories)
        {
            if (!_categoryRows.TryGetValue(c.Id, out var row)) _categoryRows[c.Id] = row = new CategoryEditRow(this, c);
            else row.Reset(c);
            rows.Add(row);
        }
        foreach (var id in _categoryRows.Keys.Where(id => categories.All(c => c.Id != id)).ToList()) _categoryRows.Remove(id);
        Fill(CategoryRows, rows);
    }

    internal void RenameCategory(CategoryEditRow row, string name)
    {
        if (WalletLimits.Clip(name, WalletLimits.CategoryName).Length == 0) return;
        try
        {
            _store.RenameCategory(row.Id, name);
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không đổi tên được danh mục.");
        }
    }

    internal void SetCategoryLook(string id, string icon, int color)
    {
        try
        {
            _store.SetCategoryLook(id, icon, color);
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không đổi được danh mục.");
        }
    }

    /// <summary>"New category" in a transaction's row: made for its direction, and the transaction goes in it.</summary>
    internal bool CreateCategoryFor(TransactionRow row, string name)
    {
        var kind = row.Transaction.Amount > 0 ? CategoryKind.Income : CategoryKind.Expense;
        try
        {
            var id = _store.AddCategory(name, kind);
            Message = $"Đã thêm danh mục “{WalletLimits.Clip(name, WalletLimits.CategoryName)}”. Đổi biểu tượng và màu trong cài đặt Wallet.";
            Categorize(row, id);
            return true;
        }
        catch (ArgumentException ex)
        {
            Message = ex.Message.Split(" (Parameter", StringSplitOptions.None)[0];
            return false;
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không thêm được danh mục.");
            return false;
        }
    }

    internal void SetCategoryShown(string id, bool shown)
    {
        try
        {
            _store.SetCategoryHidden(id, !shown);
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không đổi được danh mục.");
        }
    }

    internal async Task DeleteCategoryAsync(CategoryEditRow row)
    {
        if (row.IsBuiltIn) return;
        if (!await _dialogs.ConfirmAsync($"Xoá “{row.Name}”?", "Các giao dịch của nó quay về chờ gắn danh mục, trên mọi thiết bị của Anh.", "Xoá")) return;
        try
        {
            _store.DeleteCategory(row.Id);
            Refresh();
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không xoá được danh mục.");
        }
    }

    [RelayCommand]
    private void AddCategory()
    {
        var kind = NewCategoryKindIndex switch { 1 => CategoryKind.Income, 2 => CategoryKind.Transfer, _ => CategoryKind.Expense };
        try
        {
            var id = _store.AddCategory(NewCategoryName, kind);
            NewCategoryName = "";
            Message = null;
            Refresh();
            // Straight to its icon and colour.
            if (_categoryRows.TryGetValue(id, out var row)) row.IsEditingLook = true;
        }
        catch (ArgumentException ex)
        {
            Message = ex.Message.Split(" (Parameter", StringSplitOptions.None)[0];
        }
        catch (InvalidOperationException ex)
        {
            Report(ex, "Không thêm được danh mục.");
        }
    }

    // Trying a notification, and the ones Helm could not read

    partial void OnTestTextChanged(string value) => RunTest();

    partial void OnTestBankIndexChanged(int value) => RunTest();

    private void RunTest()
    {
        var bank = BankSources.All[Math.Clamp(TestBankIndex, 0, BankSources.All.Count - 1)];
        var (ok, text) = WalletCapture.Try(bank, TestText, _store.Now, _zone);
        TestOk = ok;
        TestResult = text;
    }

    private void RefreshUnread()
    {
        var today = WalletFormat.LocalDay(_store.Now, _zone);
        Unread.Clear();
        foreach (var u in _settings.Current.Unread)
            Unread.Add(new UnreadRow(u, $"{WalletFormat.Day(WalletFormat.LocalDay(u.At, _zone), today)} {WalletFormat.Time(u.At, _zone)}", Copy));
        OnPropertyChanged(nameof(HasUnread));
    }

    private void Copy(UnreadNotification n) => CopyText(n.Title.Length > 0 ? n.Title + "\n" + n.Text : n.Text);

    [RelayCommand]
    private void ClearUnread() => _capture.ClearUnread();

    // Export

    /// <summary>Every transaction as CSV (the page saves or shares it).</summary>
    public string Csv() => WalletCsv.Build(_store, _zone);

    public void ReportExport(string path) => Message = $"Đã lưu vào {path}.";

    public void ReportExportFailure(Exception ex) => Report(ex, "Không xuất được: " + ex.Message);
}
