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

    // Turned on: the tool's background work runs (IToolBackground; most tools have none and nothing starts).
    public override Task EnableAsync(CancellationToken ct) => runtime.Pages(slot).SetBackgroundAsync(true);

    public override Task DisableAsync() => runtime.Pages(slot).SetBackgroundAsync(false);
}

/// <summary>
/// IToolShell on Android: a system notification (channel "Tools"), the UI thread, the drawer's pages, web pages (SDK
/// 1.3; no windows on a phone). Services are looked
/// up when used, not when this is made (a tool may start while Helm starts).
/// </summary>
internal sealed class AndroidToolShell(IServiceProvider services, ILogger<AndroidToolShell> logger) : IToolShell, IToolPlatform
{    public string DeviceName => services.GetRequiredService<Helm.Shell.Services.IDeviceInfo>().DeviceName;

    public IEnumerable<Helm.Core.Capture.ICaptureTarget> CaptureTargets
    {
        get
        {
            var host = services.GetRequiredService<Helm.Core.Modules.IModuleHost<Helm.Core.Modules.IAndroidModule>>();
            return Helm.Core.Capture.CaptureRouter.Available(services.GetServices<Helm.Core.Capture.ICaptureTarget>(), id => host.Find(id)?.IsEnabled == true);
        }
    }


    /// <summary>A phone has no windows of a tool's own (SDK 1.3: IsSupported false).</summary>
    public IToolWindowHost? Windows => null;

    public Func<ToolWebPage, Control>? WebView => page => new ToolWebPageHost(page);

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

/// <summary>General's tool packages parts: the packages in General → Tools, their updates in General → Updates.</summary>
internal sealed class GeneralPackagesPart(Helm.ToolHost.Updates.ToolUpdater updater) : Helm.General.IGeneralPackagesPart
{
    // No developer mode on a phone: nothing under the list.
    public object? CreateView() => null;

    public Helm.General.IToolPackages? Packages { get; } = new PackagedToolPackages(updater);

    // A phone applies new versions when Helm next opens: no restart button.
    public Helm.General.IToolUpdates? Updates { get; } = new PackagedToolUpdates(updater, restart: null);
}

/// <summary>The tool updates as General → Updates shows them.</summary>
internal sealed class PackagedToolUpdates(Helm.ToolHost.Updates.ToolUpdater updater, Func<Task>? restart) : Helm.General.IToolUpdates
{
    public IReadOnlyList<Helm.General.ToolUpdateLine> Lines =>
        updater.Status().Select(s => new Helm.General.ToolUpdateLine(s.Id, s.Name, s.Version, Enum.Parse<Helm.General.ToolUpdateKind>(s.State.ToString()), s.Target, s.Detail, s.AutoUpdate)).ToList();

    public DateTimeOffset? LastChecked => updater.LastChecked;

    public string? LastError => updater.LastError;

    public string Channel => updater.Channel;

    public bool CanRestart => restart is not null;

    public async Task CheckAsync() => await updater.CheckAsync(CancellationToken.None).ConfigureAwait(true);

    public Task RestartAsync() => restart?.Invoke() ?? Task.CompletedTask;

    public Task UpdateNowAsync(string id) => updater.UpdateNowAsync(id);

    public void SetAutoUpdate(string id, bool on) => updater.SetAutoUpdate(id, on);

    public event EventHandler? Changed
    {
        add => updater.Changed += value;
        remove => updater.Changed -= value;
    }
}

/// <summary>The tool packages as General → Tools lists them (a line and a ⋯ menu on each tool's row).</summary>
internal sealed class PackagedToolPackages : Helm.General.IToolPackages
{
    private readonly Helm.ToolHost.Updates.ToolUpdater _updater;
    private readonly Helm.ToolHost.Dev.ToolDeveloper? _developer;

    public PackagedToolPackages(Helm.ToolHost.Updates.ToolUpdater updater, Helm.ToolHost.Dev.ToolDeveloper? developer = null)
    {
        _updater = updater;
        _developer = developer;
        updater.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        if (developer is not null) developer.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    private ToolRuntime Runtime => _updater.Runtime;

    public IReadOnlyList<Helm.General.ToolPackageInfo> Packages() =>
        Runtime.Entries().Select(e => new Helm.General.ToolPackageInfo(e.Id, e.Name, e.Version, e.Running, e.Versions, e.Problem, e.Loaded, e.Removed,
            _developer?.Session(e.Id) is { } session ? Helm.ToolHost.Dev.ToolDevelopFlow.Describe(session) : e.Development ? "a build of its source" : null)).ToList();

    public void UseVersion(string id, string version)
    {
        Runtime.UseVersion(id, version);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<string?> RemoveAsync(string id)
    {
        var problem = await Runtime.RemoveAsync(id).ConfigureAwait(true);
        Changed?.Invoke(this, EventArgs.Empty);
        return problem;
    }

    public void Restore(string id)
    {
        Runtime.Restore(id);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool CanDevelop => _developer is not null;

    public Task<string?> DevelopAsync(string id, string name, Avalonia.Controls.TopLevel top, Func<string, Task<bool>> confirm) =>
        _developer is null ? Task.FromResult<string?>(null) : Helm.ToolHost.Dev.ToolDevelopFlow.PickAndTurnOnAsync(top, _developer, id, name, confirm);

    public Task TurnOffDevelopmentAsync(string id) => _developer?.TurnOffAsync(id) ?? Task.CompletedTask;

    public event EventHandler? Changed;
}
