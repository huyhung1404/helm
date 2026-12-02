using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Helm.Modules.Wallet;

/// <summary>
/// One card of the overview (Tổng quan): one thing worth a look, on its own (a bill, a goal, a fund, this month's
/// spending…). Its <see cref="Key"/> keeps its place in the order the user dragged; <see cref="Score"/> is how much it
/// matters now, which places a card that is new to the overview (and orders everything on "Xếp theo đề xuất").
/// </summary>
public abstract partial class OverviewCard : ObservableObject
{
    [ObservableProperty] private double _score;

    protected OverviewCard(string key) => Key = key;

    public string Key { get; }

    /// <summary>Dragged with the others (the "add" card stays last).</summary>
    public virtual bool CanMove => true;

    /// <summary>
    /// The cells it takes until the user resizes it: what it shows needs room (a chart, a list: a big square; a picture,
    /// a ring: upright), the rest is one cell.
    /// </summary>
    public virtual (int Columns, int Rows) DefaultSize => (1, 1);

    /// <summary>What the card is, in words ("Chi bắt buộc", "Hoá đơn · Tiền nhà"): for agents and screen readers.</summary>
    public virtual string Title => Key;
}

/// <summary>
/// The money there is to spend: every account together (<see cref="CheckBook.Money"/>) less what is set aside for goals,
/// as if spent (<see cref="GoalBook.Available"/>). The overview's main figure, the widget's too; with room, what each
/// account really holds, with its picture.
/// </summary>
public sealed partial class MoneyCard(WalletViewModel wallet) : OverviewCard("money")
{
    public override string Title => "Tiền hiện có";

    /// <summary>Accounts listed when the card has room (the rest are in the stock-take).</summary>
    public const int MaxLines = 4;

    public override (int Columns, int Rows) DefaultSize => (2, 1);

    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private string _shortText = "";
    [ObservableProperty] private bool _isNegative;

    /// <summary>"Kiểm kê lúc 09:12 hôm nay", "Chưa kiểm kê: thu trừ chi từ trước tới nay".</summary>
    [ObservableProperty] private string _detail = "";

    /// <summary>"Đã trừ 2.35tr ₫ để dành cho Goal"; empty when nothing is set aside.</summary>
    [ObservableProperty] private string _heldText = "";

    public WalletViewModel Wallet { get; } = wallet;

    public ObservableCollection<MoneyLine> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    public bool HasHeld => HeldText.Length > 0;

    partial void OnHeldTextChanged(string value) => OnPropertyChanged(nameof(HasHeld));

    internal void Show(decimal money, IReadOnlyList<AccountHolding> holdings, DateTimeOffset? lastCheck, decimal held, AccountFaces faces,
        DateTimeOffset now, TimeZoneInfo zone)
    {
        money -= held;
        IsNegative = money < 0;
        AmountText = (money < 0 ? "−" : "") + WalletFormat.Money(money);
        ShortText = (money < 0 ? "−" : "") + WalletFormat.Compact(money);
        Detail = lastCheck is { } at ? "Kiểm kê " + When(at, now, zone)
            : holdings.Count > 0 ? "Theo số dư ngân hàng, chưa kiểm kê"
            : "Chưa kiểm kê: thu trừ chi từ trước tới nay";
        HeldText = held > 0 ? $"Đã trừ {WalletFormat.Compact(held)} để dành cho Goal" : "";
        Lines.Clear();
        foreach (var h in holdings.Take(MaxLines))
            Lines.Add(new MoneyLine(faces.Of(h.Account), (h.Amount < 0 ? "−" : "") + WalletFormat.Compact(h.Amount), h.Amount < 0));
        OnPropertyChanged(nameof(HasLines));
    }

    private static string When(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var days = WalletFormat.LocalDay(now, zone).DayNumber - DateOnly.FromDateTime(local.DateTime).DayNumber;
        return days switch
        {
            0 => $"lúc {local:HH:mm} hôm nay",
            1 => $"lúc {local:HH:mm} hôm qua",
            _ => $"ngày {local:dd/MM} ({days} ngày trước)",
        };
    }
}

/// <summary>One account on the money card: its face and what it holds.</summary>
public sealed record MoneyLine(AccountFace Face, string AmountText, bool IsNegative);

/// <summary>What was spent this month, with the days as small columns.</summary>
public sealed class SpentCard(WalletViewModel wallet) : OverviewCard("spent")
{
    public override string Title => "Đã chi tháng này";

    public override (int Columns, int Rows) DefaultSize => (2, 2);

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Money in this month against what went out.</summary>
public sealed class IncomeCard(WalletViewModel wallet) : OverviewCard("income")
{
    public override string Title => "Thu vào";

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Money in less spent.</summary>
public sealed class NetCard(WalletViewModel wallet) : OverviewCard("net")
{
    public override string Title => "Net (thu trừ chi)";

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>What is left in all the funds together, as a ring.</summary>
public sealed class FundsLeftCard(WalletViewModel wallet) : OverviewCard("fundsleft")
{
    public override string Title => "Funds còn";

    public override (int Columns, int Rows) DefaultSize => (1, 2);

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Transactions waiting for a category.</summary>
public sealed partial class ToTagCard(WalletViewModel wallet) : OverviewCard("totag")
{
    public override string Title => "Chờ gắn danh mục";

    public override (int Columns, int Rows) DefaultSize => (2, 2);


    [ObservableProperty] private int _count;
    [ObservableProperty] private string _firstTitles = "";

    public WalletViewModel Wallet { get; } = wallet;

    public bool IsDone => Count == 0;

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(IsDone));
}

/// <summary>One fund (a honey pot).</summary>
public sealed class FundCard(FundRow fund) : OverviewCard("fund:" + fund.Id)
{
    public override string Title => "Fund · " + Fund.Name;

    public FundRow Fund { get; } = fund;
}

/// <summary>One monthly bill.</summary>
public sealed class BillCard(BillRow bill) : OverviewCard("bill:" + bill.Id)
{
    public override string Title => "Hoá đơn · " + Bill.Name;

    public BillRow Bill { get; } = bill;
}

/// <summary>One savings goal.</summary>
public sealed class GoalCard(GoalRow goal) : OverviewCard("goal:" + goal.Id)
{
    public override string Title => "Goal · " + Goal.Name;

    public override (int Columns, int Rows) DefaultSize => (1, 2);

    public GoalRow Goal { get; } = goal;
}

/// <summary>The last card: add a bill, a fund or a goal.</summary>
/// <summary>One line of the mandatory card: "Tiền nhà · 05/01", "6,000,000 ₫".</summary>
public sealed record MandatoryLine(string Title, string DueText, string AmountText, bool Paid, AccountFace? Face);

/// <summary>
/// Chi bắt buộc: what next month must pay before anything else (rent and the other monthly bills, loan instalments,
/// card and pay-later bills), and what this month still has to pay of its own.
/// </summary>
public sealed partial class MandatoryCard(WalletViewModel wallet) : OverviewCard("mandatory")
{
    public override string Title => "Chi bắt buộc";

    public override (int Columns, int Rows) DefaultSize => (2, 2);

    public WalletViewModel Wallet { get; } = wallet;

    /// <summary>"Tháng 1/2027".</summary>
    [ObservableProperty] private string _nextTitle = "";
    [ObservableProperty] private string _nextTotalText = "";
    [ObservableProperty] private string _nextTotalShort = "";

    /// <summary>"Tháng này còn 3,1tr ₫ chưa trả (2 khoản)", "Tháng này đã trả hết".</summary>
    [ObservableProperty] private string _thisMonthText = "";

    /// <summary>"Chưa biết 1 hoá đơn (mỗi tháng một khác)"; empty when all are known.</summary>
    [ObservableProperty] private string _unknownText = "";

    public ObservableCollection<MandatoryLine> NextLines { get; } = [];

    public ObservableCollection<MandatoryLine> ThisLines { get; } = [];

    internal MandatoryMonth? This { get; private set; }

    internal MandatoryMonth? Next { get; private set; }

    internal void Show(MandatoryMonth thisMonth, MandatoryMonth nextMonth, Func<MandatoryItem, AccountFace?> face)
    {
        This = thisMonth;
        Next = nextMonth;
        NextTitle = $"Tháng {nextMonth.Month.Month}/{nextMonth.Month.Year}";
        NextTotalText = WalletFormat.Money(nextMonth.Total);
        NextTotalShort = WalletFormat.Compact(nextMonth.Total);
        var waiting = thisMonth.Items.Count(i => !i.Paid);
        ThisMonthText = waiting == 0 ? "Tháng này đã trả hết" : $"Tháng này còn {WalletFormat.Compact(thisMonth.Left)} chưa trả ({waiting} khoản)";
        UnknownText = nextMonth.Unknown > 0 ? $"Chưa tính {nextMonth.Unknown} hoá đơn chưa biết số tiền" : "";
        MandatoryLine Line(MandatoryItem i) => new(i.Title, i.Due.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture),
            i.Amount is { } a ? WalletFormat.Money(a) : "chưa biết", i.Paid, face(i));
        NextLines.Clear();
        foreach (var i in nextMonth.Items) NextLines.Add(Line(i));
        ThisLines.Clear();
        foreach (var i in thisMonth.Items) ThisLines.Add(Line(i));
    }
}

/// <summary>A credit card or a loan: what is owed, what is due next, with its picture.</summary>
public sealed class CreditItemCard(CreditRow credit) : OverviewCard("credit:" + credit.Id)
{
    public override string Title => "Tín dụng · " + Credit.Name;

    public CreditRow Credit { get; } = credit;
}

/// <summary>An open split session: who has paid back, what is still waited for.</summary>
public sealed class SplitCard(SplitRow split) : OverviewCard("split:" + split.Id)
{
    public override string Title => "Chia tiền · " + Split.Name;

    public override (int Columns, int Rows) DefaultSize => (2, 1);

    public SplitRow Split { get; } = split;
}

public sealed class AddCard() : OverviewCard("add")
{
    public override string Title => "Thêm thẻ";

    public override bool CanMove => false;
}

/// <summary>
/// How the overview is ordered: the user's order (<see cref="WalletSettings.OverviewOrder"/>) for the cards it knows; a card
/// it does not know yet goes before the first card that matters less than it (the suggestion), and the order is saved
/// with it there. Pure, for tests.
/// </summary>
public static class OverviewOrdering
{
    /// <summary>The cards in display order, and the order to save (null when nothing new was placed).</summary>
    public static (IReadOnlyList<OverviewCard> Cards, IReadOnlyList<string>? Save) Arrange(IReadOnlyList<OverviewCard> cards, IReadOnlyList<string> saved)
    {
        var movable = cards.Where(c => c.CanMove).ToList();
        var fixedLast = cards.Where(c => !c.CanMove).ToList();
        var byKey = movable.ToDictionary(c => c.Key);
        var list = saved.Where(byKey.ContainsKey).Distinct().Select(k => byKey[k]).ToList();
        var fresh = movable.Where(c => !saved.Contains(c.Key)).OrderByDescending(c => c.Score).ToList();
        foreach (var card in fresh)
        {
            var at = list.FindIndex(c => c.Score < card.Score);
            list.Insert(at < 0 ? list.Count : at, card);
        }
        var save = fresh.Count > 0 || list.Count != saved.Count ? list.Select(c => c.Key).ToList() : null;
        return ([.. list, .. fixedLast], save);
    }

    /// <summary>Everything by how much it matters now (the "Xếp theo đề xuất" action).</summary>
    public static IReadOnlyList<string> Suggested(IEnumerable<OverviewCard> cards) =>
        [.. cards.Where(c => c.CanMove).OrderByDescending(c => c.Score).Select(c => c.Key)];

    // ---- How much each card matters now --------------------------------------------------------------------------

    internal static double ForBill(WalletBill bill, bool paid, DateOnly today)
    {
        if (paid) return 8;
        var month = new DateOnly(today.Year, today.Month, 1);
        if (bill.StartMonth > month) return 6;
        var days = bill.DueIn(month).DayNumber - today.DayNumber;
        return days < 0 ? 100 + Math.Min(30, -days) : days <= 3 ? 92 - days : days <= 7 ? 62 - days : 34 - Math.Min(30, days) / 2.0;
    }

    internal static double ForFund(FundStatus status) => status switch
    {
        FundStatus.Over => 84,
        FundStatus.UsedUp => 80,
        FundStatus.Low => 64,
        _ => 26,
    };

    internal static double ForCredit(CreditRow credit, DateOnly today)
    {
        if (credit.NextDue is not { } due) return 10;
        var days = due.DayNumber - today.DayNumber;
        return days < 0 ? 100 + Math.Min(30, -days) : days <= 3 ? 92 - days : days <= 7 ? 62 - days : 34 - Math.Min(30, days) / 2.0;
    }

    internal static double ForGoal(GoalRow goal) => goal.IsReady ? 76 : 30 + goal.Share * 12;
}

// The overview's cards, built from what the page already shows (funds, bills, goals, the month).
public sealed partial class WalletViewModel
{
    private MoneyCard? _moneyCard;
    private MandatoryCard? _mandatoryCard;
    private BillBook? _billBook;
    private SpentCard? _spentCard;
    private IncomeCard? _incomeCard;
    private NetCard? _netCard;
    private FundsLeftCard? _fundsLeftCard;
    private ToTagCard? _toTagCard;
    private readonly AddCard _addCard = new();
    private readonly Dictionary<string, OverviewCard> _cards = new(StringComparer.Ordinal);
    private bool _hooked;

    /// <summary>The overview's cards in the order shown (the add card last).</summary>
    public ObservableCollection<OverviewCard> OverviewItems { get; } = [];

    /// <summary>Builds the cards again (after a refresh, or a bill paid) and keeps the user's order.</summary>
    internal void RefreshOverview()
    {
        HookOverview();
        var today = WalletFormat.LocalDay(_store.Now, _zone);
        var cards = new List<OverviewCard>();
        OverviewCard Card(string key, Func<OverviewCard> make) => _cards.TryGetValue(key, out var c) ? c : _cards[key] = make();

        _toTagCard ??= new ToTagCard(this);
        _toTagCard.Count = ToCategorize.Count;
        _toTagCard.FirstTitles = string.Join("\n", ToCategorize.Take(3).Select(r => r.Title));
        _toTagCard.Score = ToCategorize.Count == 0 ? 4 : 86 + Math.Min(10, ToCategorize.Count);
        cards.Add(_toTagCard);

        if (_checkBook is not null)
        {
            _moneyCard ??= new MoneyCard(this);
            var holdings = _checkBook.Holdings();
            var money = holdings.Count > 0 ? holdings.Sum(h => h.Amount) : _checkBook.Money(_zone);
            _moneyCard.Show(money, holdings, _checkBook.Latest()?.At, Goals?.Book.SetAside() ?? 0, Faces, _store.Now, _zone);
            // The figure everything else is read against: first unless a bill is late.
            _moneyCard.Score = 96;
            cards.Add(_moneyCard);
        }

        if (_billBook is not null || _creditBook is not null)
        {
            var thisMonth = MandatorySpending.For(today, _billBook, _creditBook, _zone);
            var nextMonth = MandatorySpending.For(today.AddMonths(1), _billBook, _creditBook, _zone);
            if (thisMonth.Items.Count + nextMonth.Items.Count > 0)
            {
                _mandatoryCard ??= new MandatoryCard(this);
                _mandatoryCard.Show(thisMonth, nextMonth, i => i.CreditId is { } id ? Credits.FirstOrDefault(c => c.Id == id)?.Face : null);
                // Near the month's end, next month's must-pays matter most.
                _mandatoryCard.Score = today.AddDays(7).Month != today.Month ? 90 : 66;
                cards.Add(_mandatoryCard);
            }
        }

        _spentCard ??= new SpentCard(this);
        _spentCard.Score = 70;
        cards.Add(_spentCard);
        if (Funds is { HasFunds: true } funds)
        {
            _fundsLeftCard ??= new FundsLeftCard(this);
            _fundsLeftCard.Score = funds.TotalIsOver ? 88 : 68;
            cards.Add(_fundsLeftCard);
        }
        _incomeCard ??= new IncomeCard(this);
        _incomeCard.Score = 44;
        cards.Add(_incomeCard);
        _netCard ??= new NetCard(this);
        _netCard.Score = IsNetNegative ? 52 : 42;
        cards.Add(_netCard);

        if (Bills is { } bills)
            foreach (var row in bills.Rows)
            {
                var card = Card("bill:" + row.Id, () => new BillCard(row));
                card.Score = OverviewOrdering.ForBill(row.Bill, row.IsPaid, today);
                cards.Add(card);
            }
        if (Funds is { } f)
            foreach (var row in f.Rows)
            {
                var card = Card("fund:" + row.Id, () => new FundCard(row));
                card.Score = OverviewOrdering.ForFund(row.Status);
                cards.Add(card);
            }
        foreach (var row in Credits.Where(c => !c.IsClosed))
        {
            var card = Card("credit:" + row.Id, () => new CreditItemCard(row));
            card.Score = OverviewOrdering.ForCredit(row, today);
            cards.Add(card);
        }
        foreach (var row in OpenSplits)
        {
            var card = Card("split:" + row.Id, () => new SplitCard(row));
            card.Score = 58;
            cards.Add(card);
        }
        if (Goals is { } g)
            foreach (var row in g.Rows)
            {
                var card = Card("goal:" + row.Id, () => new GoalCard(row));
                card.Score = OverviewOrdering.ForGoal(row);
                cards.Add(card);
            }
        cards.Add(_addCard);

        var (ordered, save) = OverviewOrdering.Arrange(cards, LayoutOrder);
        if (save is not null) SaveOrder(save);
        if (!OverviewItems.SequenceEqual(ordered))
        {
            OverviewItems.Clear();
            foreach (var card in ordered) OverviewItems.Add(card);
        }
        foreach (var key in _cards.Keys.Where(k => !ordered.Any(c => c.Key == k)).ToList()) _cards.Remove(key);
        OverviewRefreshed?.Invoke();
    }

    private OverviewLayoutBook? _layout;

    /// <summary>The cards' order: synced (every device the same), or this device's own where nothing syncs (tests).</summary>
    private IReadOnlyList<string> LayoutOrder => _layout?.Current.Order ?? _settings.Current.OverviewOrder;

    private IReadOnlyDictionary<string, string> LayoutSizes => _layout?.Current.Sizes ?? _settings.Current.OverviewSizes;

    private void SaveOrder(IEnumerable<string> order)
    {
        var list = order.ToList();
        if (_layout is { } layout) layout.Update(l => l with { Order = list });
        else _settings.Update(s => s.OverviewOrder = list);
    }

    private void SaveSize(string key, string? size)
    {
        if (_layout is { } layout)
            layout.Update(l =>
            {
                var sizes = new Dictionary<string, string>(l.Sizes);
                if (size is null) sizes.Remove(key);
                else sizes[key] = size;
                return l with { Sizes = sizes };
            });
        else
            _settings.Update(s =>
            {
                if (size is null) s.OverviewSizes.Remove(key);
                else s.OverviewSizes[key] = size;
            });
    }

    /// <summary>
    /// The layout syncs from now on; this device's own order and sizes, kept before it did, go in when nothing synced is
    /// there yet (the first device to update brings its layout).
    /// </summary>
    private void UseLayout(OverviewLayoutBook layout)
    {
        _layout = layout;
        var own = _settings.Current;
        if (layout.IsEmpty && (own.OverviewOrder.Count > 0 || own.OverviewSizes.Count > 0))
            layout.Update(_ => new OverviewLayout { Order = [.. own.OverviewOrder], Sizes = new Dictionary<string, string>(own.OverviewSizes) });
        layout.Changed += (_, _) => _ui.Post(RefreshOverview);
    }

    // ---- For agents (Helm's MCP tools), on the UI thread ----------------------------------------------------------

    /// <summary>The card whose key is <paramref name="wanted"/>, else the one whose title holds it (a single match).</summary>
    public OverviewCard? FindCard(string wanted)
    {
        if (OverviewItems.FirstOrDefault(c => c.Key == wanted) is { } byKey) return byKey;
        var key = WalletText.Fold(wanted.Trim());
        var named = OverviewItems.Where(c => c.CanMove && WalletText.Fold(c.Title).Contains(key, StringComparison.Ordinal)).ToList();
        return named.Count == 1 ? named[0] : named.FirstOrDefault(c => WalletText.Fold(c.Title) == key);
    }

    /// <summary>Sizes changed from elsewhere than a drag (an agent): the page lays the cards out again.</summary>
    public void RefreshOverviewSizes() => OverviewRefreshed?.Invoke();

    /// <summary>Puts the cards in this order (keys); cards left out keep their places after them.</summary>
    public void ArrangeOverview(IReadOnlyList<string> keys)
    {
        var movable = OverviewItems.Where(c => c.CanMove).Select(c => c.Key).ToList();
        var first = keys.Where(movable.Contains).Distinct().ToList();
        SaveOrder([.. first, .. movable.Where(k => !first.Contains(k))]);
        RefreshOverview();
    }

    /// <summary>The overview was built again (sizes may have changed on another device even when no card moved).</summary>
    public event Action? OverviewRefreshed;

    /// <summary>Bills and goals change on their own (paid, set aside): the overview follows.</summary>
    private void HookOverview()
    {
        if (_hooked) return;
        _hooked = true;
        if (Bills is { } bills) bills.Rows.CollectionChanged += (_, _) => _ui.Post(RefreshOverview);
        if (Goals is { } goals) goals.Rows.CollectionChanged += (_, _) => _ui.Post(RefreshOverview);
    }

    /// <summary>The user dragged a card: this is the order now.</summary>
    public void MoveOverviewCard(string key, int index)
    {
        var from = OverviewItems.ToList().FindIndex(c => c.Key == key);
        var last = OverviewItems.Count - (OverviewItems.Any(c => !c.CanMove) ? 2 : 1);
        index = Math.Clamp(index, 0, Math.Max(0, last));
        if (from < 0 || from == index || !OverviewItems[from].CanMove) return;
        OverviewItems.Move(from, index);
        SaveOrder(OverviewItems.Where(c => c.CanMove).Select(c => c.Key));
    }

    /// <summary>Biggest a card can be made: four cells wide (as wide as a PC's wall), four tall.</summary>
    public const int MaxCardCells = 4;

    /// <summary>The cells a card takes: the size the user gave it, else its default.</summary>
    public (int Columns, int Rows) CardSize(OverviewCard card)
    {
        if (LayoutSizes.TryGetValue(card.Key, out var saved) && saved.Split('x') is [var c, var r]
            && int.TryParse(c, out var cols) && int.TryParse(r, out var rows))
            return (Math.Clamp(cols, 1, MaxCardCells), Math.Clamp(rows, 1, MaxCardCells));
        return card.DefaultSize;
    }

    /// <summary>The user resized a card (back to its default size: forgets it).</summary>
    public void ResizeCard(OverviewCard card, int columns, int rows)
    {
        columns = Math.Clamp(columns, 1, MaxCardCells);
        rows = Math.Clamp(rows, 1, MaxCardCells);
        SaveSize(card.Key, (columns, rows) == card.DefaultSize ? null : $"{columns}x{rows}");
    }

    /// <summary>The home-screen widget a card can become (dragged out of the overview on the phone); null: none yet.</summary>
    public WalletWidgetKind? WidgetFor(OverviewCard card) => _platform?.CanPinWidget != true ? null : card switch
    {
        MoneyCard or SpentCard or IncomeCard or NetCard or ToTagCard => WalletWidgetKind.Wallet,
        FundsLeftCard or FundCard => Funds is not null ? WalletWidgetKind.Funds : null,
        GoalCard g when g.Goal.IsSaving => WalletWidgetKind.Goal,
        BillCard => WalletWidgetKind.Bills,
        _ => null,
    };

    /// <summary>Puts the card on the home screen as its widget: the launcher asks, then places it.</summary>
    public void PinCard(OverviewCard card)
    {
        if (WidgetFor(card) is not { } kind || _platform is null) return;
        // Each goal or bill widget keeps the one it was made from.
        _platform.PinWidget(kind, card is GoalCard or BillCard ? card.Key : null);
        ShowToast("Chọn chỗ trên màn hình chính để đặt widget");
    }

    /// <summary>"Xếp theo đề xuất": every card by how much it matters now.</summary>
    public void SortOverviewBySuggestion()
    {
        SaveOrder(OverviewOrdering.Suggested(OverviewItems));
        RefreshOverview();
    }
}
