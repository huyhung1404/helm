using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Modules.Wallet;

/// <summary>A line of a card's or pay-later's bill ("Tai nghe · kỳ 2/6", "330,000 ₫", "gồm phí 30,000 ₫").</summary>
public sealed record BillLineRow(string Title, string AmountText, string Detail);

/// <summary>A purchase being paid in instalments ("Tai nghe · đã tính 2/6 kỳ · còn 1tr").</summary>
public sealed record PlanRow(string Title, string Detail);

/// <summary>One instalment in a loan's schedule, as its sheet lists it.</summary>
public sealed record LoanPeriodRow(string NumberText, string DueText, string AmountText, string Detail, bool Paid, bool IsNext);

/// <summary>A credit card, a loan or a pay-later on the Tín dụng tab and its overview card.</summary>
public sealed partial class CreditRow : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _kindText = "";

    /// <summary>"Còn nợ 12,4tr ₫" (a card: owed; a loan: principal left).</summary>
    [ObservableProperty] private string _owedText = "";
    [ObservableProperty] private string _owedShort = "";

    /// <summary>"Kỳ 5/12 · 1.08tr ₫ hạn 05/01", "Hoá đơn 25/11: còn trả 1tr ₫ trước 10/12".</summary>
    [ObservableProperty] private string _nextText = "";

    /// <summary>A loan: the principal paid back; a card: the limit used. 0–1.</summary>
    [ObservableProperty] private double _share;
    [ObservableProperty] private string _shareText = "";

    /// <summary>Due within three days, or late.</summary>
    [ObservableProperty] private bool _isDueSoon;
    [ObservableProperty] private bool _isLate;
    [ObservableProperty] private bool _isClosed;

    /// <summary>Under the title on its sheet: the rate, the method, the real rate of a flat loan; a card's days.</summary>
    [ObservableProperty] private string _termsText = "";

    /// <summary>A flat loan's real yearly rate, when it is far above the one advertised; empty otherwise.</summary>
    [ObservableProperty] private string _warningText = "";

    /// <summary>"Hoá đơn 25/11 · 2,350,000 ₫".</summary>
    [ObservableProperty] private string _billTitle = "";

    /// <summary>"Kỳ sau (25/12), tới giờ: 1,200,000 ₫".</summary>
    [ObservableProperty] private string _nextBillText = "";

    internal CreditRow(string id, AccountFace face)
    {
        Id = id;
        Face = face;
    }

    public string Id { get; }

    public AccountFace Face { get; }

    public bool IsCard => Kind == CreditKind.Card;

    public bool IsLoan => Kind == CreditKind.Loan;

    /// <summary>A card or a pay-later: a bill a month.</summary>
    public bool IsRevolving => Kind != CreditKind.Loan;

    internal CreditKind Kind { get; set; }

    internal DateOnly? NextDue { get; set; }

    public bool HasWarning => WarningText.Length > 0;

    partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(HasWarning));

    public ObservableCollection<LoanPeriodRow> Schedule { get; } = [];

    public ObservableCollection<BillLineRow> BillLines { get; } = [];

    public ObservableCollection<PlanRow> Plans { get; } = [];

    public bool HasBillLines => BillLines.Count > 0;

    public bool HasPlans => Plans.Count > 0;

    internal void Changed()
    {
        OnPropertyChanged(nameof(IsRevolving));
        OnPropertyChanged(nameof(IsLoan));
        OnPropertyChanged(nameof(IsCard));
        OnPropertyChanged(nameof(HasBillLines));
        OnPropertyChanged(nameof(HasPlans));
    }
}

/// <summary>One person in a split session: their part and what they paid back.</summary>
public sealed record SplitPersonRow(string Name, string ShareText, string PaidText, bool HasPaid);

/// <summary>An open (or closed) split session, on its overview card and sheet.</summary>
public sealed partial class SplitRow : ObservableObject
{
    [ObservableProperty] private string _name = "";

    /// <summary>"2/4 người đã trả · còn chờ 800k ₫".</summary>
    [ObservableProperty] private string _statusText = "";

    /// <summary>"Anh ứng 2tr ₫ · đã thu về 800k ₫".</summary>
    [ObservableProperty] private string _moneyText = "";

    /// <summary>Under "Đóng phiên": "Anh chi 1,200,000 ₫ (Ăn uống), ai chưa trả Anh bao".</summary>
    [ObservableProperty] private string _closeText = "";
    [ObservableProperty] private double _share;
    [ObservableProperty] private bool _isOpen;

    internal SplitRow(string id) => Id = id;

    public string Id { get; }

    public ObservableCollection<SplitPersonRow> People { get; } = [];
}

/// <summary>A person typed in the split form, with their part.</summary>
public sealed partial class SplitEntry(SplitForm form) : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _shareText = "";

    partial void OnShareTextChanged(string value) => form.Totals();

    [RelayCommand]
    private void Remove() => form.Remove(this);
}

/// <summary>Who shares money the user paid (a new session from a transaction, or an open one edited).</summary>
public sealed partial class SplitForm : ObservableObject
{
    private readonly WalletViewModel _owner;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _newPerson = "";
    [ObservableProperty] private string _mineText = "";
    [ObservableProperty] private string _problem = "";
    [ObservableProperty] private CategoryChoice? _category;

    internal SplitForm(WalletViewModel owner, string transactionId, decimal total, string name, string? splitId)
    {
        _owner = owner;
        TransactionId = transactionId;
        Total = total;
        Name = name;
        SplitId = splitId;
    }

    internal string TransactionId { get; }

    internal string? SplitId { get; }

    public decimal Total { get; }

    public string TotalText => WalletFormat.Money(Total);

    public bool IsNew => SplitId is null;

    public ObservableCollection<SplitEntry> People { get; } = [];

    public ObservableCollection<CategoryChoice> Categories { get; } = [];

    /// <summary>Open sessions this payment can join instead (the taxi after the dinner).</summary>
    public ObservableCollection<SplitRow> Open { get; } = [];

    public bool HasOpen => Open.Count > 0;

    public bool HasProblem => Problem.Length > 0;

    partial void OnProblemChanged(string value) => OnPropertyChanged(nameof(HasProblem));

    [RelayCommand]
    private void AddPerson()
    {
        foreach (var name in NewPerson.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            People.Add(new SplitEntry(this) { Name = name });
        NewPerson = "";
        Evenly();
    }

    /// <summary>Everyone the same part, the user too.</summary>
    [RelayCommand]
    private void Evenly()
    {
        var shares = SplitBook.Evenly(Total, People.Select(p => p.Name));
        foreach (var p in People)
            if (shares.FirstOrDefault(s => DebtLedger.Key(s.Name) == DebtLedger.Key(p.Name)) is { } s) p.ShareText = WalletText.FormatAmountInput(s.Share);
        Totals();
    }

    internal void Remove(SplitEntry entry)
    {
        People.Remove(entry);
        Totals();
    }

    internal void Totals()
    {
        var others = People.Sum(p => WalletText.TryParseAmount(p.ShareText, out var a) ? a : 0);
        var mine = Total - others;
        MineText = mine < 0 ? $"Phần mọi người nhiều hơn {WalletFormat.Money(Total)}" : $"Phần Anh: {WalletFormat.Money(mine)}";
    }

    internal IReadOnlyList<SplitPerson> Shares() =>
        [.. People.Where(p => p.Name.Trim().Length > 0).Select(p => new SplitPerson { Name = p.Name, Share = WalletText.TryParseAmount(p.ShareText, out var a) ? a : 0 })];

    [RelayCommand]
    private void Save() => _owner.SaveSplit(this);

    [RelayCommand]
    private void Join(SplitRow? row)
    {
        if (row is not null) _owner.JoinSplit(this, row);
    }
}

/// <summary>Money that came in: which session and who it pays back (the best guess first).</summary>
public sealed record RepayChoice(string SplitId, string Person, string Title, string Detail, bool Guessed);

/// <summary>A credit an outgoing transaction can pay (its next due amount beside it).</summary>
public sealed record CreditChoice(string CreditId, AccountFace Face, string Title, string Detail);

/// <summary>A credit card, a loan or a pay-later being added or edited.</summary>
public sealed partial class CreditForm : ObservableObject
{
    private readonly WalletViewModel _owner;

    [ObservableProperty] private int _kindIndex;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _lender = "";
    [ObservableProperty] private string _problem = "";
    // A card or a pay-later
    [ObservableProperty] private string _cardDigits = "";
    [ObservableProperty] private string _limitText = "";
    [ObservableProperty] private string _statementDayText = "";
    [ObservableProperty] private string _dueDayText = "";
    [ObservableProperty] private string _owedText = "";

    /// <summary>A pay-later's word for the quick add ("spl").</summary>
    [ObservableProperty] private string _keyword = "spl";

    /// <summary>The fee per instalment, percent of the purchase ("2.95").</summary>
    [ObservableProperty] private string _feeRateText = "";
    // A loan
    [ObservableProperty] private string _principalText = "";
    [ObservableProperty] private string _rateText = "";
    [ObservableProperty] private string _monthsText = "";
    [ObservableProperty] private int _methodIndex;
    [ObservableProperty] private DateTime? _firstDue;
    [ObservableProperty] private string _paidBeforeText = "";
    [ObservableProperty] private string _previewText = "";

    internal CreditForm(WalletViewModel owner, string? id)
    {
        _owner = owner;
        Id = id;
    }

    internal string? Id { get; }

    public bool IsNew => Id is null;

    public static IReadOnlyList<string> KindNames { get; } = ["Thẻ tín dụng", "Vay trả góp", "Trả sau"];

    public static IReadOnlyList<string> MethodNames { get; } = ["Dư nợ giảm dần", "Gốc đều", "Lãi phẳng"];

    public bool IsCard => KindIndex == 0;

    public bool IsLoan => KindIndex == 1;

    public bool IsPayLater => KindIndex == 2;

    /// <summary>A card or a pay-later: limit, bill days, instalment fee.</summary>
    public bool IsRevolving => KindIndex != 1;

    public bool HasProblem => Problem.Length > 0;

    public string MethodHelp => MethodIndex switch
    {
        0 => "Ngân hàng: trả đều mỗi tháng, lãi tính trên số còn nợ.",
        1 => "Gốc trả đều, lãi tính trên số còn nợ: tháng đầu nhiều nhất.",
        _ => "Công ty tài chính, mua trả góp: lãi tính trên cả khoản vay ban đầu, mọi tháng.",
    };

    partial void OnKindIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsCard));
        OnPropertyChanged(nameof(IsLoan));
        OnPropertyChanged(nameof(IsPayLater));
        OnPropertyChanged(nameof(IsRevolving));
        if (value == 2 && FeeRateText.Length == 0) FeeRateText = "2.95";
        if (value == 2 && Name.Length == 0) Name = "SPayLater";
        if (value == 2 && Lender.Length == 0) Lender = "Shopee";
        Preview();
    }

    partial void OnProblemChanged(string value) => OnPropertyChanged(nameof(HasProblem));

    partial void OnMethodIndexChanged(int value)
    {
        OnPropertyChanged(nameof(MethodHelp));
        Preview();
    }

    partial void OnPrincipalTextChanged(string value) => Preview();

    partial void OnRateTextChanged(string value) => Preview();

    partial void OnMonthsTextChanged(string value) => Preview();

    internal void Load(WalletCredit c)
    {
        KindIndex = (int)c.Kind;
        Name = c.Name;
        Lender = c.Lender;
        CardDigits = c.CardDigits;
        LimitText = c.Limit > 0 ? WalletText.FormatAmountInput(c.Limit) : "";
        StatementDayText = c.StatementDay > 0 ? c.StatementDay.ToString(CultureInfo.InvariantCulture) : "";
        DueDayText = c.DueDay > 0 ? c.DueDay.ToString(CultureInfo.InvariantCulture) : "";
        OwedText = c.OpeningOwed > 0 ? WalletText.FormatAmountInput(c.OpeningOwed) : "";
        PrincipalText = c.Principal > 0 ? WalletText.FormatAmountInput(c.Principal) : "";
        RateText = c.AnnualRate > 0 ? c.AnnualRate.ToString("0.##", CultureInfo.InvariantCulture) : "";
        MonthsText = c.Months > 0 ? c.Months.ToString(CultureInfo.InvariantCulture) : "";
        MethodIndex = (int)c.Method;
        FirstDue = c.FirstDue == default ? null : c.FirstDue.ToDateTime(TimeOnly.MinValue);
        PaidBeforeText = c.PaidBefore > 0 ? c.PaidBefore.ToString(CultureInfo.InvariantCulture) : "";
        Keyword = c.Keyword;
        FeeRateText = c.FeeRate > 0 ? c.FeeRate.ToString("0.##", CultureInfo.InvariantCulture) : "";
    }

    /// <summary>What was typed, as a credit; throws with what is missing.</summary>
    internal WalletCredit Read()
    {
        static int Int(string text) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static decimal Money(string text) => WalletText.TryParseAmount(text, out var v) ? v : 0;
        if (IsRevolving)
            return new WalletCredit
            {
                Kind = IsPayLater ? CreditKind.PayLater : CreditKind.Card, Name = Name, Lender = Lender, CardDigits = IsCard ? CardDigits : "",
                Limit = Money(LimitText), StatementDay = Int(StatementDayText), DueDay = Int(DueDayText), OpeningOwed = Money(OwedText),
                Keyword = IsPayLater ? Keyword : "", FeeRate = Percent(FeeRateText),
            };
        return new WalletCredit
        {
            Kind = CreditKind.Loan, Name = Name, Lender = Lender, Principal = Money(PrincipalText), AnnualRate = Rate(), Months = Int(MonthsText),
            Method = (LoanMethod)Math.Clamp(MethodIndex, 0, 2), FirstDue = FirstDue is { } d ? DateOnly.FromDateTime(d) : default, PaidBefore = Int(PaidBeforeText),
        };
    }

    private decimal Rate() => Percent(RateText);

    private static decimal Percent(string text) =>
        decimal.TryParse(text.Trim().Replace(',', '.').TrimEnd('%'), NumberStyles.Number, CultureInfo.InvariantCulture, out var r) ? r : 0;

    /// <summary>The first instalment and the real rate, while the loan is typed.</summary>
    private void Preview()
    {
        if (!IsLoan)
        {
            PreviewText = "";
            return;
        }
        var loan = Read() with { FirstDue = new DateOnly(2000, 1, 1) };
        if (loan.Principal <= 0 || loan.Months <= 0)
        {
            PreviewText = "";
            return;
        }
        var plan = LoanMath.Schedule(loan);
        var real = LoanMath.EffectiveRate(loan) * 100;
        var first = plan.FirstOrDefault();
        PreviewText = first is null ? "" : $"Kỳ đầu {WalletFormat.Money(first.Amount)} · tổng lãi {WalletFormat.Money(plan.Sum(p => p.Interest))}"
            + (loan.Method == LoanMethod.Flat ? $" · lãi thật ≈ {real:0.#}%/năm" : "");
    }

    [RelayCommand]
    private void Save() => _owner.SaveCredit(this);
}

// Credits (cards, loans, pay-later) and split sessions on the Wallet page: the Tín dụng tab, the overview's cards, and
// what a transaction's sheet offers (paid for friends, paid back, pays a credit, instalments).
public sealed partial class WalletViewModel
{
    private readonly SplitBook? _splitBook;
    private readonly CreditBook? _creditBook;
    private readonly Dictionary<string, CreditRow> _creditRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SplitRow> _splitRows = new(StringComparer.Ordinal);

    [ObservableProperty] private SplitForm? _splitForm;
    [ObservableProperty] private CreditForm? _creditForm;

    public bool HasCredits => _creditBook is not null;

    public bool HasSplits => _splitBook is not null;

    public SplitBook? SplitBook => _splitBook;

    public CreditBook? CreditBook => _creditBook;

    /// <summary>The credits, open first (the Tín dụng tab and the overview).</summary>
    public ObservableCollection<CreditRow> Credits { get; } = [];

    /// <summary>The split sessions still open (each has an overview card).</summary>
    public ObservableCollection<SplitRow> OpenSplits { get; } = [];

    public bool HasNoCredits => Credits.Count == 0;

    /// <summary>"Tổng dư nợ 24,5tr ₫ · 3 khoản", over the Tín dụng tab.</summary>
    [ObservableProperty] private string _creditsSummary = "";

    /// <summary>The transaction sheet asks the page to open one of these: "split", "repay", "credit", "instalments", "open-link".</summary>
    public event Action<TransactionRow, string>? TransactionAction;

    internal void RequestTransactionAction(TransactionRow row, string action) => TransactionAction?.Invoke(row, action);

    private void RefreshCredits()
    {
        if (_creditBook is null) return;
        var rows = new List<CreditRow>();
        var today = WalletFormat.LocalDay(_store.Now, _zone);
        decimal owed = 0;
        foreach (var item in _creditBook.All())
        {
            var c = item.Value;
            if (!_creditRows.TryGetValue(item.Id, out var row))
                _creditRows[item.Id] = row = new CreditRow(item.Id, Faces.OfCredit(item.Id, c.Lender.Length > 0 ? c.Lender : c.Name, c.Name));
            ShowCredit(row, c, today);
            if (c.IsOpen) owed += c.IsRevolving ? _creditBook.Card(c, item.Id, _zone).Owed : _creditBook.Loan(c).Left;
            rows.Add(row);
        }
        Fill(Credits, rows);
        var open = rows.Count(r => !r.IsClosed);
        CreditsSummary = open == 0 ? "Chưa có khoản nào" : $"Tổng dư nợ {WalletFormat.Money(owed)} · {open} khoản";
        OnPropertyChanged(nameof(HasNoCredits));
    }

    private void ShowCredit(CreditRow row, WalletCredit c, DateOnly today)
    {
        var culture = CultureInfo.CurrentCulture;
        row.Kind = c.Kind;
        row.Name = c.Name;
        row.IsClosed = !c.IsOpen;
        row.Schedule.Clear();
        row.BillLines.Clear();
        row.Plans.Clear();
        if (c.IsRevolving)
        {
            var s = _creditBook!.Card(c, row.Id, _zone);
            var kind = c.Kind == CreditKind.PayLater ? "Trả sau" : "Thẻ tín dụng";
            row.KindText = c.Lender.Length > 0 ? $"{kind} · {c.Lender}" : kind;
            row.OwedText = $"Còn nợ {WalletFormat.Money(s.Owed)}";
            row.OwedShort = WalletFormat.Compact(s.Owed);
            row.Share = s.Used;
            row.ShareText = c.Limit > 0 ? $"Đã dùng {s.Used:P0} hạn mức {WalletFormat.Compact(c.Limit)}" : "";
            row.NextText = s is { StillDue: > 0, DueDate: { } due }
                ? $"Hoá đơn {s.StatementDate:dd/MM}: còn trả {WalletFormat.Compact(s.StillDue)} trước {due:dd/MM}"
                : s.Statement > 0 ? $"Đã trả hết hoá đơn {s.StatementDate:dd/MM}" : "Không có gì phải trả";
            row.NextDue = s.StillDue > 0 ? s.DueDate : null;
            row.TermsText = $"Chốt hoá đơn ngày {c.StatementDay}, hạn trả ngày {c.DueDay}"
                + (c.CardDigits.Length > 0 ? $" · thẻ ··{c.CardDigits}" : "")
                + (c.Keyword.Length > 0 ? $" · gõ nhanh \"{c.Keyword}\"" : "")
                + (c.FeeRate > 0 ? $" · phí trả góp {c.FeeRate.ToString("0.##", culture)}%/kỳ" : "");
            row.WarningText = s.Used >= 0.7 ? "Đã dùng quá 70% hạn mức: điểm tín dụng có thể bị ảnh hưởng." : "";
            row.BillTitle = $"Hoá đơn {s.StatementDate:dd/MM} · {WalletFormat.Money(s.Statement)}";
            row.NextBillText = $"Kỳ sau ({s.NextStatementDate:dd/MM}), tới giờ: {WalletFormat.Money(s.NextBill)}";
            foreach (var line in s.Lines)
                row.BillLines.Add(new BillLineRow(line.Periods > 0 ? $"{line.Title} · kỳ {line.Instalment}/{line.Periods}" : line.Title,
                    WalletFormat.Money(line.Amount + line.Fee), line.Fee > 0 ? $"gồm phí {WalletFormat.Money(line.Fee)}" : ""));
            foreach (var plan in s.Plans)
            {
                var (part, fee) = plan.Plan.Instalment(1);
                row.Plans.Add(new PlanRow(plan.Title,
                    $"{WalletFormat.Compact(plan.Plan.Amount)} chia {plan.Plan.Periods} kỳ · {WalletFormat.Compact(part + fee)}/kỳ · đã tính {plan.Billed}/{plan.Plan.Periods} kỳ · còn {WalletFormat.Compact(plan.Left)}"));
            }
        }
        else
        {
            var s = _creditBook!.Loan(c);
            row.KindText = c.Lender.Length > 0 ? $"Vay trả góp · {c.Lender}" : "Vay trả góp";
            row.OwedText = $"Còn nợ {WalletFormat.Money(s.Left)}";
            row.OwedShort = WalletFormat.Compact(s.Left);
            row.Share = c.Principal <= 0 ? 0 : (double)Math.Clamp(1 - s.Left / c.Principal, 0, 1);
            row.ShareText = $"Đã trả {s.PaidCount}/{s.Months} kỳ";
            row.NextText = s.Next is { } n ? $"Kỳ {n.Number}: {WalletFormat.Compact(n.Amount)} hạn {n.Due:dd/MM}" : "Đã trả hết";
            row.NextDue = s.Next?.Due;
            var method = CreditForm.MethodNames[(int)c.Method].ToLower(culture);
            row.TermsText = $"{WalletFormat.Compact(c.Principal)} · {c.AnnualRate.ToString("0.##", culture)}%/năm {method} · {c.Months} tháng · lãi còn lại {WalletFormat.Compact(s.InterestLeft)}";
            row.WarningText = c.Method == LoanMethod.Flat && s.EffectiveRate * 100 > (double)c.AnnualRate + 2
                ? $"Lãi phẳng {c.AnnualRate.ToString("0.##", culture)}%/năm thật ra là khoảng {s.EffectiveRate * 100:0.#}%/năm trên số còn nợ."
                : "";
            foreach (var p in LoanMath.Schedule(c))
                row.Schedule.Add(new LoanPeriodRow($"Kỳ {p.Number}", p.Due.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), WalletFormat.Money(p.Amount),
                    $"gốc {WalletFormat.Compact(p.Principal)} · lãi {WalletFormat.Compact(p.Interest)} · còn {WalletFormat.Compact(p.BalanceAfter)}",
                    p.Paid, s.Next?.Number == p.Number));
        }
        row.Changed();
        var days = row.NextDue is { } d ? d.DayNumber - today.DayNumber : int.MaxValue;
        row.IsLate = c.IsOpen && days < 0;
        row.IsDueSoon = c.IsOpen && days is >= 0 and <= 3;
    }

    private void RefreshSplits()
    {
        if (_splitBook is null) return;
        var rows = new List<SplitRow>();
        foreach (var item in _splitBook.Open())
        {
            if (!_splitRows.TryGetValue(item.Id, out var row)) _splitRows[item.Id] = row = new SplitRow(item.Id);
            ShowSplit(row, item.Value);
            rows.Add(row);
        }
        Fill(OpenSplits, rows);
    }

    private void ShowSplit(SplitRow row, WalletSplit split)
    {
        var s = _splitBook!.Status(split);
        row.Name = split.Name;
        row.IsOpen = split.IsOpen;
        row.StatusText = s.Waiting > 0 ? $"{s.PeoplePaid}/{s.People} người đã trả · còn chờ {WalletFormat.Compact(s.Waiting)}" : "Mọi người đã trả đủ";
        row.MoneyText = $"Anh ứng {WalletFormat.Compact(s.PaidOut)} · đã thu về {WalletFormat.Compact(s.Back)}";
        var category = _store.Category(split.CategoryId)?.Name ?? "";
        row.CloseText = $"Anh chi {WalletFormat.Money(s.SpentIfClosed)}{(category.Length > 0 ? $" ({category})" : "")}" + (s.Waiting > 0 ? ", ai chưa trả Anh bao" : "");
        row.Share = s.PaidOut - s.Mine <= 0 ? 1 : (double)Math.Clamp(s.Back / (s.PaidOut - s.Mine), 0, 1);
        row.People.Clear();
        foreach (var p in split.People)
        {
            var back = split.RepaidBy(p.Name);
            row.People.Add(new SplitPersonRow(p.Name, WalletFormat.Money(p.Share), back > 0 ? $"đã trả {WalletFormat.Compact(back)}" : "chưa trả", back >= p.Share && p.Share > 0));
        }
    }

    /// <summary>The session's row for its sheet (open or closed).</summary>
    public SplitRow? SplitRowFor(string splitId)
    {
        if (_splitBook?.Get(splitId) is not { } split) return null;
        if (!_splitRows.TryGetValue(splitId, out var row)) _splitRows[splitId] = row = new SplitRow(splitId);
        ShowSplit(row, split);
        return row;
    }

    // ---- From a transaction ---------------------------------------------------------------------------------------

    /// <summary>The form that shares a payment with friends (a new session, or one it joins).</summary>
    public SplitForm? BeginSplit(TransactionRow row)
    {
        if (_splitBook is null || row.Transaction.Amount >= 0) return null;
        var form = new SplitForm(this, row.Id, -row.Transaction.Amount, row.Title, null);
        foreach (var c in Categories().Where(c => c.Kind == CategoryKind.Expense && !c.Hidden)) form.Categories.Add(new CategoryChoice(c.Id, c.Name, c.Icon, c.Color));
        form.Category = form.Categories.FirstOrDefault(c => c.Id == row.Transaction.CategoryId) ?? form.Categories.FirstOrDefault(c => c.Id == WalletCategories.Food);
        foreach (var s in OpenSplits) form.Open.Add(s);
        form.Totals();
        SplitForm = form;
        return form;
    }

    internal void SaveSplit(SplitForm form)
    {
        if (_splitBook is null) return;
        try
        {
            if (form.SplitId is { } id) _splitBook.Edit(id, form.Name, form.Category?.Id ?? WalletCategories.OtherExpense, form.Shares());
            else _splitBook.Start(form.TransactionId, form.Name, form.Category?.Id ?? WalletCategories.OtherExpense, form.Shares());
            SplitForm = null;
            ClosePopupCommand.Execute(null);
            ShowToast("Đã mở phiên chia tiền: khoản này chưa tính là chi cho tới khi Anh đóng phiên");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            form.Problem = Clean(ex.Message);
        }
    }

    internal void JoinSplit(SplitForm form, SplitRow row)
    {
        try
        {
            _splitBook?.AddPaid(row.Id, form.TransactionId);
            SplitForm = null;
            ClosePopupCommand.Execute(null);
            ShowToast($"Đã thêm vào phiên {row.Name}");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            form.Problem = Clean(ex.Message);
        }
    }

    /// <summary>Who money that came in may be paying back: the guess first, then everyone still waited for.</summary>
    public IReadOnlyList<RepayChoice> RepayChoices(TransactionRow row)
    {
        if (_splitBook is null || row.Transaction.Amount <= 0) return [];
        var guess = _splitBook.Guess(row.Transaction);
        var list = new List<RepayChoice>();
        if (guess is not null) list.Add(new RepayChoice(guess.SplitId, guess.Person, $"{guess.Person} trả cho {guess.SessionName}", guess.Sure ? "Đúng số tiền còn chờ" : "Helm đoán", true));
        foreach (var item in _splitBook.Open())
            foreach (var p in item.Value.People)
            {
                var waiting = p.Share - item.Value.RepaidBy(p.Name);
                if (waiting <= 0 || guess is not null && guess.SplitId == item.Id && guess.Person == p.Name) continue;
                list.Add(new RepayChoice(item.Id, p.Name, $"{p.Name} · {item.Value.Name}", $"còn chờ {WalletFormat.Money(waiting)}", false));
            }
        return list;
    }

    public bool Repay(TransactionRow row, RepayChoice choice)
    {
        try
        {
            _splitBook?.Repay(choice.SplitId, row.Id, choice.Person);
            ClosePopupCommand.Execute(null);
            ShowToast($"Đã ghi {choice.Person} trả {WalletFormat.Money(row.Transaction.Amount)}");
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ShowToast(Clean(ex.Message));
            return false;
        }
    }

    /// <summary>The credits an outgoing transaction can pay, the one due soonest first.</summary>
    public IReadOnlyList<CreditChoice> CreditChoices(TransactionRow row)
    {
        if (_creditBook is null || row.Transaction.Amount >= 0) return [];
        return
        [
            .. _creditBook.Open()
                .Select(item => (Item: item, Next: _creditBook.NextDue(item.Value, _zone)))
                .OrderBy(x => x.Next?.Due ?? DateOnly.MaxValue)
                .Select(x => new CreditChoice(x.Item.Id, Faces.OfCredit(x.Item.Id, x.Item.Value.Lender.Length > 0 ? x.Item.Value.Lender : x.Item.Value.Name, x.Item.Value.Name),
                    x.Item.Value.Name, x.Next is { } n ? $"cần trả {WalletFormat.Money(n.Amount)} trước {n.Due:dd/MM}" : "không có gì tới hạn")),
        ];
    }

    public bool PayCredit(TransactionRow row, CreditChoice choice)
    {
        try
        {
            var payment = _creditBook!.Pay(choice.CreditId, row.Id);
            ClosePopupCommand.Execute(null);
            ShowToast(payment.Period > 0
                ? $"Đã trả kỳ {payment.Period} của {choice.Title}: lãi {WalletFormat.Money(payment.Interest)} tính là chi, gốc {WalletFormat.Money(payment.Principal)}"
                : payment.Interest > 0 ? $"Đã trả {WalletFormat.Money(payment.Amount)} cho {choice.Title}: phí {WalletFormat.Money(payment.Interest)} tính là chi"
                : $"Đã trả {WalletFormat.Money(payment.Amount)} cho {choice.Title}");
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ShowToast(Clean(ex.Message));
            return false;
        }
    }

    /// <summary>The choices to turn a card's or pay-later's purchase into instalments (3, 6, 9, 12), each with what a month costs.</summary>
    public IReadOnlyList<(int Periods, string Title, string Detail)> InstalmentChoices(TransactionRow row)
    {
        if (_creditBook?.MadeWith(row.Transaction) is not { } credit) return [];
        var amount = -row.Transaction.Amount;
        return
        [
            .. new[] { 3, 6, 9, 12 }.Select(n =>
            {
                var plan = new CreditPlan { Amount = amount, Periods = n, FeeRate = credit.Value.FeeRate };
                var (part, fee) = plan.Instalment(1);
                return (n, $"{n} kỳ · {WalletFormat.Money(part + fee)}/kỳ",
                    fee > 0 ? $"gồm phí {WalletFormat.Money(fee)}/kỳ · tổng phí {WalletFormat.Money(fee * n)} (tính là chi khi trả)" : "không phí");
            }),
        ];
    }

    public bool Instalments(TransactionRow row, int periods)
    {
        if (_creditBook?.MadeWith(row.Transaction) is not { } credit) return false;
        try
        {
            _creditBook.Instalments(credit.Id, row.Id, periods);
            ShowToast($"Đã chuyển trả góp {periods} kỳ, từ hoá đơn sau");
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ShowToast(Clean(ex.Message));
            return false;
        }
    }

    [RelayCommand]
    private void CancelInstalments(TransactionRow? row)
    {
        if (row is not null && _creditBook?.CancelInstalments(row.Id) == true) ShowToast("Đơn này lại tính một lần vào hoá đơn");
    }

    /// <summary>Takes a transaction out of its session or credit: it waits for a category again.</summary>
    [RelayCommand]
    private void UnlinkTransaction(TransactionRow? row)
    {
        if (row is null) return;
        if (_splitBook?.Unlink(row.Id) == true || _creditBook?.Unpay(row.Id) == true) ShowToast("Khoản này quay về chờ gắn danh mục");
    }

    // ---- Sessions ---------------------------------------------------------------------------------------------------

    public void CloseSplit(string splitId)
    {
        if (_splitBook is null) return;
        var spent = _splitBook.Close(splitId);
        ShowToast($"Đã đóng phiên: Anh chi {WalletFormat.Money(spent)}");
    }

    public void ReopenSplit(string splitId) => _splitBook?.Reopen(splitId);

    public async Task<bool> DeleteSplitAsync(string splitId)
    {
        if (_splitBook?.Get(splitId) is not { } split) return false;
        if (!await _dialogs.ConfirmAsync("Xoá phiên chia tiền?", $"Các giao dịch của \"{split.Name}\" sẽ quay về chờ gắn danh mục.", "Xoá")) return false;
        _splitBook.Delete(splitId);
        return true;
    }

    // ---- Credits ----------------------------------------------------------------------------------------------------

    public CreditForm BeginCredit(string? id)
    {
        var form = new CreditForm(this, id);
        if (id is not null && _creditBook?.Get(id) is { } c) form.Load(c);
        else form.FirstDue = WalletFormat.LocalDay(_store.Now, _zone).AddMonths(1).ToDateTime(TimeOnly.MinValue);
        CreditForm = form;
        return form;
    }

    internal void SaveCredit(CreditForm form)
    {
        if (_creditBook is null) return;
        try
        {
            if (form.Id is { } id) _creditBook.Edit(id, form.Read());
            else _creditBook.Add(form.Read());
            CreditForm = null;
            CreditSaved?.Invoke();
            ShowToast(form.IsNew ? $"Đã thêm {form.Name.Trim()}" : "Đã lưu");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            form.Problem = Clean(ex.Message);
        }
    }

    /// <summary>A credit was saved from its form (the sheet closes).</summary>
    public event Action? CreditSaved;

    public CreditRow? CreditRowFor(string id) => _creditRows.GetValueOrDefault(id);

    public void SetCreditClosed(string id, bool closed) => _creditBook?.SetClosed(id, closed);

    public async Task<bool> DeleteCreditAsync(string id)
    {
        if (_creditBook?.Get(id) is not { } c) return false;
        if (!await _dialogs.ConfirmAsync($"Xoá {c.Name}?", "Các khoản đã trả cho nó sẽ quay về chờ gắn danh mục.", "Xoá")) return false;
        _creditBook.Delete(id);
        return true;
    }

    private static string Clean(string message) => message.Split(" (Parameter", StringSplitOptions.None)[0];
}

// What a transaction's row shows of its session or credit, and what it offers.
public sealed partial class WalletViewModel
{
    private void LinkRow(TransactionRow row, string id, WalletTransaction t, bool isDebt)
    {
        var split = _splitBook?.ForTransaction(id);
        var credit = _creditBook?.ForTransaction(id);
        var link = "";
        if (split is { } s)
        {
            var repaid = s.Value.Repaid.FirstOrDefault(r => r.TransactionId == id);
            link = repaid is not null ? $"{repaid.Person} trả cho {s.Value.Name}"
                : s.Value.IsOpen ? $"Ứng trước · {s.Value.Name} (chưa tính là chi)"
                : $"Phần Anh trong {s.Value.Name}: {WalletFormat.Money(-t.Counts)}";
        }
        else if (credit is { } c && c.Value.Payments.FirstOrDefault(p => p.TransactionId == id) is { } p)
            link = p.Period > 0 ? $"Trả kỳ {p.Period} · {c.Value.Name} (lãi {WalletFormat.Compact(p.Interest)} tính là chi)"
                : p.Interest > 0 ? $"Trả {c.Value.Name} (phí {WalletFormat.Compact(p.Interest)} tính là chi)"
                : $"Trả {c.Value.Name}";
        var free = !isDebt && split is null && credit is null;
        var madeWith = t.Amount < 0 ? _creditBook?.MadeWith(t) : null;
        var plan = madeWith is null ? null : _creditBook!.PlanOf(id);
        row.SetPurchase(madeWith is null ? ""
                : plan is null ? $"Mua bằng {madeWith.Value.Name}, tính một lần vào hoá đơn"
                : $"Mua bằng {madeWith.Value.Name}, trả góp {plan.Periods} kỳ",
            canInstalments: madeWith is not null && plan is null, hasPlan: plan is not null);
        var guess = free && t.Amount > 0 && !t.IsCategorized && _splitBook is not null && _splitBook.Guess(t) is { } g
            ? new RepayChoice(g.SplitId, g.Person, $"{g.Person} trả cho {g.SessionName}", "", true)
            : null;
        row.SetLinks(link, split?.Id, credit?.Id,
            canSplit: free && madeWith is null && _splitBook is not null && t.Amount < 0,
            canRepay: free && _splitBook is not null && t.Amount > 0 && _splitBook.Open().Count > 0,
            canPayCredit: free && madeWith is null && _creditBook is not null && t.Amount < 0 && _creditBook.Open().Count > 0,
            guess);
    }
}
