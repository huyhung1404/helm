using System.Collections.Concurrent;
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
        services.AddSingleton<ToolPagesRegistry>();
        services.AddSingleton<Helm.General.IGeneralPackagesPart, GeneralPackagesPart>();
        // Home and General show a packaged tool with its own icon (the built-in ones have theirs in Helm.ToolIcons).
        services.AddSingleton<Helm.Home.IToolIcons>(sp => new PackageAwareToolIcons(sp));
        ToolPackages.Add(services, paths, Platform, extraInboxes: null,
            addModule: (s, tool) => s.AddSingleton<IHelmModule>(sp => new PackagedToolModule(tool, sp.GetRequiredService<ToolPagesRegistry>().For(tool))),
            ensureStarted: (sp, tool) => sp.GetRequiredService<ToolPagesRegistry>().For(tool).EnsureStarted,
            logger);
    }
}

/// <summary>One <see cref="ToolPages"/> per tool, shared by its module and its MCP provider.</summary>
internal sealed class ToolPagesRegistry(IServiceProvider services, ToolCatalog catalog, WindowsToolShell shell, ILoggerFactory loggers)
{
    private readonly ConcurrentDictionary<string, ToolPages> _pages = new(StringComparer.Ordinal);

    public ToolPages For(ToolInstance tool) =>
        _pages.GetOrAdd(tool.Info.Id, _ => new ToolPages(tool, catalog, services, shell, PackagedTools.Platform, loggers.CreateLogger("Helm.ToolHost")));
}

/// <summary>A packaged tool in the Windows menu: its page comes from the package.</summary>
internal sealed class PackagedToolModule(ToolInstance tool, ToolPages pages) : HelmModuleBase
{
    private IImage? _icon;

    public override string Id => tool.Info.Id;
    public override string DisplayName => tool.Info.Name;
    public override string Description => tool.Info.Description;
    public override ModuleGroup Group => ToolLook.Group(tool.Info.Group);
    public override Symbol Icon => Symbol.Box;
    public override IImage? IconImage => _icon ??= ToolLook.Icon(tool.Info);
    public override IReadOnlyList<HotkeyDefinition> Hotkeys => [];

    public override Control CreatePage() => pages.Open();

    public override Task EnableAsync(CancellationToken ct) => Task.CompletedTask;

    public override Task DisableAsync() => Task.CompletedTask;
}

/// <summary>
/// IToolShell on Windows: the corner card, the UI thread, the shell's tabs. The shell's services are looked up when
/// used, not when this is made: a tool can be made while Helm starts (its MCP provider, on a background thread),
/// before the tray and the shell exist.
/// </summary>
internal sealed class WindowsToolShell(IServiceProvider services) : IToolShell
{
    public void Notify(string title, string message) => services.GetRequiredService<IUserNotifications>().Show(title, message);

    public void Post(Action action)
    {
        var dispatcher = services.GetRequiredService<IUiDispatcher>();
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Post(action);
    }

    public void OpenTool(string id) => services.GetRequiredService<IShellNavigation>().ShowTool(id);
}

/// <summary>General → Tools' tool packages part.</summary>
internal sealed class GeneralPackagesPart(ToolCatalog catalog) : Helm.General.IGeneralPackagesPart
{
    public object? CreateView() => ToolPackagesView.Create(catalog);
}

/// <summary>Helm.ToolIcons' picture of a built-in tool, else the module's own (a packaged tool's).</summary>
internal sealed class PackageAwareToolIcons(IServiceProvider services) : Helm.Home.IToolIcons
{
    public IImage? For(string moduleId) =>
        Helm.ToolIcons.ToolIcons.Of(moduleId) ?? services.GetRequiredService<IModuleHost>().Find(moduleId)?.IconImage;
}
