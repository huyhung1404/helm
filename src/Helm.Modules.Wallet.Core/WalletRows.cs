using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Modules.Wallet;

/// <summary>A category in a picker, with its icon and colour slot.</summary>
public sealed record CategoryChoice(string Id, string Name, string Icon, int Color);

/// <summary>A category chip in a form or the details: picked or not; a tap picks it.</summary>
public sealed partial class CategoryPick : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public CategoryPick(string id, string name, string icon, int color, Action<CategoryPick> pick)
    {
        Id = id;
        Name = name;
        Icon = icon;
        Color = color;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public string Id { get; }

    public string Name { get; }

    public string Icon { get; }

    public int Color { get; }

    /// <summary>Why the chip says more ("in Eating": another fund has the category this month); empty otherwise.</summary>
    public string Note { get; init; } = "";

    public bool HasNote => Note.Length > 0;

    public IRelayCommand PickCommand { get; }

    internal static List<CategoryPick> For(IEnumerable<CategoryInfo> categories, string? selected, Action<CategoryPick> pick) =>
        categories.Select(c => new CategoryPick(c.Id, c.Name, c.Icon, c.Color, pick) { IsSelected = c.Id == selected }).ToList();
}

/// <summary>A one-tap category button under a transaction to categorize.</summary>
public sealed class CategoryChip(string id, string name, string icon, int color, Action<string> pick)
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    public string Icon { get; } = icon;

    public int Color { get; } = color;

    public IRelayCommand PickCommand { get; } = new RelayCommand(() => pick(id));
}

/// <summary>A category's share of the month's money in (the list under "Money in by category").</summary>
public sealed record CategorySpendRow(string Name, string Icon, int Color, string AmountText, double Percent, string ShareText, string CountText);

/// <summary>One day of the month's transactions, newest day first.</summary>
public sealed record DayGroup(string Title, string TotalText, IReadOnlyList<TransactionRow> Rows);

/// <summary>An icon in the category look editor.</summary>
public sealed class IconChoice(string name, Action<string> pick)
{
    public string Name { get; } = name;

    public IRelayCommand PickCommand { get; } = new RelayCommand(() => pick(name));
}

/// <summary>A colour in the category look editor.</summary>
public sealed class ColorChoice(int slot, Action<int> pick)
{
    public int Color { get; } = slot;

    public IRelayCommand PickCommand { get; } = new RelayCommand(() => pick(slot));
}

/// <summary>A notification Helm could not read, on the settings page, to copy (and send in to fix the reader).</summary>
public sealed class UnreadRow(UnreadNotification notification, string when, Action<UnreadNotification> copy)
{
    public string When { get; } = when;

    public string Bank { get; } = notification.Bank;

    public string Title { get; } = notification.Title;

    public string Text { get; } = notification.Text;

    public IRelayCommand CopyCommand { get; } = new RelayCommand(() => copy(notification));
}

/// <summary>A category on the settings page: rename, hide, change its icon and colour, or delete (the user's own only).</summary>
public sealed partial class CategoryEditRow : ObservableObject
{
    private readonly WalletViewModel _owner;
    private bool _loading;

    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _isShown;
    [ObservableProperty] private string _icon;
    [ObservableProperty] private int _color;
    [ObservableProperty] private bool _isEditingLook;

    internal CategoryEditRow(WalletViewModel owner, CategoryInfo info)
    {
        _owner = owner;
        Id = info.Id;
        _loading = true;
        _name = info.Name;
        _isShown = !info.Hidden;
        _icon = info.Icon;
        _color = info.Color;
        _loading = false;
        IsBuiltIn = info.IsBuiltIn;
        KindText = WalletViewModel.KindName(info.Kind);
        IconChoices = WalletIcons.Choices.Select(n => new IconChoice(n, PickIcon)).ToList();
        ColorChoices = Enumerable.Range(1, WalletPalette.Slots).Select(s => new ColorChoice(s, PickColor)).ToList();
    }

    public string Id { get; }

    public bool IsBuiltIn { get; }

    public bool CanDelete => !IsBuiltIn;

    public string KindText { get; }

    public IReadOnlyList<IconChoice> IconChoices { get; }

    public IReadOnlyList<ColorChoice> ColorChoices { get; }

    partial void OnNameChanged(string value)
    {
        if (!_loading) _owner.RenameCategory(this, value);
    }

    partial void OnIsShownChanged(bool value)
    {
        if (!_loading) _owner.SetCategoryShown(Id, value);
    }

    [RelayCommand]
    private void ToggleLook() => IsEditingLook = !IsEditingLook;

    private void PickIcon(string icon)
    {
        Icon = icon;
        _owner.SetCategoryLook(Id, Icon, Color);
    }

    private void PickColor(int color)
    {
        Color = color;
        _owner.SetCategoryLook(Id, Icon, Color);
    }

    [RelayCommand]
    private Task DeleteAsync() => _owner.DeleteCategoryAsync(this);

    internal void Reset(CategoryInfo info)
    {
        _loading = true;
        Name = info.Name;
        IsShown = !info.Hidden;
        Icon = info.Icon;
        Color = info.Color;
        _loading = false;
    }
}

/// <summary>
/// A transaction on the Wallet page: one tap on a suggested category files it; a tap on the row opens its details (a
/// pop-up) to change its category (or make a new one), edit it, put it in the debt book, see the bank's notification,
/// or delete it.
/// </summary>
public sealed partial class TransactionRow : ObservableObject
{
    private readonly WalletViewModel _owner;
    private bool _loading;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _details = "";
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private bool _isIncome;
    [ObservableProperty] private bool _isCategorized;
    [ObservableProperty] private bool _isAuto;
    [ObservableProperty] private string _categoryName = "";
    [ObservableProperty] private string _categoryIcon = WalletIcons.Uncategorized;
    [ObservableProperty] private int _categoryColor;
    [ObservableProperty] private CategoryChoice? _selectedChoice;
    [ObservableProperty] private string _balanceText = "";
    [ObservableProperty] private string _originalText = "";
    [ObservableProperty] private string _newCategoryName = "";

    /// <summary>"Spending · Saturday 24 October · 20:05", the details' line under the amount.</summary>
    [ObservableProperty] private string _whenText = "";

    /// <summary>"Techcombank ·· 1234", "Cash"; the details' account line.</summary>
    [ObservableProperty] private string _accountText = "";

    // The editor
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editAmount = "";
    [ObservableProperty] private bool _editIsIncome;
    [ObservableProperty] private string _editDescription = "";
    [ObservableProperty] private DateTime? _editDate;
    [ObservableProperty] private TimeSpan? _editTime;
    [ObservableProperty] private string _editTimeText = "";
    [ObservableProperty] private string _editNote = "";
    private bool _syncingTime;

    // The debt book: this transaction's money lent, borrowed or paid back
    [ObservableProperty] private bool _isDebtFormOpen;
    [ObservableProperty] private string _debtPerson = "";
    [ObservableProperty] private int _debtKindIndex;
    [ObservableProperty] private string _debtNote = "";
    [ObservableProperty] private string _debtText = "";
    [ObservableProperty] private bool _canBeDebt;
    private string? _debtKey;

    public static IReadOnlyList<string> DebtKindNames => DebtFormat.KindNames;

    /// <summary>Names already in the debt book, for the person box.</summary>
    public ObservableCollection<string> DebtNames { get; } = [];

    /// <summary>The transaction is in the debt book ("Lent to Nam").</summary>
    public bool IsDebt => DebtText.Length > 0;

    partial void OnDebtTextChanged(string value)
    {
        OnPropertyChanged(nameof(IsDebt));
        OnPropertyChanged(nameof(IsLinked));
    }

    // A split session or a credit: "Ứng trước · Nhậu 2/12", "Trả kỳ 5 · Vay mua xe"
    [ObservableProperty] private string _linkText = "";
    [ObservableProperty] private bool _canSplit;
    [ObservableProperty] private bool _canRepay;
    [ObservableProperty] private bool _canPayCredit;

    /// <summary>Money that came in which Helm thinks pays a session back: "Nam · Nhậu 2/12" (one tap files it).</summary>
    [ObservableProperty] private string _repayGuessText = "";

    internal RepayChoice? RepayGuess { get; private set; }

    public string? SplitId { get; private set; }

    public string? CreditId { get; private set; }

    public bool HasLink => LinkText.Length > 0;

    public bool HasRepayGuess => RepayGuessText.Length > 0;

    /// <summary>In the debt book, a session or a credit: its category is set there, not picked.</summary>
    public bool IsLinked => IsDebt || HasLink;

    partial void OnLinkTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasLink));
        OnPropertyChanged(nameof(IsLinked));
    }

    partial void OnRepayGuessTextChanged(string value) => OnPropertyChanged(nameof(HasRepayGuess));

    /// <summary>"Mua bằng SPayLater, trả góp 6 kỳ": a purchase on a card or a pay-later (it keeps its category).</summary>
    [ObservableProperty] private string _purchaseText = "";
    [ObservableProperty] private bool _canInstalments;
    [ObservableProperty] private bool _hasPlan;

    public bool HasPurchase => PurchaseText.Length > 0;

    partial void OnPurchaseTextChanged(string value) => OnPropertyChanged(nameof(HasPurchase));

    internal void SetPurchase(string text, bool canInstalments, bool hasPlan)
    {
        PurchaseText = text;
        CanInstalments = canInstalments;
        HasPlan = hasPlan;
    }

    [RelayCommand]
    private void Instalments() => _owner.RequestTransactionAction(this, "instalments");

    [RelayCommand]
    private void CancelInstalments() => _owner.CancelInstalmentsCommand.Execute(this);

    internal void SetLinks(string link, string? splitId, string? creditId, bool canSplit, bool canRepay, bool canPayCredit, RepayChoice? guess)
    {
        LinkText = link;
        SplitId = splitId;
        CreditId = creditId;
        CanSplit = canSplit;
        CanRepay = canRepay;
        CanPayCredit = canPayCredit;
        RepayGuess = guess;
        RepayGuessText = guess is null ? "" : $"{guess.Person} · {guess.Title.Split(" trả cho ").Last()}";
    }

    [RelayCommand]
    private void StartSplit() => _owner.RequestTransactionAction(this, "split");

    [RelayCommand]
    private void Repay() => _owner.RequestTransactionAction(this, "repay");

    [RelayCommand]
    private void PayCredit() => _owner.RequestTransactionAction(this, "credit");

    [RelayCommand]
    private void OpenLink() => _owner.RequestTransactionAction(this, "open-link");

    [RelayCommand]
    private void Unlink() => _owner.UnlinkTransactionCommand.Execute(this);

    /// <summary>Files money that came in as the guessed person paying the session back.</summary>
    [RelayCommand]
    private void ApplyRepayGuess()
    {
        if (RepayGuess is { } guess) _owner.Repay(this, guess);
    }

    internal void SetDebt(WalletDebt? debt, bool available)
    {
        DebtText = debt is null ? "" : DebtFormat.ForTransaction(debt);
        _debtKey = debt is null ? null : DebtLedger.Key(debt.Person);
        CanBeDebt = available && debt is null;
        if (!CanBeDebt) IsDebtFormOpen = false;
    }

    /// <summary>Opens the form that puts this money in the debt book; money out is most often lent, money in paid back.</summary>
    [RelayCommand]
    private void OpenDebtForm()
    {
        DebtPerson = "";
        DebtKindIndex = (int)(IsIncome ? DebtEntryKind.Repayment : DebtEntryKind.OwesMe);
        DebtNote = Transaction.Note.Length > 0 ? Transaction.Note : "";
        var names = _owner.DebtNames();
        if (!DebtNames.SequenceEqual(names))
        {
            DebtNames.Clear();
            foreach (var n in names) DebtNames.Add(n);
        }
        IsDebtFormOpen = true;
        _owner.OpenDebtForm(this);
    }

    [RelayCommand]
    private void CancelDebtForm()
    {
        IsDebtFormOpen = false;
        _owner.DismissPopupCommand.Execute(null);
    }

    /// <summary>What the chosen kind means, under the kind buttons.</summary>
    public string DebtKindHelp => (DebtEntryKind)Math.Clamp(DebtKindIndex, 0, 2) switch
    {
        DebtEntryKind.OwesMe => "Anh cho vay: cộng vào số họ nợ Anh.",
        DebtEntryKind.IOwe => "Anh đi vay: cộng vào số Anh nợ họ.",
        _ => "Tiền trả nợ: số dư nợ giảm dần về 0.",
    };

    partial void OnDebtKindIndexChanged(int value) => OnPropertyChanged(nameof(DebtKindHelp));

    [RelayCommand]
    private void PickDebtPerson(string? name)
    {
        if (name is { Length: > 0 }) DebtPerson = name;
    }

    [RelayCommand]
    private void SaveDebt()
    {
        var kind = (DebtEntryKind)Math.Clamp(DebtKindIndex, 0, DebtKindNames.Count - 1);
        if (!_owner.AddDebt(this, DebtPerson, kind, DebtNote)) return;
        IsDebtFormOpen = false;
        _owner.DismissPopupCommand.Execute(null);
    }

    /// <summary>Shows the person this transaction's money is with in the debt book.</summary>
    [RelayCommand]
    private void OpenDebt()
    {
        if (_debtKey is { } key) _owner.ShowPerson(key);
    }

    partial void OnEditTimeChanged(TimeSpan? value)
    {
        if (_syncingTime) return;
        _syncingTime = true;
        EditTimeText = value is { } t ? WalletText.FormatTime(t) : "";
        _syncingTime = false;
    }

    partial void OnEditTimeTextChanged(string value)
    {
        if (_syncingTime || !WalletText.TryParseTime(value, out var time)) return;
        _syncingTime = true;
        EditTime = time;
        _syncingTime = false;
    }

    internal TransactionRow(WalletViewModel owner, string id)
    {
        _owner = owner;
        Id = id;
    }

    public string Id { get; }

    internal WalletTransaction Transaction { get; private set; } = new();

    public bool IsSpending => !IsIncome;

    public bool HasBalance => BalanceText.Length > 0;

    public bool HasOriginal => OriginalText.Length > 0;

    public string Note => Transaction.Note;

    public bool HasNote => Transaction.Note.Length > 0;

    /// <summary>One-tap categories (only while it waits for one).</summary>
    public ObservableCollection<CategoryChip> Suggestions { get; } = [];

    /// <summary>Every category for this direction (the picker in the expanded row).</summary>
    public ObservableCollection<CategoryChoice> Choices { get; } = [];

    /// <summary>The same categories as chips in the details; the transaction's own is picked.</summary>
    public ObservableCollection<CategoryPick> Picks { get; } = [];

    /// <summary>The editor's kind: 0 spending, 1 money in.</summary>
    public int EditKindIndex
    {
        get => EditIsIncome ? 1 : 0;
        set => EditIsIncome = value == 1;
    }

    partial void OnEditIsIncomeChanged(bool value) => OnPropertyChanged(nameof(EditKindIndex));

    internal void Update(WalletTransaction t, string title, string details, CategoryInfo? category, IReadOnlyList<CategoryInfo> choices)
    {
        _loading = true;
        Transaction = t;
        Title = title;
        Details = details;
        AmountText = WalletFormat.Signed(t.Amount);
        IsIncome = t.Amount > 0;
        IsCategorized = t.IsCategorized;
        IsAuto = t.AutoCategorized;
        CategoryName = category?.Name ?? (t.IsCategorized ? "Danh mục đã xoá" : "");
        CategoryIcon = category?.Icon ?? WalletIcons.Uncategorized;
        CategoryColor = category?.Color ?? 0;
        BalanceText = t.Balance is { } b ? $"Số dư sau: {WalletFormat.Money(b)}" : "";
        OriginalText = t.Original;
        var list = choices.Select(c => new CategoryChoice(c.Id, c.Name, c.Icon, c.Color)).ToList();
        if (!Choices.SequenceEqual(list))
        {
            Choices.Clear();
            foreach (var c in list) Choices.Add(c);
        }
        SelectedChoice = t.CategoryId is { } id ? Choices.FirstOrDefault(c => c.Id == id) : null;
        var visible = choices.Where(c => !c.Hidden || c.Id == t.CategoryId).ToList();
        if (Picks.Count != visible.Count || !Picks.Select(p => (p.Id, p.Name, p.Icon, p.Color)).SequenceEqual(visible.Select(c => (c.Id, c.Name, c.Icon, c.Color))))
        {
            Picks.Clear();
            foreach (var p in CategoryPick.For(visible, t.CategoryId, PickChip)) Picks.Add(p);
        }
        else
        {
            foreach (var p in Picks) p.IsSelected = p.Id == t.CategoryId;
        }
        _loading = false;
        OnPropertyChanged(nameof(IsSpending));
        OnPropertyChanged(nameof(HasBalance));
        OnPropertyChanged(nameof(HasOriginal));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
    }

    internal void SetSuggestions(IReadOnlyList<CategoryInfo> suggestions)
    {
        var same = Suggestions.Count == suggestions.Count
            && Suggestions.Zip(suggestions).All(p => p.First.Id == p.Second.Id && p.First.Name == p.Second.Name && p.First.Icon == p.Second.Icon && p.First.Color == p.Second.Color);
        if (same) return;
        Suggestions.Clear();
        foreach (var s in suggestions) Suggestions.Add(new CategoryChip(s.Id, s.Name, s.Icon, s.Color, Pick));
    }

    private void Pick(string categoryId) => _owner.Categorize(this, categoryId);

    private void PickChip(CategoryPick pick)
    {
        if (pick.Id != Transaction.CategoryId) _owner.Categorize(this, pick.Id);
    }

    partial void OnSelectedChoiceChanged(CategoryChoice? value)
    {
        if (!_loading && value is not null && value.Id != Transaction.CategoryId) _owner.Categorize(this, value.Id);
    }

    /// <summary>Opens the details pop-up.</summary>
    [RelayCommand]
    private void Open() => _owner.OpenDetails(this);

    [RelayCommand]
    private void Uncategorize() => _owner.Categorize(this, null);

    /// <summary>A new category, for this transaction's direction, and this transaction goes in it.</summary>
    [RelayCommand]
    private void CreateCategory()
    {
        if (_owner.CreateCategoryFor(this, NewCategoryName)) NewCategoryName = "";
    }

    [RelayCommand]
    private void BeginEdit()
    {
        EditAmount = WalletFormat.Money(Transaction.Amount).Replace(" " + WalletFormat.Currency, "");
        EditIsIncome = Transaction.Amount > 0;
        EditDescription = Transaction.Description;
        EditDate = _owner.LocalDate(Transaction.OccurredAt);
        var time = _owner.LocalTime(Transaction.OccurredAt);
        EditTime = new TimeSpan(time.Hours, time.Minutes, 0);
        EditNote = Transaction.Note;
        IsEditing = true;
        _owner.OpenEdit(this);
    }

    [RelayCommand]
    private void CancelEdit() => _owner.DismissPopupCommand.Execute(null);

    [RelayCommand]
    private void SaveEdit()
    {
        if (!_owner.SaveEdit(this)) return;
        IsEditing = false;
        _owner.DismissPopupCommand.Execute(null);
    }

    [RelayCommand]
    private Task DeleteAsync() => _owner.DeleteAsync(this);

    [RelayCommand]
    private void CopyOriginal() => _owner.CopyText(OriginalText);
}
