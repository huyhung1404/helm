namespace Helm.Modules.Wallet;

/// <summary>Where a bill stands this month, as the pages, the overview and the widget say it.</summary>
public sealed record BillStatus(string StateText, bool IsPaid, bool IsLate, bool CountsThisMonth, DateOnly Due)
{
    public static BillStatus Of(WalletBill bill, DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        var paid = bill.PaidMonths.Contains(month);
        var due = bill.DueIn(month);
        var late = !paid && bill.StartMonth <= month && due < today;
        var state = paid ? "Đã trả"
            : bill.StartMonth > month ? $"Từ tháng {bill.StartMonth.Month}"
            : due == today ? "Hạn hôm nay"
            : due > today ? (due.DayNumber - today.DayNumber == 1 ? "Hạn ngày mai" : $"Còn {due.DayNumber - today.DayNumber} ngày")
            : today.DayNumber - due.DayNumber == 1 ? "Trễ 1 ngày" : $"Trễ {today.DayNumber - due.DayNumber} ngày";
        return new BillStatus(state, paid, late, paid || bill.StartMonth <= month, due);
    }
}

/// <summary>One bill on the Bills widget.</summary>
public sealed record BillWidgetRow(string Id, string Name, string AmountShort, string DueText, BillStatus Status);

/// <summary>
/// What the "Hoá đơn" home-screen widget shows: one bill (a widget pinned from that bill's card on the overview), or the
/// month's bills, the late ones first, then by day, the paid ones last. Pure, for tests.
/// </summary>
public sealed record BillWidgetModel(IReadOnlyList<BillWidgetRow> Rows, bool IsSingle, string Title, string Summary)
{
    public static BillWidgetModel Build(BillBook book, string? billId, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = WalletFormat.LocalDay(now, zone);
        BillWidgetRow Row(Helm.Core.Sync.SyncedItem<WalletBill> b) => new(
            b.Id,
            b.Value.Name,
            b.Value.Expected is { } e ? WalletFormat.Short(e) : "mỗi tháng một khác",
            $"Hạn ngày {b.Value.DueDay}",
            BillStatus.Of(b.Value, today));
        var all = book.All();
        if (billId is not null && all.FirstOrDefault(b => b.Id == billId) is { } one)
            return new BillWidgetModel([Row(one)], true, "Hoá đơn", "");
        var rows = all.Select(Row)
            .OrderBy(r => r.Status.IsPaid)
            .ThenByDescending(r => r.Status.IsLate)
            .ThenBy(r => r.Status.Due)
            .ToList();
        var counting = rows.Where(r => r.Status.CountsThisMonth).ToList();
        var summary = counting.Count == 0 ? "" : $"Đã trả {counting.Count(r => r.Status.IsPaid)}/{counting.Count}";
        return new BillWidgetModel(rows, false, $"Hoá đơn tháng {today.Month}", summary);
    }

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>What a screen reader says for the widget.</summary>
    public string Description => IsEmpty ? "Chưa có hoá đơn"
        : string.Join(". ", Rows.Select(r => $"{r.Name}, {r.AmountShort}, {r.Status.StateText}"));
}
