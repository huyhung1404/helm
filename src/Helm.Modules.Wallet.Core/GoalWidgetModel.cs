using System.Globalization;
using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

/// <summary>
/// What the Android "Goal" widget shows: one savings goal's photo lit up to <see cref="Share"/>, the percentage and, when
/// wide enough, the money. Platform-free, so it is tested here; the Android side only draws it.
/// </summary>
public sealed record GoalWidgetModel(
    string Id,
    string Name,
    double Share,
    string PercentText,
    string SavedShort,
    string PriceShort,
    string LeftShort,
    string PaceShort,
    bool IsReady,
    BlobRef? Photo,
    int Color)
{
    /// <summary>"4.35M of 13M".</summary>
    public string OfText => $"{SavedShort} / {PriceShort}";

    /// <summary>What a screen reader says for the widget.</summary>
    public string Description => IsReady
        ? $"{Name}: đã đủ tiền, {SavedShort}. Chạm để ghi lại lần mua."
        : $"{Name}: đã để dành {PercentText}, {OfText}, {LeftShort}. Chạm để để dành thêm.";

    /// <summary>The goal the user put on the widget, else the first one being saved for; null when nothing is saved for.</summary>
    public static GoalWidgetModel? Build(GoalBook book, string? goalId, DateTimeOffset now, TimeZoneInfo zone)
    {
        var saving = book.Saving();
        var item = saving.FirstOrDefault(g => g.Id == goalId) ?? saving.FirstOrDefault();
        if (item is null) return null;
        var g = item.Value;
        var today = WalletFormat.LocalDay(now, zone);
        var pace = GoalMath.PerWeek(g, today) is { } week ? $"~{WalletFormat.Short(week)}/tuần" : "";
        if (pace.Length > 0 && g.Due is { } due) pace += " · trước " + due.ToString("dd/MM", CultureInfo.InvariantCulture);
        return new GoalWidgetModel(item.Id, g.Name, g.Share, GoalMath.Percent(g), WalletFormat.Short(g.Saved), WalletFormat.Short(g.Price),
            g.IsReady ? "Đã đủ tiền" : $"Còn thiếu {WalletFormat.Short(g.Left)}", pace, g.IsReady, g.Photo, g.Color);
    }
}
