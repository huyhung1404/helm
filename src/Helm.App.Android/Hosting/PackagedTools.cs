using System.Collections.Concurrent;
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
        services.AddSingleton<ToolPagesRegistry>();
        services.AddSingleton<Helm.General.IGeneralPackagesPart, GeneralPackagesPart>();
        ToolPackages.Add(services, paths, Platform,
            extraInboxes: external is null ? null : [Path.Combine(external, "tool-packages", "inbox")],
            addModule: (s, tool) => s.AddSingleton<IAndroidModule>(sp => new PackagedToolModule(tool, sp.GetRequiredService<ToolPagesRegistry>().For(tool))),
            ensureStarted: (sp, tool) => sp.GetRequiredService<ToolPagesRegistry>().For(tool).EnsureStarted,
            logger);
    }
}

/// <summary>One <see cref="ToolPages"/> per tool, shared by its module and its MCP provider.</summary>
internal sealed class ToolPagesRegistry(IServiceProvider services, ToolCatalog catalog, AndroidToolShell shell, ILoggerFactory loggers)
{
    private readonly ConcurrentDictionary<string, ToolPages> _pages = new(StringComparer.Ordinal);

    public ToolPages For(ToolInstance tool) =>
        _pages.GetOrAdd(tool.Info.Id, _ => new ToolPages(tool, catalog, services, shell, PackagedTools.Platform, loggers.CreateLogger("Helm.ToolHost")));
}

/// <summary>The page type of every packaged tool: never resolved, the module makes the page (<see cref="IPageFactory"/>).</summary>
internal sealed class PackagedToolPage;

/// <summary>A packaged tool in the drawer: its page comes from the package.</summary>
internal sealed class PackagedToolModule(ToolInstance tool, ToolPages pages) : AndroidModuleBase, IPageFactory
{
    private IImage? _icon;

    public override string Id => tool.Info.Id;
    public override string DisplayName => tool.Info.Name;
    public override string Description => tool.Info.Description;
    public override ModuleGroup Group => ToolLook.Group(tool.Info.Group);
    public override Symbol Icon => Symbol.Box;
    public override IImage? IconImage => _icon ??= ToolLook.Icon(tool.Info);
    public override Type PageType => typeof(PackagedToolPage);

    public Control CreatePage() => pages.Open();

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
internal sealed class GeneralPackagesPart(ToolCatalog catalog) : Helm.General.IGeneralPackagesPart
{
    public object? CreateView() => ToolPackagesView.Create(catalog);
}
