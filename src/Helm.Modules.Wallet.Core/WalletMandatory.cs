namespace Helm.Modules.Wallet;

public enum MandatoryKind
{
    Bill,
    Loan,
    Card,
}

/// <summary>
/// One payment a month cannot do without: a monthly bill (rent, electricity), a loan's instalment, a card's or
/// pay-later's bill. <see cref="Amount"/> null: a bill that varies and was never paid (not known yet).
/// </summary>
public sealed record MandatoryItem(string Title, decimal? Amount, DateOnly Due, bool Paid, MandatoryKind Kind, string? CreditId);

/// <summary>A month's mandatory payments: what they come to, what is paid, what is left.</summary>
public sealed record MandatoryMonth(DateOnly Month, IReadOnlyList<MandatoryItem> Items)
{
    public decimal Total => Items.Sum(i => i.Amount ?? 0);

    public decimal Left => Items.Where(i => !i.Paid).Sum(i => i.Amount ?? 0);

    /// <summary>Bills whose amount is not known yet (they vary and were never paid).</summary>
    public int Unknown => Items.Count(i => i.Amount is null);
}

/// <summary>
/// The payments each month must make before anything else (the overview's "Chi bắt buộc"): every monthly bill, every
/// loan instalment and every card or pay-later bill due in that month. Pure over the books, for tests.
/// </summary>
public static class MandatorySpending
{
    public static MandatoryMonth For(DateOnly month, BillBook? bills, CreditBook? credits, TimeZoneInfo zone)
    {
        month = new DateOnly(month.Year, month.Month, 1);
        var end = month.AddMonths(1).AddDays(-1);
        bool In(DateOnly day) => day >= month && day <= end;
        var items = new List<MandatoryItem>();
        if (bills is not null)
            foreach (var b in bills.All())
            {
                var bill = b.Value;
                if (bill.StartMonth > month) continue;
                items.Add(new MandatoryItem(bill.Name, bill.Expected, bill.DueIn(month), bill.PaidMonths.Contains(month), MandatoryKind.Bill, null));
            }
        if (credits is not null)
            foreach (var c in credits.Open())
            {
                var credit = c.Value;
                if (credit.Kind == CreditKind.Loan)
                {
                    foreach (var p in LoanMath.Schedule(credit).Where(p => In(p.Due)))
                        items.Add(new MandatoryItem($"{credit.Name} · kỳ {p.Number}", p.Amount, p.Due, p.Paid, MandatoryKind.Loan, c.Id));
                    continue;
                }
                var s = credits.Card(credit, c.Id, zone);
                // The bill out now (what is still to pay of it), and the next one as it stands, each in the month it is due.
                if (s.DueDate is { } due && In(due))
                    items.Add(new MandatoryItem($"{credit.Name} · hoá đơn {s.StatementDate:dd/MM}", s.StillDue, due, s.StillDue <= 0, MandatoryKind.Card, c.Id));
                if (s.NextStatementDate is { } next && CreditBook.NextDay(next, credit.DueDay) is var nextDue && In(nextDue) && s.NextBill > 0)
                    items.Add(new MandatoryItem($"{credit.Name} · hoá đơn {next:dd/MM} (tới giờ)", s.NextBill, nextDue, false, MandatoryKind.Card, c.Id));
            }
        return new MandatoryMonth(month, [.. items.OrderBy(i => i.Due).ThenBy(i => i.Title, StringComparer.CurrentCulture)]);
    }
}
