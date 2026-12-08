namespace Helm.Modules.Wallet;

/// <summary>A bank whose notifications Helm reads: its own apps, its name as an SMS sender, its Zalo account, its e-mail.</summary>
/// <param name="Id">Stable id, stored in the settings (e.g. "techcombank").</param>
/// <param name="Name">As the pages and transactions show it.</param>
/// <param name="Apps">Android package names of the bank's apps, exactly.</param>
/// <param name="Senders">The SMS sender names, folded (see <see cref="WalletText.Fold"/>).</param>
/// <param name="Chats">The names of the bank's official Zalo account as a Zalo notification's title, folded.</param>
/// <param name="Mails">
/// The bank's balance e-mail as Gmail's notification shows it: a word of the sender (its title, folded: "acb" in
/// "mailalert@acb.com.vn") and the subject, folded, which the text must have.
/// </param>
public sealed record BankSource(string Id, string Name, IReadOnlyList<string> Apps, IReadOnlyList<string> Senders, IReadOnlyList<string>? Chats = null,
    (string Sender, string Subject)? Mails = null);

/// <summary>The banks Helm listens to, and how a notification is matched to one.</summary>
public static partial class BankSources
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\s*\(\d+[^)]*\)\s*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ChatCount();

    /// <summary>
    /// A chat's name as compared: folded, without a message count ("(2 tin nhắn)") and without marks such as a verified
    /// tick or an emoji, spaces collapsed.
    /// </summary>
    public static string ChatName(string title)
    {
        var folded = WalletText.Fold(WalletText.Clean(ChatCount().Replace(title ?? "", "")));
        var kept = new string([.. folded.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]);
        return string.Join(' ', kept.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Whether a chat's name looks like a bank's without being it exactly (worth a line in the log).</summary>
    public static bool LooksLikeBankChat(string title) =>
        ChatName(title) is var chat && All.Any(b => b.Chats?.Any(c => chat.Contains(c, StringComparison.Ordinal)) == true);

    /// <summary>A chat app (Zalo) the banks write to: anyone can write there too.</summary>
    public static bool IsChatApp(string app) => string.Equals(app, ZaloApp, StringComparison.Ordinal);

    /// <summary>
    /// Whether a notification from <paramref name="app"/> counts only with the balance after it or one of the user's own
    /// account numbers (<see cref="WalletCapture"/>): in a chat app, a message that merely looks like the bank's must
    /// not move money.
    /// </summary>
    public static bool RequiresBalance(string app) => IsChatApp(app) || IsMailApp(app);
    public static BankSource Techcombank { get; } = new("techcombank", "Techcombank",
        ["vn.com.techcombank.bb.app", "com.techcombank.bb.app"], ["techcombank", "tcb"], ["techcombank"]);

    /// <summary>Zalo's Android app: Techcombank sends its balance changes there (and nowhere else, as the user set it).</summary>
    public const string ZaloApp = "com.zing.zalo";

    public static BankSource Acb { get; } = new("acb", "ACB",
        ["mobile.acb.com.vn", "vn.com.acb.acbone"], ["acb"], Mails: ("acb", "acb-dich vu bao so du tu dong"));

    /// <summary>Gmail's Android app: ACB e-mails every balance change ("ACB-Dich vu bao so du tu dong").</summary>
    public const string GmailApp = "com.google.android.gm";

    /// <summary>A mail app: anyone can send an e-mail that looks like the bank's.</summary>
    public static bool IsMailApp(string app) => string.Equals(app, GmailApp, StringComparison.Ordinal);

    public static IReadOnlyList<BankSource> All { get; } = [Techcombank, Acb];

    public static BankSource? Get(string id) => All.FirstOrDefault(b => b.Id == id);

    // The SMS apps of the common phones; the phone's default SMS app counts too (see IsMessagingApp).
    private static readonly HashSet<string> s_messagingApps = new(StringComparer.Ordinal)
    {
        "com.google.android.apps.messaging", "com.samsung.android.messaging", "com.android.mms", "com.android.messaging",
        "com.miui.sms", "com.oneplus.mms", "com.coloros.mms", "com.oppo.mms", "com.huawei.message", "com.sonyericsson.conversations",
    };

    /// <summary>
    /// Whether the app shows SMS (its notifications have the sender as the title): one of the common SMS apps, or the
    /// phone's default one. Never guessed from the package name, which any app can choose.
    /// </summary>
    public static bool IsMessagingApp(string app, string? smsApp = null) =>
        s_messagingApps.Contains(app) || !string.IsNullOrEmpty(smsApp) && string.Equals(app, smsApp, StringComparison.Ordinal);

    /// <summary>
    /// The bank a notification is from: one of the bank's own apps, or an SMS app showing a message whose sender is
    /// exactly the bank's name ("ACB", not a contact called "ACB Nam"). Package names are compared exactly, as Android
    /// does: no other app can take the bank's while it is installed, whereas a name merely containing "techcombank" is
    /// anyone's to pick. Null for anything else, so another app cannot pass itself off as a bank.
    /// </summary>
    /// <param name="smsApp">The phone's default SMS app, when the platform knows it.</param>
    /// <param name="text">The notification's text: for an e-mail, its subject and what Gmail shows of it.</param>
    public static BankSource? Identify(string app, string title, string? smsApp = null, string? text = null)
    {
        if (string.IsNullOrEmpty(app)) return null;
        if (IsMailApp(app))
        {
            // The bank's balance e-mail: from the bank (its word in the sender) with its exact subject. Anyone
            // can still send such an e-mail: see RequiresBalance.
            var from = WalletText.Fold(WalletText.Clean(title));
            var subject = WalletText.Fold(WalletText.Clean(text)).TrimStart();
            foreach (var bank in All)
                if (bank.Mails is { } mail && from.Contains(mail.Sender, StringComparison.Ordinal) && subject.Contains(mail.Subject, StringComparison.Ordinal))
                    return bank;
            return null;
        }
        foreach (var bank in All)
            if (bank.Apps.Contains(app, StringComparer.Ordinal)) return bank;
        if (IsChatApp(app))
        {
            // The chat's name exactly ("Techcombank", or "Techcombank (2 tin nhắn)"): a friend or a group called
            // "Techcombank Nam" is not the bank. A chat could still be renamed to it: see RequiresBalance.
            var chat = ChatName(title);
            foreach (var bank in All)
                if (bank.Chats?.Contains(chat, StringComparer.Ordinal) == true) return bank;
            return null;
        }
        if (!IsMessagingApp(app, smsApp)) return null;
        var sender = WalletText.Fold(WalletText.Clean(title)).Trim();
        foreach (var bank in All)
            if (bank.Senders.Contains(sender, StringComparer.Ordinal)) return bank;
        return null;
    }
}
