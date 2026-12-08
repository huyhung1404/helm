using System.Globalization;
using Helm.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Modules.Wallet;

public enum NotificationOutcome
{
    /// <summary>Not from a bank Helm listens to (or listening is off), or a one-time code, which is never kept.</summary>
    Ignored,

    /// <summary>From a bank, but not a transaction Helm could read; kept in the settings for the user to check.</summary>
    Unread,

    Added,

    Duplicate,
}

/// <summary>One message of a chat notification, with when it was sent (the notification's time when unknown).</summary>
public sealed record ChatMessage(string Text, DateTimeOffset At);

public sealed record NotificationResult(NotificationOutcome Outcome, BankSource? Bank = null, CaptureOutcome? Capture = null);

/// <summary>
/// What the phone's notification listener hands every notification to: picks the bank's ones, reads them and saves the
/// transaction (once). Platform-free, so the whole path is tested here. Never throws. Notification text is private:
/// it is never written to the log.
/// </summary>
public sealed class WalletCapture
{
    public const int MaxUnread = 20;

    private readonly WalletStore _store;
    private readonly ISettingsStoreFactory _settingsFactory;
    private readonly ISettingsStore<WalletSettings> _settings;
    private readonly ILogger _logger;

    public WalletCapture(WalletStore store, ISettingsStoreFactory settings, ILogger<WalletCapture>? logger = null)
    {
        _store = store;
        _settingsFactory = settings;
        _settings = settings.Get<WalletSettings>(WalletIds.ModuleId);
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        // Older versions kept a one-time code that talked about money in the unread list: forget it.
        if (_settings.Current.Unread.Any(u => BankNotificationParser.HasOneTimeCode(u.Title, u.Text)))
            _settings.Update(s => s.Unread.RemoveAll(u => BankNotificationParser.HasOneTimeCode(u.Title, u.Text)));
    }

    public ISettingsStore<WalletSettings> Settings => _settings;

    /// <summary>Raised after a transaction was added from a notification (on the listener's thread).</summary>
    public event EventHandler<CaptureOutcome>? Captured;

    /// <summary>Whether the Wallet tool is on (missing from the list means on), read without the module registry.</summary>
    public bool IsToolEnabled
    {
        get
        {
            var general = _settingsFactory.Get<GeneralSettings>(GeneralSettings.StoreId).Current;
            return !general.EnabledModules.TryGetValue(WalletIds.ModuleId, out var on) || on;
        }
    }

    /// <param name="app">The package name of the app that posted the notification.</param>
    /// <param name="title">Its title (the sender for an SMS).</param>
    /// <param name="text">Its text; the big text when there is one.</param>
    /// <param name="postedAt">When it was posted.</param>
    /// <param name="smsApp">The phone's default SMS app, when the platform knows it (see <see cref="BankSources.Identify"/>).</param>
    public NotificationResult Handle(string app, string? title, string? text, DateTimeOffset postedAt, TimeZoneInfo zone, string? smsApp = null)
    {
        try
        {
            var settings = _settings.Current;
            if (!settings.ListenEnabled || !IsToolEnabled) return new(NotificationOutcome.Ignored);
            if (BankSources.Identify(app, title ?? "", smsApp, text) is not { } bank || !settings.IsBankEnabled(bank.Id)) return new(NotificationOutcome.Ignored);
            if (BankNotificationParser.HasOneTimeCode(title, text)) return new(NotificationOutcome.Ignored, bank);

            var parsed = BankNotificationParser.Parse(bank.Name, title, text, postedAt, zone);
            // In Zalo anyone can name a chat "Techcombank": a message counts only when it says the balance after it, or names
            // one of the user's own accounts at that bank (Zalo's notification leaves the balance out). Anyone can e-mail
            // a copy of the bank's e-mail, balance included: an e-mail must name one of the user's accounts.
            if (parsed is not null && BankSources.RequiresBalance(app) && (parsed.Balance is null || BankSources.IsMailApp(app)) && !IsOwnAccount(parsed.Bank, parsed.Account)) parsed = null;
            if (parsed is null)
            {
                // The bank's own chat and its balance e-mail say nothing but balance changes: what Helm could not read is kept to see.
                if (!LooksLikeMoney(title, text) && !BankSources.RequiresBalance(app)) return new(NotificationOutcome.Ignored, bank);
                KeepUnread(bank, title, text, postedAt);
                _logger.LogInformation("Wallet: a {Bank} notification could not be read; kept for the user to check", bank.Name);
                return new(NotificationOutcome.Unread, bank);
            }

            var capture = _store.AddCaptured(parsed, settings.AutoCategorize);
            if (capture.Kind == CaptureKind.Duplicate) return new(NotificationOutcome.Duplicate, bank, capture);
            _logger.LogInformation("Wallet: saved a {Bank} transaction from a notification", bank.Name);
            Captured?.Invoke(this, capture);
            return new(NotificationOutcome.Added, bank, capture);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wallet: could not handle a notification");
            return new(NotificationOutcome.Ignored);
        }
    }

    /// <summary>
    /// Whether <paramref name="account"/> (masked: "**********0123") is one of the user's accounts at
    /// <paramref name="bank"/>: its last four digits are those of an account Helm already has transactions of. Before
    /// Helm knows any account of the bank, any account number will do (the first message teaches it).
    /// </summary>
    private bool IsOwnAccount(string bank, string account)
    {
        var digits = new string([.. account.Where(char.IsAsciiDigit)]);
        if (digits.Length < 4) return false;
        var known = _store.Transactions().Select(t => t.Value).Where(t => t.Bank == bank)
            .Select(t => new string([.. t.Account.Where(char.IsAsciiDigit)])).Where(d => d.Length >= 4).Select(d => d[^4..]).ToHashSet(StringComparer.Ordinal);
        return known.Count == 0 || known.Contains(digits[^4..]);
    }

    /// <summary>Notifications whose messages are remembered at most (the oldest go first).</summary>
    public const int MaxSeenNotifications = 30;

    /// <summary>
    /// A chat app's notification (Zalo): each message it shows is handled once. Zalo shows every message not read yet
    /// again in each new notification, so the messages already read are remembered by the notification's
    /// <paramref name="key"/> while it shows them; one it no longer shows is forgotten, and so is the key when the
    /// notification goes (<see cref="ForgetNotification"/>). Returns what happened to each new message.
    /// </summary>
    public IReadOnlyList<NotificationResult> HandleChat(string key, string app, string? title, IReadOnlyList<ChatMessage> messages, TimeZoneInfo zone)
    {
        try
        {
            var shown = messages.Where(m => !string.IsNullOrWhiteSpace(m.Text)).Select(m => (Message: m, Key: MessageKey(m.Text))).ToList();
            var seen = _settings.Current.SeenMessages.GetValueOrDefault(key) ?? [];
            var results = new List<NotificationResult>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (message, messageKey) in shown)
            {
                if (!keys.Add(messageKey) || seen.Contains(messageKey, StringComparer.Ordinal)) continue;
                results.Add(Handle(app, title, message.Text, message.At, zone));
            }
            _settings.Update(s =>
            {
                s.SeenMessages.Remove(key);
                s.SeenMessages[key] = [.. keys];
                // A notification removed while Helm was not listening is never forgotten otherwise.
                foreach (var old in s.SeenMessages.Keys.Where(k => k != key).Take(Math.Max(0, s.SeenMessages.Count - MaxSeenNotifications)).ToList())
                    s.SeenMessages.Remove(old);
            });
            return results;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wallet: could not handle a chat notification");
            return [];
        }
    }

    /// <summary>The notification is gone: its messages need not be remembered any more.</summary>
    public void ForgetNotification(string key)
    {
        if (_settings.Current.SeenMessages.ContainsKey(key)) _settings.Update(s => s.SeenMessages.Remove(key));
    }

    /// <summary>A message as remembered: a hash of its text, not the text (it is private).</summary>
    private static string MessageKey(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.Trim())))[..16];

    /// <summary>A notification that talks about money (a balance, an amount in đồng) rather than news or an advert.</summary>
    private static bool LooksLikeMoney(string? title, string? text)
    {
        var folded = WalletText.Fold(WalletText.Clean(title + "\n" + text));
        if (!folded.Any(char.IsAsciiDigit)) return false;
        return folded.Contains("so du", StringComparison.Ordinal) || folded.Contains("vnd", StringComparison.Ordinal)
            || folded.Contains("so tien", StringComparison.Ordinal) || folded.Contains("bien dong", StringComparison.Ordinal)
            || folded.Contains(" sd", StringComparison.Ordinal);
    }

    private void KeepUnread(BankSource bank, string? title, string? text, DateTimeOffset at)
    {
        KeepUnread(new UnreadNotification
        {
            At = at,
            Bank = bank.Name,
            Title = WalletLimits.Clip(title, 200),
            Text = WalletLimits.Clip(text, WalletLimits.Original),
        });
    }

    /// <summary>Keeps a notification in the unread list.</summary>
    internal void KeepUnread(UnreadNotification entry)
    {
        _settings.Update(s =>
        {
            // The same notification shown again is kept once.
            s.Unread.RemoveAll(u => u.Text == entry.Text && u.Title == entry.Title);
            s.Unread.Insert(0, entry);
            if (s.Unread.Count > MaxUnread) s.Unread.RemoveRange(MaxUnread, s.Unread.Count - MaxUnread);
        });
    }

    public void ClearUnread() => _settings.Update(s => s.Unread.Clear());

    /// <summary>"Try a notification" on the settings page: what Helm reads in a pasted text, in a few lines.</summary>
    public static (bool Ok, string Text) Try(BankSource bank, string text, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(text)) return (false, "");
        if (BankNotificationParser.HasOneTimeCode("", text))
            return (false, "Đây có vẻ là mã OTP. Helm không bao giờ đọc hay giữ mã này.");
        var parsed = BankNotificationParser.Parse(bank.Name, "", text, now, zone);
        if (parsed is null)
            return (false, "Helm không đọc được giao dịch trong đoạn này: cần số tiền có dấu (như -150,000 hoặc +5,000,000, hoặc số tiền kèm “ghi nợ / ghi có”) và số dư hoặc số tài khoản.");
        var lines = new List<string>
        {
            $"{(parsed.Amount < 0 ? "Tiền ra" : "Tiền vào")}: {WalletFormat.Money(parsed.Amount)}",
            $"Số dư sau: {(parsed.Balance is { } b ? WalletFormat.Money(b) : "—")}",
            $"Tài khoản: {(parsed.Account.Length > 0 ? parsed.Account : "—")}",
            $"Nội dung: {(parsed.Description.Length > 0 ? parsed.Description : "—")}",
            $"Lúc: {TimeZoneInfo.ConvertTime(parsed.OccurredAt, zone).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)}",
        };
        return (true, string.Join("\n", lines));
    }
}
