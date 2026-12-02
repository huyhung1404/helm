namespace Helm.Modules.Wallet;

/// <summary>The home-screen widgets Wallet has.</summary>
public enum WalletWidgetKind
{
    /// <summary>The balance ring with spent and earned, and the red dot for what waits for a category.</summary>
    Wallet,

    /// <summary>The funds as honey pots.</summary>
    Funds,

    /// <summary>One savings goal (its own, when pinned from the goal's card).</summary>
    Goal,

    /// <summary>One bill (pinned from its card), or the month's bills.</summary>
    Bills,
}

/// <summary>
/// What only the phone can do for Wallet: reading other apps' notifications (Android's notification access) and the
/// home-screen widget. Android registers an implementation; Windows has none, and the pages hide those options.
/// </summary>
public interface IWalletPlatform
{
    /// <summary>Whether Helm has notification access (the user grants it in Android's settings).</summary>
    bool HasNotificationAccess { get; }

    /// <summary>Opens Android's "Notification access" list, where the user turns Helm on.</summary>
    void OpenNotificationAccess();

    /// <summary>
    /// Whether Android may refuse notification access to Helm as a "restricted setting" (Android 13 and later, for an
    /// APK installed from a file) until the user allows restricted settings in App info.
    /// </summary>
    bool MayRestrictNotificationAccess { get; }

    /// <summary>Opens Helm's App info page (Allow restricted settings, battery).</summary>
    void OpenAppDetails();

    /// <summary>Whether the launcher can place the widget when the app asks.</summary>
    bool CanPinWidget { get; }

    /// <summary>
    /// Asks the launcher to add one of Wallet's widgets (the launcher asks the user first). <paramref name="item"/>
    /// ("goal:&lt;id&gt;", "bill:&lt;id&gt;") is what that widget will show, kept for it once it is placed.
    /// </summary>
    void PinWidget(WalletWidgetKind kind = WalletWidgetKind.Wallet, string? item = null);
}
