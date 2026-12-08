using Android.App;
using Android.Content;
using Android.Content.PM;
using Avalonia.Controls;
using Avalonia.Media;
using FluentIcons.Common;
using Helm.App.Android.ViewModels;
using Helm.Core.Modules;
using Helm.Core.Services;
using Helm.Core.Settings;
using Helm.Sdk.Shell;
using Helm.ToolHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Extensions.Logging;
using AndroidApp = Android.App.Application;

namespace Helm.App.Android.Hosting;

/// <summary>
/// Tool packages on Android (docs/tool-packages.md): each loaded tool becomes a module of the drawer. Packages are
/// installed at start from Helm's inbox and from &lt;external files&gt;/tool-packages/inbox (reachable by adb push).
/// </summary>
internal static class PackagedTools
{
    public const string Platform = "android";

    public static void Register(IServiceCollection services, HelmPaths paths)
    {
        var logger = new SerilogLoggerFactory(Serilog.Log.Logger).CreateLogger("Helm.ToolHost");
        var external = AndroidApp.Context.GetExternalFilesDir(null)?.AbsolutePath;
        services.AddSingleton<AndroidToolShell>();
        services.AddSingleton<Helm.General.IGeneralPackagesPart, GeneralPackagesPart>();
        // No developer mode on the phone (docs/tool-packages.md §5).
        ToolPackages.Add(services, paths, Platform,
            extraInboxes: external is null ? null : [Path.Combine(external, "tool-packages", "inbox")],
            addModule: (s, slot) => s.AddSingleton<IAndroidModule>(sp => new PackagedToolModule(slot, sp.GetRequiredService<ToolRuntime>())),
            shell: sp => sp.GetRequiredService<AndroidToolShell>(),
            development: false,
            logger);
    }
}

/// <summary>The page type of every packaged tool: never resolved, the module makes the page (<see cref="IPageFactory"/>).</summary>
internal sealed class PackagedToolPage;

/// <summary>A packaged tool in the drawer: its page comes from the package.</summary>
internal sealed class PackagedToolModule(ToolSlot slot, ToolRuntime runtime) : AndroidModuleBase, IPageFactory
{
    private IImage? _icon;

    public override string Id => slot.Id;
    public override string DisplayName => slot.Current.Info.Name;
    public override string Description => slot.Current.Info.Description;
    public override ModuleGroup Group => ToolLook.Group(slot.Current.Info.Group);
    public override Symbol Icon => Symbol.Box;
    public override IImage? IconImage => _icon ??= ToolLook.Icon(slot.Current.Info);
    public override Type PageType => typeof(PackagedToolPage);

    public Control CreatePage() => runtime.Pages(slot).Open();

    public override Task EnableAsync(CancellationToken ct) => Task.CompletedTask;

    public override Task DisableAsync() => Task.CompletedTask;
}

/// <summary>
/// IToolShell on Android: a system notification (channel "Tools"), the UI thread, the drawer's pages. Services are looked
/// up when used, not when this is made (a tool may start while Helm starts).
/// </summary>
internal sealed class AndroidToolShell(IServiceProvider services, ILogger<AndroidToolShell> logger) : IToolShell
{
    private const string ChannelId = "tools";
    private int _next;

    public void Notify(string title, string message)
    {
        try
        {
            var context = AndroidApp.Context;
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && context.CheckSelfPermission("android.permission.POST_NOTIFICATIONS") != Permission.Granted) return;
            if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager || !manager.AreNotificationsEnabled()) return;
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Tools", NotificationImportance.Default)
            {
                Description = "Notifications of tools installed as packages.",
            });
            var builder = new Notification.Builder(context, ChannelId)
                .SetSmallIcon(Resource.Drawable.icon)
                .SetContentTitle(title)
                .SetContentText(message)
                .SetStyle(new Notification.BigTextStyle().BigText(message))
                .SetAutoCancel(true);
            if (context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!) is { } launch)
            {
                launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
                builder.SetContentIntent(PendingIntent.GetActivity(context, 0, launch, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable));
            }
            manager.Notify(0x7001 + Interlocked.Increment(ref _next) % 1000, builder.Build());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not show a tool's notification");
        }
    }

    public void Post(Action action)
    {
        var dispatcher = services.GetRequiredService<IUiDispatcher>();
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Post(action);
    }

    public void OpenTool(string id) => Post(() =>
    {
        if (services.GetRequiredService<IModuleHost<IAndroidModule>>().Find(id) is { } module)
            services.GetRequiredService<ShellNavigator>().GoModuleContent(module);
    });
}

/// <summary>General → Tools' tool packages part.</summary>
internal sealed class GeneralPackagesPart(ToolCatalog catalog, Helm.ToolHost.Updates.ToolUpdater updater) : Helm.General.IGeneralPackagesPart
{
    public object? CreateView() => ToolPackagesView.Create(catalog, updater);
}
