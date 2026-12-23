using Helm.Core.Mcp;
using Helm.Sdk;
using Helm.Sdk.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// A tool written for the SDK but compiled into the app rather than installed as a package: Novel Reader on Android
/// (until the phone gets its package) and the agent part of a tool in Fairy's connector. It gets the same
/// <see cref="IToolContext"/> as a package (its synced data, settings, folder, MCP tools), is started once, and offers
/// its MCP tools like Helm's own. Its background work starts with it and stops when it is disposed.
/// </summary>
public sealed class BuiltInTool(IHelmTool tool, IServiceProvider host, IToolShell shell, string platform, ILogger<BuiltInTool> logger)
    : IMcpToolProvider, IAsyncDisposable
{
    private readonly object _gate = new();
    private ToolInstance? _instance;
    private Task<string?>? _background;

    public ToolInfo Info { get; } = tool.Info;

    /// <summary>The tool, started (its services built, its background work on its way).</summary>
    public ToolInstance Instance
    {
        get
        {
            lock (_gate)
            {
                if (_instance is null)
                {
                    var instance = ToolInstance.Of(tool, "built-in");
                    instance.Start(host, shell, platform);
                    _instance = instance;
                    _background = instance.StartBackgroundAsync(logger);
                }
                return _instance;
            }
        }
    }

    /// <summary>Starts the tool now and waits for its background work to be on; the problem, or null.</summary>
    public Task<string?> StartAsync()
    {
        _ = Instance;
        return _background ?? Task.FromResult<string?>(null);
    }

    public string? ModuleId => Info.Id;

    public IEnumerable<McpTool> Tools => Instance.McpTools.Select(t => new McpTool(t.Name, t.Description, t.InputSchema, t.Run)
    {
        ReadOnly = t.ReadOnly,
        Destructive = t.Destructive,
    });

    public async ValueTask DisposeAsync()
    {
        ToolInstance? instance;
        lock (_gate) instance = _instance;
        if (instance is null) return;
        await instance.StopBackgroundAsync(logger).ConfigureAwait(false);
        instance.Dispose();
    }
}

/// <summary>A shell with no screen (Fairy's connector): nothing to show, and work for the UI thread runs at once.</summary>
public sealed class HeadlessToolShell : IToolShell
{
    public void Notify(string title, string message)
    {
    }

    public void Post(Action action) => action();

    public void OpenTool(string id)
    {
    }
}

public static class BuiltInToolServices
{
    /// <summary>Registers <paramref name="tool"/> as a built-in tool, its MCP tools among Helm's (<see cref="IMcpToolProvider"/>).</summary>
    public static IServiceCollection AddBuiltInTool(this IServiceCollection services, IHelmTool tool, string platform, Func<IServiceProvider, IToolShell> shell) =>
        services.AddBuiltInTool(tool.Info, _ => tool, platform, shell);

    /// <summary>
    /// Registers a built-in tool made from Helm's services (<paramref name="tool"/> gets Helm's container: a tool built
    /// into an app may lean on the app's own services, which a package never sees).
    /// </summary>
    public static IServiceCollection AddBuiltInTool(this IServiceCollection services, ToolInfo info, Func<IServiceProvider, IHelmTool> tool, string platform,
        Func<IServiceProvider, IToolShell> shell)
    {
        services.AddSingleton(sp => new BuiltInTool(tool(sp), sp, shell(sp), platform, sp.GetRequiredService<ILogger<BuiltInTool>>()));
        // Listed in General → Sync (and the connector's selection) as a package is.
        Helm.Core.Sync.SyncServices.AddSyncGroup(services, info.DataPrefix, info.Name);
        services.AddSingleton<IMcpToolProvider>(sp => sp.GetServices<BuiltInTool>().First(t => t.Info.Id == info.Id));
        return services;
    }
}
