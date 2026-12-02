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
}

/// <summary>What was spent this month, with the days as small columns.</summary>
public sealed class SpentCard(WalletViewModel wallet) : OverviewCard("spent")
{
    public override (int Columns, int Rows) DefaultSize => (2, 2);

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Money in this month against what went out.</summary>
public sealed class IncomeCard(WalletViewModel wallet) : OverviewCard("income")
{
    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Money in less spent.</summary>
public sealed class NetCard(WalletViewModel wallet) : OverviewCard("net")
{
    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>What is left in all the funds together, as a ring.</summary>
public sealed class FundsLeftCard(WalletViewModel wallet) : OverviewCard("fundsleft")
{
    public override (int Columns, int Rows) DefaultSize => (1, 2);

    public WalletViewModel Wallet { get; } = wallet;
}

/// <summary>Transactions waiting for a category.</summary>
public sealed partial class ToTagCard(WalletViewModel wallet) : OverviewCard("totag")
{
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
    public FundRow Fund { get; } = fund;
}

/// <summary>One monthly bill.</summary>
public sealed class BillCard(BillRow bill) : OverviewCard("bill:" + bill.Id)
{
    public BillRow Bill { get; } = bill;
}

/// <summary>One savings goal.</summary>
public sealed class GoalCard(GoalRow goal) : OverviewCard("goal:" + goal.Id)
{
    public override (int Columns, int Rows) DefaultSize => (1, 2);

    public GoalRow Goal { get; } = goal;
}

/// <summary>The last card: add a bill, a fund or a goal.</summary>
public sealed class AddCard() : OverviewCard("add")
{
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

    internal static double ForGoal(GoalRow goal) => goal.IsReady ? 76 : 30 + goal.Share * 12;
}

// The overview's cards, built from what the page already shows (funds, bills, goals, the month).
public sealed partial class WalletViewModel
{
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
        if (Goals is { } g)
            foreach (var row in g.Rows)
            {
                var card = Card("goal:" + row.Id, () => new GoalCard(row));
                card.Score = OverviewOrdering.ForGoal(row);
                cards.Add(card);
            }
        cards.Add(_addCard);

        var (ordered, save) = OverviewOrdering.Arrange(cards, _settings.Current.OverviewOrder);
        if (save is not null) _settings.Update(s => s.OverviewOrder = [.. save]);
        if (!OverviewItems.SequenceEqual(ordered))
        {
            OverviewItems.Clear();
            foreach (var card in ordered) OverviewItems.Add(card);
        }
        foreach (var key in _cards.Keys.Where(k => !ordered.Any(c => c.Key == k)).ToList()) _cards.Remove(key);
        OverviewRefreshed?.Invoke();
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
        _settings.Update(s => s.OverviewOrder = [.. OverviewItems.Where(c => c.CanMove).Select(c => c.Key)]);
    }

    /// <summary>Biggest a card can be made: four cells wide (as wide as a PC's wall), four tall.</summary>
    public const int MaxCardCells = 4;

    /// <summary>The cells a card takes: the size the user gave it, else its default.</summary>
    public (int Columns, int Rows) CardSize(OverviewCard card)
    {
        if (_settings.Current.OverviewSizes.TryGetValue(card.Key, out var saved) && saved.Split('x') is [var c, var r]
            && int.TryParse(c, out var cols) && int.TryParse(r, out var rows))
            return (Math.Clamp(cols, 1, MaxCardCells), Math.Clamp(rows, 1, MaxCardCells));
        return card.DefaultSize;
    }

    /// <summary>The user resized a card (back to its default size: forgets it).</summary>
    public void ResizeCard(OverviewCard card, int columns, int rows)
    {
        columns = Math.Clamp(columns, 1, MaxCardCells);
        rows = Math.Clamp(rows, 1, MaxCardCells);
        _settings.Update(s =>
        {
            if ((columns, rows) == card.DefaultSize) s.OverviewSizes.Remove(card.Key);
            else s.OverviewSizes[card.Key] = $"{columns}x{rows}";
        });
    }

    /// <summary>The home-screen widget a card can become (dragged out of the overview on the phone); null: none yet.</summary>
    public WalletWidgetKind? WidgetFor(OverviewCard card) => _platform?.CanPinWidget != true ? null : card switch
    {
        SpentCard or IncomeCard or NetCard or ToTagCard => WalletWidgetKind.Wallet,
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
        _settings.Update(s => s.OverviewOrder = [.. OverviewOrdering.Suggested(OverviewItems)]);
        RefreshOverview();
    }
}
