using Helm.Core.Settings;

namespace Helm.Modules.Wallet;

/// <summary>
/// Device-local preferences (the transactions, categories and budget are synced through <see cref="WalletStore"/>).
/// Stored in settings/wallet.json on both apps; the notification options only matter on the phone.
/// </summary>
public sealed class WalletSettings : IVersionedSettings
{
    public static int CurrentVersion => 1;

    public int Version { get; set; }

    /// <summary>Read the banks' notifications and save their transactions (Android, with notification access).</summary>
    public bool ListenEnabled { get; set; } = true;

    /// <summary>Banks (<see cref="BankSource.Id"/>) whose notifications are left alone.</summary>
    public List<string> DisabledBanks { get; set; } = [];

    /// <summary>After a payment, a notification with a few categories to pick from.</summary>
    public bool AskForCategory { get; set; } = true;

    /// <summary>
    /// When a bank's balance shows money that moved without a notification (Techcombank says nothing about payments made
    /// in its app), a notification offers to write it down.
    /// </summary>
    public bool AskForMissing { get; set; } = true;

    /// <summary>A transaction with the same description as earlier ones that all went in one category goes there too.</summary>
    public bool AutoCategorize { get; set; } = true;

    /// <summary>
    /// The month's transactions listed at first; "Show more" adds as many again (one of
    /// <see cref="Helm.Core.Ui.ListPager.Sizes"/>). A long list made the phone's page slow to scroll. Only the phone
    /// lists them, so it is a page there too.
    /// </summary>
    public int TransactionsShown { get; set; } = 5;

    /// <summary>Bank notifications Helm could not read (newest first, at most <see cref="WalletCapture.MaxUnread"/>).</summary>
    public List<UnreadNotification> Unread { get; set; } = [];

    /// <summary>
    /// The messages a chat notification still shows that Helm has read, by the notification's key (see
    /// <see cref="WalletCapture.HandleChat"/>). Zalo shows every unread message again in each new notification; a message
    /// leaves the list when the notification no longer shows it, and the key when the notification goes.
    /// </summary>
    public Dictionary<string, List<string>> SeenMessages { get; set; } = [];

    /// <summary>What the Android widget's ring shows (see <see cref="WalletWidgetModel"/>).</summary>
    public WalletWidgetChart WidgetChart { get; set; } = WalletWidgetChart.Categories;

    /// <summary>Android widget background (see <see cref="WidgetLook"/>).</summary>
    public WidgetBackground WidgetBackground { get; set; } = WidgetBackground.Card;

    /// <summary>Android widget background opacity, 0 (see-through) to 100 (solid).</summary>
    public int WidgetOpacity { get; set; } = 100;

    public WidgetText WidgetText { get; set; } = WidgetText.Automatic;

    /// <summary>The widget shows dots instead of the balance (the home screen is seen by anyone holding the phone).</summary>
    public bool WidgetHideBalance { get; set; }

    /// <summary>Warn on the phone when a fund runs low, is used up or goes over.</summary>
    public bool WarnFunds { get; set; } = true;

    /// <summary>
    /// What each fund was last warned about ("2026-10|&lt;fund id&gt;" → <see cref="FundStatus"/>), so a fund warns once per
    /// level and month (see <see cref="FundAlerts"/>).
    /// </summary>
    public Dictionary<string, FundStatus> FundWarnings { get; set; } = [];

    /// <summary>The savings goal the Goal widget shows; null: the first goal being saved for.</summary>
    public string? WidgetGoalId { get; set; }

    /// <summary>
    /// What each home-screen widget pinned from an overview card shows, by the widget's id: "goal:&lt;id&gt;" or
    /// "bill:&lt;id&gt;". A Goal widget not in it shows <see cref="WidgetGoalId"/>; a Bills widget, every bill.
    /// </summary>
    public Dictionary<string, string> WidgetItems { get; set; } = [];

    /// <summary>The id of the goal or bill a widget shows (<paramref name="prefix"/> "goal:" or "bill:"); null when none.</summary>
    public string? WidgetItem(int widgetId, string prefix) =>
        WidgetItems.TryGetValue(widgetId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var item) && item.StartsWith(prefix, StringComparison.Ordinal)
            ? item[prefix.Length..] : null;

    public WidgetLook WidgetLook => new(WidgetBackground, WidgetOpacity, WidgetText);

    /// <summary>The overview's cards in the order the user dragged them to by card key ("bill:&lt;id&gt;", "spent"…); a card not in it is placed where Helm suggests.</summary>
    public List<string> OverviewOrder { get; set; } = [];

    /// <summary>The overview's cards the user resized: card key → "columns x rows" ("2x1"); a card not in it has its default size.</summary>
    public Dictionary<string, string> OverviewSizes { get; set; } = [];

    public bool IsBankEnabled(string bankId) => !DisabledBanks.Contains(bankId, StringComparer.Ordinal);
}
