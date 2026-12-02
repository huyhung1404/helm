using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Modules.Wallet;

// The overview (the cards that open the details), the floating add's quick sheet and the stock-take.
public sealed partial class WalletViewModel
{
    // ---- The month as numbers for the charts ----------------------------------------------------------------------

    [ObservableProperty] private double _spentAmount;
    [ObservableProperty] private double _incomeAmount;
    [ObservableProperty] private double _netAmount;
    [ObservableProperty] private double _previousSpentAmount;

    /// <summary>The longest of the month card's bars: they share one scale.</summary>
    [ObservableProperty] private double _flowMaxAmount;

    /// <summary>"tháng 10: 8,2tr" under the month card's bars.</summary>
    [ObservableProperty] private string _previousSpentText = "";

    private void RefreshFlow(MonthSummary summary)
    {
        SpentAmount = (double)summary.Spent;
        IncomeAmount = (double)summary.Income;
        NetAmount = (double)summary.Net;
        var previous = IsCurrentMonth ? summary.PreviousSpentSameDay : summary.PreviousSpent;
        PreviousSpentAmount = (double)previous;
        FlowMaxAmount = (double)Math.Max(Math.Max(summary.Spent, summary.Income), previous);
        PreviousSpentText = previous > 0 ? $"Tháng {summary.Month.AddMonths(-1).Month}{(IsCurrentMonth ? " tới hôm nay" : "")}: {WalletFormat.Compact(previous)}" : "";
    }

    // ---- The stock-take -------------------------------------------------------------------------------------------

    /// <summary>The Kiểm kê tab; null where the app has no stock-takes (tests).</summary>
    public ChecksViewModel? Checks { get; private set; }

    public bool HasChecks => Checks is not null;

    // ---- The floating add's sheet ---------------------------------------------------------------------------------

    /// <summary>The sheet adds money in (the amount's sign follows it).</summary>
    [ObservableProperty] private bool _quickIsIncome;

    /// <summary>0 today, 1 yesterday, 2 the day before.</summary>
    [ObservableProperty] private int _quickDaysAgo;

    /// <summary>The category picked in the sheet; null: the one the description always had (or to categorize).</summary>
    private string? _quickCategoryId;

    /// <summary>The categories used most lately, for one tap in the sheet.</summary>
    public ObservableCollection<CategoryPick> QuickPicks { get; } = [];

    partial void OnQuickIsIncomeChanged(bool value)
    {
        _quickCategoryId = null;
        RefreshQuickPicks();
        OnPropertyChanged(nameof(QuickHint));
    }

    public bool QuickIsToday => QuickDaysAgo == 0;
    public bool QuickIsYesterday => QuickDaysAgo == 1;
    public bool QuickIsTwoDaysAgo => QuickDaysAgo == 2;

    partial void OnQuickDaysAgoChanged(int value)
    {
        OnPropertyChanged(nameof(QuickIsToday));
        OnPropertyChanged(nameof(QuickIsYesterday));
        OnPropertyChanged(nameof(QuickIsTwoDaysAgo));
    }

    [RelayCommand]
    private void QuickDay(string days)
    {
        if (int.TryParse(days, out var n)) QuickDaysAgo = Math.Clamp(n, 0, 6);
    }

    /// <summary>The floating add opens with nothing picked.</summary>
    public void ResetQuick()
    {
        QuickText = "";
        QuickIsIncome = false;
        QuickDaysAgo = 0;
        _quickCategoryId = null;
        RefreshQuickPicks();
    }

    private void PickQuick(CategoryPick pick)
    {
        var on = !pick.IsSelected;
        foreach (var p in QuickPicks) p.IsSelected = on && p == pick;
        _quickCategoryId = on ? pick.Id : null;
        OnPropertyChanged(nameof(QuickHint));
    }

    /// <summary>The eight categories of this kind used most in the last 90 days, then the rest by name.</summary>
    private void RefreshQuickPicks()
    {
        var sign = QuickIsIncome ? 1m : -1m;
        var since = _store.Now.AddDays(-90);
        var uses = _store.Transactions().Select(t => t.Value).Where(t => t.OccurredAt >= since && t.CategoryId is not null && Math.Sign(t.Amount) == Math.Sign(sign))
            .GroupBy(t => t.CategoryId!).ToDictionary(g => g.Key, g => g.Count());
        var fitting = Categories().Where(c => c.Fits(sign) && !c.Hidden && c.Kind != CategoryKind.Transfer)
            .OrderByDescending(c => uses.GetValueOrDefault(c.Id)).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Take(8).ToList();
        QuickPicks.Clear();
        foreach (var p in CategoryPick.For(fitting, _quickCategoryId, PickQuick)) QuickPicks.Add(p);
    }

    /// <summary>The amount the quick add saves, signed by the sheet's Chi / Thu switch ("+2tr" is money in either way).</summary>
    private decimal QuickSigned(decimal amount) => QuickIsIncome ? Math.Abs(amount) : amount;

    private string? QuickCategory(string description, decimal amount) => _quickCategoryId ?? _store.SureCategory(description, amount);

    private DateTimeOffset QuickWhen => QuickDaysAgo == 0 ? _store.Now : _store.Now.AddDays(-QuickDaysAgo);
}
