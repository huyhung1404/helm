using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Core.Services;

namespace Helm.Modules.Wallet;

/// <summary>
/// One account in the stock-take: what Helm expects, what the user counts, the difference, and the way to write the
/// difference down on the spot (a few transactions typed like the quick add, or the rest in one tap).
/// </summary>
public sealed partial class CheckRow : ObservableObject
{
    private readonly ChecksViewModel _owner;

    [ObservableProperty] private string _expectedText = "";
    [ObservableProperty] private string _sinceText = "";

    /// <summary>What the user counts ("12tr5", "3.450.000").</summary>
    [ObservableProperty] private string _actualText = "";

    /// <summary>"Thiếu 120.000 ₫ chưa ghi", "Khớp", "Dư 50.000 ₫".</summary>
    [ObservableProperty] private string _diffText = "";
    [ObservableProperty] private bool _isMatched;
    [ObservableProperty] private bool _isShort;
    [ObservableProperty] private bool _isOver;

    /// <summary>A difference to write down: the quick box and "the rest" show.</summary>
    [ObservableProperty] private bool _hasGap;

    /// <summary>How sure the bar is: 0..1 of the larger of expected and counted (the bars under the row).</summary>
    [ObservableProperty] private double _expectedShare;
    [ObservableProperty] private double _actualShare;

    /// <summary>"45k cà phê" typed in the row: saved in this account.</summary>
    [ObservableProperty] private string _moveText = "";
    [ObservableProperty] private string _restText = "";

    internal CheckRow(MoneyAccount account, ChecksViewModel owner, AccountFace face)
    {
        Account = account;
        _owner = owner;
        Face = face;
    }

    public MoneyAccount Account { get; }

    /// <summary>The account's picture, else its initials.</summary>
    public AccountFace Face { get; }

    public string Name => Account.Name;

    internal decimal? Expected { get; private set; }

    internal decimal? Actual => WalletText.TryParseAmount(ActualText, out var a) ? a : ActualText.Trim() == "0" ? 0 : null;

    public bool HasExpected => Expected is not null;

    public bool HasActual => Actual is not null;

    internal void Show(AccountExpectation expectation, CultureInfo culture)
    {
        Expected = expectation.Expected;
        ExpectedText = expectation.Expected is { } e ? (e < 0 ? "−" : "") + WalletFormat.Money(e) : "Chưa có mốc";
        SinceText = expectation.Since is { } since
            ? (expectation.FromBank ? "Số dư ngân hàng báo " : "Kiểm kê ") + Ago(since) + (expectation.Moves > 0 ? $" · {expectation.Moves} giao dịch sau đó" : "")
            : "Lần đầu: số Anh nhập sẽ là mốc";
        OnPropertyChanged(nameof(HasExpected));
        Recalculate();
    }

    private string Ago(DateTimeOffset at)
    {
        var days = (int)Math.Floor((_owner.Now - at).TotalDays);
        return days <= 0 ? "hôm nay" : days == 1 ? "hôm qua" : $"{days} ngày trước";
    }

    partial void OnActualTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasActual));
        Recalculate();
        _owner.Totals();
    }

    private void Recalculate()
    {
        var actual = Actual;
        var gap = actual is { } a && Expected is { } e ? a - e : 0;
        IsMatched = actual is not null && Expected is not null && gap == 0;
        IsShort = gap < 0;
        IsOver = gap > 0;
        HasGap = gap != 0;
        DiffText = actual is null ? ""
            : Expected is null ? "Mốc mới"
            : gap == 0 ? "Khớp"
            : gap < 0 ? $"Thiếu {WalletFormat.Money(-gap)}"
            : $"Dư {WalletFormat.Money(gap)}";
        RestText = gap < 0 ? $"Ghi {WalletFormat.Money(-gap)} còn lại là đã chi" : gap > 0 ? $"Ghi {WalletFormat.Money(gap)} còn lại là thu vào" : "";
        var top = Math.Max(Math.Abs(Expected ?? 0), Math.Abs(actual ?? 0));
        ExpectedShare = top == 0 ? 0 : (double)(Math.Max(0, Expected ?? 0) / top);
        ActualShare = top == 0 ? 0 : (double)(Math.Max(0, actual ?? 0) / top);
    }

    /// <summary>The difference, signed: negative is money spent that Helm does not know of.</summary>
    internal decimal Gap => Actual is { } a && Expected is { } e ? a - e : 0;

    [RelayCommand]
    private void AddMove()
    {
        if (_owner.AddMove(this, MoveText)) MoveText = "";
    }

    [RelayCommand]
    private void WriteRest() => _owner.WriteRest(this);
}

/// <summary>A stock-take done before, in the history list.</summary>
public sealed record CheckHistoryRow(string When, string Total, string Detail);

/// <summary>
/// The Kiểm kê tab (both apps): every account with what Helm expects (the last stock-take plus the transactions since),
/// a box for what is really there, the difference written down in place, and Save, which makes this the new starting
/// point. UI thread.
/// </summary>
public sealed partial class ChecksViewModel : ObservableObject
{
    private readonly CheckBook _book;
    private readonly IUiDispatcher _ui;
    private readonly AccountFaces _faces;
    private readonly Action<string> _toast;
    private readonly GoalBook? _goals;
    private int _refreshQueued;

    /// <summary>"12.200.000 ₫ đang để dành cho 3 Goal": money that is still in the accounts (not spent).</summary>
    [ObservableProperty] private string _goalsHeldText = "";

    [ObservableProperty] private string _lastText = "";
    [ObservableProperty] private string _expectedTotalText = "";
    [ObservableProperty] private string _actualTotalText = "";
    [ObservableProperty] private string _gapTotalText = "";
    [ObservableProperty] private bool _gapTotalIsShort;

    /// <summary>The accounts together less what is set aside for goals: the overview's "Tiền hiện có" after this count.</summary>
    [ObservableProperty] private string _spendableText = "";

    private decimal _held;
    [ObservableProperty] private bool _allMatched;
    [ObservableProperty] private bool _canSave;
    [ObservableProperty] private string _saveText = "Lưu kiểm kê";
    [ObservableProperty] private string _newAccountName = "";
    [ObservableProperty] private string _problem = "";

    public ChecksViewModel(CheckBook book, IUiDispatcher ui, Action<string> toast, GoalBook? goals = null, AccountFaces? faces = null)
    {
        _faces = faces ?? new AccountFaces(null, ui);
        _book = book;
        _ui = ui;
        _toast = toast;
        _goals = goals;
        if (goals is not null) goals.Changed += (_, _) => ScheduleRefresh();
        _book.Changed += (_, _) => ScheduleRefresh();
        _book.Wallet.Changed += (_, _) => ScheduleRefresh();
        Refresh();
    }

    public ObservableCollection<CheckRow> Rows { get; } = [];

    public ObservableCollection<CheckHistoryRow> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    public bool HasProblem => Problem.Length > 0;

    public bool HasGoalsHeld => GoalsHeldText.Length > 0;

    partial void OnGoalsHeldTextChanged(string value) => OnPropertyChanged(nameof(HasGoalsHeld));

    internal DateTimeOffset Now => _book.Now;

    partial void OnProblemChanged(string value) => OnPropertyChanged(nameof(HasProblem));

    public void Refresh()
    {
        var culture = CultureInfo.CurrentCulture;
        var accounts = _book.Accounts();
        var old = Rows.ToDictionary(r => r.Account);
        var rows = accounts.Select(a => old.GetValueOrDefault(a) ?? new CheckRow(a, this, _faces.Of(a))).ToList();
        foreach (var row in rows) row.Show(_book.Expect(row.Account), culture);
        if (!Rows.SequenceEqual(rows))
        {
            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);
        }
        var history = _book.History();
        LastText = history.Count == 0 ? "Chưa kiểm kê lần nào" : "Lần trước: " + When(history[0].Value.At);
        History.Clear();
        foreach (var check in history.Take(8))
        {
            var total = check.Value.Lines.Sum(l => l.Actual);
            History.Add(new CheckHistoryRow(When(check.Value.At), WalletFormat.Money(total), $"{check.Value.Lines.Count} tài khoản"));
        }
        OnPropertyChanged(nameof(HasHistory));
        var held = _goals?.SetAside() ?? 0;
        var goals = _goals?.Saving().Count(g => g.Value.Held > 0) ?? 0;
        _held = held;
        GoalsHeldText = held > 0 ? $"{WalletFormat.Money(held)} để dành cho {goals} Goal" : "";
        Totals();
    }

    private string When(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, TimeZoneInfo.Local).ToString("HH:mm, dd/MM/yyyy", CultureInfo.InvariantCulture);

    internal void Totals()
    {
        // Once something is counted, the totals compare only the counted accounts.
        var counting = Rows.Any(r => r.HasActual) ? Rows.Where(r => r.HasActual).ToList() : Rows.ToList();
        var expected = counting.Where(r => r.HasExpected).Sum(r => r.Expected!.Value);
        var actual = Rows.Where(r => r.HasActual).Sum(r => r.Actual!.Value);
        var gap = Rows.Sum(r => r.Gap);
        ExpectedTotalText = (expected < 0 ? "−" : "") + WalletFormat.Money(expected);
        ActualTotalText = Rows.Any(r => r.HasActual) ? WalletFormat.Money(actual) : "—";
        GapTotalIsShort = gap < 0;
        GapTotalText = !Rows.Any(r => r.HasActual) ? "Nhập số tiền thật" : gap == 0 ? "Khớp hết" : (gap < 0 ? "Thiếu " : "Dư ") + WalletFormat.Money(Math.Abs(gap));
        AllMatched = Rows.Any(r => r.HasActual) && Rows.Where(r => r.HasActual).All(r => r.Gap == 0);
        // What can be spent once this count is saved: every account (counted, else as Helm has it) less the goals.
        var spendable = Rows.Sum(r => r.Actual ?? r.Expected ?? 0) - _held;
        SpendableText = (spendable < 0 ? "−" : "") + WalletFormat.Money(spendable);
        var counted = Rows.Count(r => r.HasActual);
        CanSave = counted > 0;
        SaveText = counted == 0 ? "Lưu kiểm kê" : counted == Rows.Count ? "Lưu kiểm kê" : $"Lưu kiểm kê ({counted}/{Rows.Count} tài khoản)";
    }

    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
        _ui.Post(() =>
        {
            Volatile.Write(ref _refreshQueued, 0);
            Refresh();
        });
    }

    /// <summary>"45k cà phê" (spent) or "+200k" (came in) written in the row's account, now.</summary>
    internal bool AddMove(CheckRow row, string text)
    {
        if (!SpendCaptureTarget.TryRead(text, out var amount, out var description))
        {
            Problem = "Bắt đầu bằng số tiền, ví dụ 45k cà phê, hoặc +200k khi là tiền vào.";
            return false;
        }
        try
        {
            var category = _book.Wallet.SureCategory(description, amount);
            _book.AddMove(row.Account, amount, description, category);
            Problem = "";
            _toast($"Đã ghi {WalletFormat.Money(Math.Abs(amount))} vào {row.Name}");
            Refresh();
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Problem = ex.Message;
            return false;
        }
    }

    /// <summary>The rest of the difference as one transaction (to categorize later, on the overview).</summary>
    internal void WriteRest(CheckRow row)
    {
        var gap = row.Gap;
        if (gap == 0) return;
        _book.AddMove(row.Account, gap, CheckBook.GapDescription, null);
        _toast($"Đã ghi {WalletFormat.Money(Math.Abs(gap))} · gắn danh mục ở Tổng quan");
        Refresh();
    }

    [RelayCommand]
    private void AddAccount()
    {
        var name = NewAccountName.Trim();
        if (name.Length == 0) return;
        var account = new MoneyAccount(WalletLimits.Clip(name, WalletLimits.CategoryName), "");
        if (Rows.Any(r => r.Account == account)) return;
        Rows.Add(new CheckRow(account, this, _faces.Of(account)));
        Rows[^1].Show(_book.Expect(account), CultureInfo.CurrentCulture);
        NewAccountName = "";
    }

    /// <summary>Makes what was counted the new starting point of every counted account.</summary>
    [RelayCommand]
    private void Save()
    {
        var lines = Rows.Where(r => r.HasActual).Select(r => (r.Account, r.Actual!.Value)).ToList();
        if (lines.Count == 0) return;
        try
        {
            _book.Save(lines);
            foreach (var row in Rows) row.ActualText = "";
            Problem = "";
            _toast($"Đã lưu kiểm kê · {WalletFormat.Money(lines.Sum(l => l.Item2))}");
            Refresh();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Problem = ex.Message;
        }
    }
}
