using Android.Content;
using Android.Provider;
using Android.Service.Notification;
using Helm.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IntentFilterAttribute = Android.App.IntentFilterAttribute;
using Notification = Android.App.Notification;
using NotificationFlags = Android.App.NotificationFlags;
using ServiceAttribute = Android.App.ServiceAttribute;

namespace Helm.Modules.Wallet;

/// <summary>
/// Reads the banks' notifications (their apps, and SMS from them) once the user grants Helm notification access, and
/// hands them to <see cref="WalletCapture"/>, which saves each transaction once. Android binds it in the app process,
/// with or without the activity, so services come from <see cref="HelmAndroidServices"/>. Every other app's
/// notification is dropped on the spot: Helm's services are not even started for it. The fixed name keeps the access
/// the user granted across updates.
/// </summary>
[Service(Name = "com.huyhung1404.helm.wallet.BankNotificationListener", Label = "Helm Wallet",
    Permission = "android.permission.BIND_NOTIFICATION_LISTENER_SERVICE", Exported = false)]
[IntentFilter(new[] { "android.service.notification.NotificationListenerService" })]
public sealed class BankNotificationListener : NotificationListenerService
{
    /// <summary>Asks Android to connect the listener again (it may let it go to save memory).</summary>
    public static void Rebind(Context context)
    {
        try
        {
            RequestRebind(new ComponentName(context, Java.Lang.Class.FromType(typeof(BankNotificationListener))));
        }
        catch (Exception ex)
        {
            Log(ex, "Could not ask Android to reconnect the Wallet listener");
        }
    }

    public override void OnListenerConnected()
    {
        base.OnListenerConnected();
        // Notifications that came while the listener was not connected (after an update or a reboot) are still in the
        // shade: read them too (each transaction is saved once).
        try
        {
            foreach (var n in GetActiveNotifications() ?? Array.Empty<StatusBarNotification>()) Read(n);
        }
        catch (Exception ex)
        {
            Log(ex, "Could not read the notifications already shown");
        }
    }

    public override void OnNotificationPosted(StatusBarNotification? sbn)
    {
        try
        {
            Read(sbn);
        }
        catch (Exception ex)
        {
            Log(ex, "Could not read a notification");
        }
    }

    private void Read(StatusBarNotification? sbn)
    {
        if (sbn?.Notification is not { } notification || sbn.PackageName is not { } app || app == PackageName) return;
        // A group's summary repeats its children ("2 new messages").
        if ((notification.Flags & NotificationFlags.GroupSummary) != 0) return;
        var extras = notification.Extras;
        var title = extras?.GetCharSequence(Notification.ExtraTitle)?.ToString() ?? "";
        if (BankSources.IsChatApp(app))
        {
            ReadChat(sbn, app, title, extras);
            return;
        }
        var smsApp = DefaultSmsApp();
        if (BankSources.IsMailApp(app))
        {
            ReadMail(sbn, app, title, extras);
            return;
        }
        if (BankSources.Identify(app, title, smsApp) is null) return;

        // The big text is the whole message; an inbox-style notification has one line per message.
        var texts = new List<string>();
        var main = extras?.GetCharSequence(Notification.ExtraBigText)?.ToString();
        if (string.IsNullOrWhiteSpace(main)) main = extras?.GetCharSequence(Notification.ExtraText)?.ToString();
        if (!string.IsNullOrWhiteSpace(main)) texts.Add(main);
        var lines = extras?.GetCharSequenceArray(Notification.ExtraTextLines);
        if (lines is not null)
        {
            foreach (var line in lines)
            {
                var s = line?.ToString();
                if (!string.IsNullOrWhiteSpace(s) && !texts.Any(t => t.Contains(s, StringComparison.Ordinal))) texts.Add(s);
            }
        }
        if (texts.Count == 0) return;
        var posted = DateTimeOffset.FromUnixTimeMilliseconds(sbn.PostTime);
        var context = ApplicationContext ?? this;
        // Off the main thread: the first notification after a cold start builds Helm's services.
        _ = Task.Run(() => Save(context, app, title, texts, posted, smsApp));
    }

    public override void OnNotificationRemoved(StatusBarNotification? sbn)
    {
        try
        {
            // The chat's messages need not be remembered once its notification is gone (read, or swiped away).
            if (sbn?.PackageName is { } app && BankSources.IsChatApp(app) && sbn.Key is { } key)
                HelmAndroidServices.Current.GetRequiredService<WalletCapture>().ForgetNotification(key);
        }
        catch (Exception ex)
        {
            Log(ex, "Could not forget a removed notification");
        }
    }

    /// <summary>
    /// A Zalo notification: the bank's own chat only (its name exactly, see <see cref="BankSources.Identify"/>). Zalo puts
    /// every message not read yet in it again, one by one (a messaging-style notification); each is read once
    /// (<see cref="WalletCapture.HandleChat"/>).
    /// </summary>
    private void ReadChat(StatusBarNotification sbn, string app, string title, Android.OS.Bundle? extras)
    {
        // A group is never the bank (anyone can name one "Techcombank").
        if (extras?.GetBoolean("android.isGroupConversation") == true) return;
        var conversation = extras?.GetCharSequence(Notification.ExtraConversationTitle)?.ToString() ?? "";
        var bundles = extras?.GetParcelableArray(Notification.ExtraMessages);
        var messages = new List<ChatMessage>();
        var senders = new List<string>();
        var posted = DateTimeOffset.FromUnixTimeMilliseconds(sbn.PostTime);
        foreach (var item in bundles ?? [])
        {
            if (item is not Android.OS.Bundle message) continue;
            var text = message.GetCharSequence("text")?.ToString();
            if (string.IsNullOrWhiteSpace(text)) continue;
            var time = message.GetLong("time");
            messages.Add(new ChatMessage(text, time > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(time) : posted));
            if (message.GetCharSequence("sender")?.ToString() is { Length: > 0 } sender) senders.Add(sender);
        }
        // Not a messaging-style notification: its lines, else its text.
        if (messages.Count == 0)
        {
            var lines = extras?.GetCharSequenceArray(Notification.ExtraTextLines);
            foreach (var line in lines ?? [])
                if (line?.ToString() is { } s && !string.IsNullOrWhiteSpace(s)) messages.Add(new ChatMessage(s, posted));
            if (messages.Count == 0)
            {
                var main = extras?.GetCharSequence(Notification.ExtraBigText)?.ToString();
                if (string.IsNullOrWhiteSpace(main)) main = extras?.GetCharSequence(Notification.ExtraText)?.ToString();
                if (!string.IsNullOrWhiteSpace(main)) messages.Add(new ChatMessage(main, posted));
            }
        }

        // The bank's chat by its title, else the conversation's, else the sender of its messages.
        var name = new[] { title, conversation }.Concat(senders).FirstOrDefault(n => BankSources.Identify(app, n) is not null);
        if (name is null)
        {
            var near = new[] { title, conversation }.Concat(senders).FirstOrDefault(BankSources.LooksLikeBankChat);
            if (near is not null) Log(null, $"A Zalo chat named like a bank (\"{BankSources.ChatName(near)}\") is not the bank's own name: not read");
            return;
        }
        if (messages.Count == 0 || sbn.Key is not { } key) return;
        var context = ApplicationContext ?? this;
        _ = Task.Run(() => SaveChat(context, key, app, name, messages));
    }

    private static void SaveChat(Context context, string key, string app, string title, List<ChatMessage> messages)
    {
        try
        {
            var services = HelmAndroidServices.Current;
            var capture = services.GetRequiredService<WalletCapture>();
            var results = capture.HandleChat(key, app, title, messages, TimeZoneInfo.Local);
            Log(null, $"Zalo bank chat: {messages.Count} message(s) shown, {results.Count} new, {results.Count(r => r.Outcome == NotificationOutcome.Added)} saved, "
                + $"{results.Count(r => r.Outcome == NotificationOutcome.Unread)} unread");
            Asked(context, services, capture, results);
        }
        catch (Exception ex)
        {
            Log(ex, "Could not save a transaction from a chat notification");
        }
    }

    /// <summary>After transactions were saved: asks what money out was (when Helm could not file it), and redraws the widgets.</summary>
    private static void Asked(Context context, IServiceProvider services, WalletCapture capture, IEnumerable<NotificationResult> results)
    {
        var store = services.GetRequiredService<WalletStore>();
        var added = false;
        foreach (var result in results)
        {
            if (result is not { Outcome: NotificationOutcome.Added, Capture: { } saved }) continue;
            added = true;
            // Money out that Helm could not file by itself: ask what it was.
            if (capture.Settings.Current.AskForCategory && saved.Transaction.Amount < 0 && !saved.Transaction.IsCategorized)
            {
                var (suggestions, sure) = store.SuggestSureFirst(saved.Transaction, saved.Id, WalletNotifications.MaxActions);
                WalletNotifications.AskCategory(context, saved.Id, saved.Transaction, suggestions, sure);
            }
        }
        if (added) WalletWidgets.RefreshAll(context);
    }

    /// <summary>
    /// A Gmail notification: the bank's balance e-mail only (its sender and subject, see <see cref="BankSources.Identify"/>).
    /// Gmail's text is the subject; its big text what it shows of the e-mail, which holds the whole notice.
    /// </summary>
    private void ReadMail(StatusBarNotification sbn, string app, string title, Android.OS.Bundle? extras)
    {
        var subject = extras?.GetCharSequence(Notification.ExtraText)?.ToString() ?? "";
        var body = extras?.GetCharSequence(Notification.ExtraBigText)?.ToString() ?? "";
        var text = body.Contains(subject, StringComparison.Ordinal) ? body : subject + "\n" + body;
        if (string.IsNullOrWhiteSpace(text) || BankSources.Identify(app, title, text: text) is null) return;
        var posted = DateTimeOffset.FromUnixTimeMilliseconds(sbn.PostTime);
        var context = ApplicationContext ?? this;
        _ = Task.Run(() => Save(context, app, title, [text], posted, null));
    }

    private string? _smsApp;
    private long _smsAppUntil;

    /// <summary>The phone's default SMS app (it shows the banks' SMS), asked of Android at most once a minute.</summary>
    private string? DefaultSmsApp()
    {
        var now = Environment.TickCount64;
        if (now < _smsAppUntil) return _smsApp;
        try
        {
            _smsApp = Telephony.Sms.GetDefaultSmsPackage(this);
        }
        catch (Exception)
        {
            _smsApp = null; // no telephony (a tablet): the common SMS apps still count
        }
        _smsAppUntil = now + 60_000;
        return _smsApp;
    }

    private static void Save(Context context, string app, string title, List<string> texts, DateTimeOffset posted, string? smsApp)
    {
        try
        {
            var services = HelmAndroidServices.Current;
            var capture = services.GetRequiredService<WalletCapture>();
            // Money that moved without a notification is found by a stock-take (Kiểm kê), not guessed from the balance:
            // a late notification made the guess wrong.
            Asked(context, services, capture, [.. texts.Select(text => capture.Handle(app, title, text, posted, TimeZoneInfo.Local, smsApp))]);
        }
        catch (Exception ex)
        {
            Log(ex, "Could not save a transaction from a notification");
        }
    }

    /// <summary>A warning with <paramref name="ex"/>; a line of information without one.</summary>
    private static void Log(Exception? ex, string message)
    {
        try
        {
            var logger = HelmAndroidServices.Current.GetService<ILoggerFactory>()?.CreateLogger("Wallet.Listener");
            if (ex is null) logger?.LogInformation("{Message}", message);
            else logger?.LogWarning(ex, "{Message}", message);
        }
        catch (Exception)
        {
            Android.Util.Log.Warn("Helm", $"{message}: {ex}");
        }
    }
}
