using Avalonia.Controls;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Sdk;
using Helm.Sdk.Mcp;
using Helm.Sdk.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// A loaded tool: its load context, its <see cref="IHelmTool"/>, and (from <see cref="Start"/>) its own service
/// container and <see cref="IToolContext"/>. Helm's adapters (the menu module, the MCP provider) talk to this.
/// </summary>
public sealed class ToolInstance : IDisposable
{
    private readonly IHelmTool _tool;
    private ServiceProvider? _services;
    private ToolContext? _context;

    private ToolInstance(IHelmTool tool, ToolLoadContext loadContext, string version, bool development)
    {
        _tool = tool;
        LoadContext = loadContext;
        Info = tool.Info;
        Version = version;
        IsDevelopment = development;
    }

    public ToolInfo Info { get; }

    public string Version { get; }

    public bool IsDevelopment { get; }

    public ToolLoadContext LoadContext { get; }

    public bool IsStarted => _services is not null;

    /// <summary>Loads the entry assembly and makes its <see cref="IHelmTool"/>. Cheap: nothing of the tool runs but its constructor.</summary>
    /// <exception cref="ToolPackageException">No single public IHelmTool, or its id differs from <paramref name="expectedId"/>.</exception>
    public static ToolInstance Load(string entryPath, string version, string? expectedId, bool development = false)
    {
        var context = new ToolLoadContext($"tool:{Path.GetFileNameWithoutExtension(entryPath)}:{version}", Path.GetDirectoryName(entryPath)!, collectible: development);
        try
        {
            var assembly = context.LoadTool(entryPath);
            var types = assembly.GetExportedTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IHelmTool).IsAssignableFrom(t)).ToList();
            if (types.Count != 1) throw new ToolPackageException($"{Path.GetFileName(entryPath)} must have exactly one public IHelmTool (found {types.Count}).");
            var tool = (IHelmTool)(Activator.CreateInstance(types[0])
                ?? throw new ToolPackageException($"{types[0].FullName} could not be made."));
            if (!ToolInfo.IsValidId(tool.Info.Id)) throw new ToolPackageException($"Bad tool id “{tool.Info.Id}”.");
            if (expectedId is not null && tool.Info.Id != expectedId)
                throw new ToolPackageException($"The package is “{expectedId}” but its tool says “{tool.Info.Id}”.");
            return new ToolInstance(tool, context, version, development);
        }
        catch
        {
            if (development) context.Unload();
            throw;
        }
    }

    public static ToolInstance Load(ToolCandidate candidate) => Load(candidate.EntryPath, candidate.Manifest.Version, candidate.Manifest.Id);

    /// <summary>
    /// Builds the tool's services (once). <paramref name="host"/> is Helm's container: the sync engine, paths and logging
    /// come from it; <paramref name="shell"/> and <paramref name="platform"/> from the platform.
    /// </summary>
    public void Start(IServiceProvider host, IToolShell shell, string platform)
    {
        if (_services is not null) return;
        var paths = host.GetRequiredService<HelmPaths>();
        var loggers = host.GetRequiredService<ILoggerFactory>();
        var settingsDir = IsDevelopment
            ? Path.Combine(paths.Root, "dev", Info.Id, "settings")
            : paths.ModuleDataDirectory(Info.Id);
        var data = new ToolData(Info, host.GetRequiredService<SyncEngine>(), loggers);
        _context = new ToolContext(Info, data, new ToolSettings(settingsDir), new ToolMcp(Info), shell, platform, IsDevelopment, IsDevelopment ? "dev" : Version);

        var services = new ServiceCollection();
        services.AddSingleton(loggers);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton<IToolContext>(_context);
        services.AddSingleton(_context.Info);
        services.AddSingleton(_context.Data);
        services.AddSingleton(_context.Settings);
        services.AddSingleton(_context.Mcp);
        services.AddSingleton(shell);
        _tool.ConfigureServices(services, _context);
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    /// <summary>A new page of the tool.</summary>
    /// <exception cref="InvalidOperationException">Not started, or the tool registered no page.</exception>
    public Control CreatePage()
    {
        var services = _services ?? throw new InvalidOperationException("The tool is not started.");
        var page = services.GetService<ToolPage>() ?? throw new InvalidOperationException($"{Info.Name} has no page (AddToolPage).");
        return (Control)services.GetRequiredService(page.ViewType);
    }

    /// <summary>The MCP tools the tool added while starting.</summary>
    public IReadOnlyList<ToolMcpTool> McpTools => _context?.Mcp is ToolMcp mcp ? mcp.Tools : [];

    public void Dispose()
    {
        _services?.Dispose();
        _services = null;
        if (IsDevelopment) LoadContext.Unload();
    }

    private sealed record ToolContext(ToolInfo Info, Sdk.Data.IToolData Data, Sdk.Data.IToolSettings Settings, IToolMcp Mcp,
        IToolShell Shell, string Platform, bool IsDevelopment, string Version) : IToolContext;
}
