using Avalonia.Controls;
using Avalonia.Media;
using FluentIcons.Common;
using Helm.Core.Hotkeys;
using Helm.Core.Modules;
using Helm.Core.Services;
using Helm.Core.Settings;
using Helm.Sdk.Shell;
using Helm.ToolHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Extensions.Logging;

namespace Helm.App.Hosting;

/// <summary>Tool packages on Windows (docs/tool-packages.md): each loaded tool becomes a module of the menu.</summary>
internal static class PackagedTools
{
    public const string Platform = "windows";

    public static void Register(IServiceCollection services, HelmPaths paths)
    {
        var logger = new SerilogLoggerFactory(Serilog.Log.Logger).CreateLogger("Helm.ToolHost");
        services.AddSingleton<WindowsToolShell>();
        services.AddSingleton<ToolWindowHost>();
        // Releasing from Helm (General → Releases; SDK 1.4 IReleaseGate for the Deploy tool).
        services.AddSingleton<Helm.Shell.Windows.Deploy.ReleaseGates>();
        services.AddSingleton<Helm.General.IGeneralPackagesPart, GeneralPackagesPart>();
        // Home and General show a packaged tool with its own icon (the built-in ones have theirs in Helm.ToolIcons).
        services.AddSingleton<Helm.Home.IToolIcons>(sp => new PackageAwareToolIcons(sp));
        ToolPackages.Add(services, paths, Platform, extraInboxes: null,
            addModule: (s, slot) => s.AddSingleton<IHelmModule>(sp => new PackagedToolModule(slot, sp.GetRequiredService<ToolRuntime>())),
            shell: sp => sp.GetRequiredService<WindowsToolShell>(),
            development: true,
            logger);
    }

    /// <summary>Once Helm runs: tool updates are checked, and developer mode watches and builds the tools in it.</summary>
    public static void Start(IServiceProvider services)
    {
        try
        {
            services.GetRequiredService<Helm.ToolHost.Updates.ToolUpdater>().Start();
            services.GetRequiredService<Helm.ToolHost.Dev.ToolDeveloper>().Start();
        }
        catch (Exception ex)
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger("Helm.ToolHost").LogError(ex, "Developer mode did not start");
        }
    }
}

/// <summary>
/// A packaged tool in the Windows menu: its page comes from the version in use (a package, or in developer mode a
/// build of its source, with the DEV band).
/// </summary>
internal sealed class PackagedToolModule(ToolSlot slot, ToolRuntime runtime) : HelmModuleBase
{
    private IImage? _icon;

    public override string Id => slot.Id;
    public override string DisplayName => slot.Current.Info.Name;
    public override string Description => slot.Current.Info.Description;
    public override ModuleGroup Group => ToolLook.Group(slot.Current.Info.Group);
    public override Symbol Icon => Symbol.Box;
    public override IImage? IconImage => _icon ??= ToolLook.Icon(slot.Current.Info);
    public override IReadOnlyList<HotkeyDefinition> Hotkeys => [];

    public override Control CreatePage() => runtime.Pages(slot).Open(runtime.Developer);

    // Turned on: the tool's background work runs (IToolBackground; most tools have none and nothing starts).
    public override Task EnableAsync(CancellationToken ct) => runtime.Pages(slot).SetBackgroundAsync(true);

    public override Task DisableAsync() => runtime.Pages(slot).SetBackgroundAsync(false);
}

/// <summary>
/// IToolShell on Windows: the corner card, the UI thread, the shell's tabs; and what SDK 1.3 lends (windows of a
/// tool's own, web pages through WebView2). The shell's services are looked up when used, not when this is made: a tool
/// can be made while Helm starts (its MCP provider, on a background thread), before the tray and the shell exist.
/// </summary>
internal sealed class WindowsToolShell(IServiceProvider services) : IToolShell, IToolPlatform
{    public string DeviceName => services.GetRequiredService<Helm.Shell.Services.IDeviceInfo>().DeviceName;

    public IEnumerable<Helm.Core.Capture.ICaptureTarget> CaptureTargets
    {
        get
        {
            var host = services.GetRequiredService<Helm.Core.Modules.IModuleHost>();
            return Helm.Core.Capture.CaptureRouter.Available(services.GetServices<Helm.Core.Capture.ICaptureTarget>(), id => host.Find(id)?.IsEnabled == true);
        }
    }


    private readonly Lazy<bool> _webView = new(ToolWebPageHost.IsAvailable);

    public IToolWindowHost? Windows => services.GetRequiredService<ToolWindowHost>();

    public Func<Helm.Sdk.Shell.ToolWebPage, Control>? WebView => _webView.Value
        ? page => ToolWebPageHost.Create(page, Path.Combine(services.GetRequiredService<HelmPaths>().Root, "cache", "tools", "webview2"),
            services.GetRequiredService<ILoggerFactory>().CreateLogger("Helm.Tools.WebPage"))
        : null;

    public void Notify(string title, string message) => services.GetRequiredService<IUserNotifications>().Show(title, message);

    public void Notify(string title, string message, Action? onClick) => services.GetRequiredService<IUserNotifications>().Show(title, message, onClick);

    public void Post(Action action)
    {
        var dispatcher = services.GetRequiredService<IUiDispatcher>();
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Post(action);
    }

    public void OpenTool(string id) => services.GetRequiredService<IShellNavigation>().ShowTool(id);

    public ToolReleaseGates? Releases
    {
        get
        {
            var gates = services.GetRequiredService<Helm.Shell.Windows.Deploy.ReleaseGates>();
            return new ToolReleaseGates(gates.Real, () => gates.Sandbox,
                () => Post(() => services.GetRequiredService<Helm.Shell.Home.IHomeLinks>().OpenGeneral("release")));
        }
    }
}

/// <summary>General's tool packages parts: the packages in General → Tools, their updates in General → Updates.</summary>
internal sealed class GeneralPackagesPart(Helm.ToolHost.Updates.ToolUpdater updater, Helm.ToolHost.Dev.ToolDeveloper developer,
    IServiceProvider services) : Helm.General.IGeneralPackagesPart
{
    public object? CreateView() => Helm.ToolHost.Dev.ToolDevelopView.Create(updater.Runtime, developer);

    public Helm.General.IToolPackages? Packages { get; } = new PackagedToolPackages(updater, developer);

    public Helm.General.IToolUpdates? Updates { get; } =
        new PackagedToolUpdates(updater, () => services.GetRequiredService<Helm.App.Shell.ShellController>().RestartAsync());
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


/// <summary>Helm.ToolIcons' picture of a built-in tool, else the module's own (a packaged tool's).</summary>
internal sealed class PackageAwareToolIcons(IServiceProvider services) : Helm.Home.IToolIcons
{
    public IImage? For(string moduleId) =>
        Helm.ToolIcons.ToolIcons.Of(moduleId) ?? services.GetRequiredService<IModuleHost>().Find(moduleId)?.IconImage;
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
