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
    private ToolData? _data;
    private IReadOnlyList<IToolBackground>? _background;

    private ToolInstance(IHelmTool tool, ToolLoadContext loadContext, string version, bool development, bool realData = false)
    {
        UsesRealData = development && realData;
        _tool = tool;
        LoadContext = loadContext;
        Info = tool.Info;
        Version = version;
        IsDevelopment = development;
    }

    public ToolInfo Info { get; }

    public string Version { get; }

    private IToolShell? _shell;
    private ToolWindows? _windows;

    public bool IsDevelopment { get; }

    /// <summary>
    /// A developer-mode build on the real data, settings and folder instead of a copy (Hùng's choice per tool: Novel Reader
    /// on his PC keeps its library as it is). The tool then sees an ordinary run (its context says not in development).
    /// </summary>
    public bool UsesRealData { get; }

    public ToolLoadContext LoadContext { get; }

    public bool IsStarted => _services is not null;

    /// <summary>Loads the entry assembly and makes its <see cref="IHelmTool"/>. Cheap: nothing of the tool runs but its constructor.</summary>
    /// <exception cref="ToolPackageException">No single public IHelmTool, or its id differs from <paramref name="expectedId"/>.</exception>
    /// <param name="development">A developer-mode build: it runs on the tool's test data.</param>
    /// <param name="collectible">Its load context can be unloaded (always for a developer-mode build).</param>
    /// <param name="realData">With <paramref name="development"/>: the build runs on the real data, not a copy.</param>
    public static ToolInstance Load(string entryPath, string version, string? expectedId, bool development = false, bool collectible = false,
        bool realData = false)
    {
        var context = new ToolLoadContext($"tool:{Path.GetFileNameWithoutExtension(entryPath)}:{version}", Path.GetDirectoryName(entryPath)!, collectible: development || collectible);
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
            return new ToolInstance(tool, context, version, development, realData);
        }
        catch
        {
            if (context.IsCollectible) context.Unload();
            throw;
        }
    }

    /// <summary>
    /// A tool compiled into the app instead of loaded from a package (<see cref="BuiltInTool"/>): the same context and
    /// services, its assemblies the app's own.
    /// </summary>
    /// <exception cref="ToolPackageException">The tool's id is not valid.</exception>
    public static ToolInstance Of(IHelmTool tool, string version)
    {
        if (!ToolInfo.IsValidId(tool.Info.Id)) throw new ToolPackageException($"Bad tool id “{tool.Info.Id}”.");
        return new ToolInstance(tool, new ToolLoadContext($"tool:{tool.Info.Id}:built-in", AppContext.BaseDirectory), version, development: false);
    }

    public static ToolInstance Load(ToolCandidate candidate, bool collectible = false) =>
        Load(candidate.EntryPath, candidate.Manifest.Version, candidate.Manifest.Id, development: false, collectible);

    /// <summary>
    /// Builds the tool's services (once). <paramref name="host"/> is Helm's container: the sync engine, paths and logging
    /// come from it; <paramref name="shell"/> and <paramref name="platform"/> from the platform. In developer mode the
    /// tool's data and settings are its fork (<see cref="ToolForks"/>), never the real ones.
    /// </summary>
    public void Start(IServiceProvider host, IToolShell shell, string platform)
    {
        if (_services is not null) return;
        var paths = host.GetRequiredService<HelmPaths>();
        var loggers = host.GetRequiredService<ILoggerFactory>();
        string settingsDir;
        string storageDir;
        SyncEngine engine;
        ToolBlobs? blobs;
        var realBlobs = host.GetService<BlobStore>();
        // A former built-in tool's files go to the package's places first (developer mode copies them from there).
        ToolMoves.Apply(paths, Info.Id, loggers.CreateLogger("Helm.ToolHost.ToolMoves"));
        if (IsDevelopment && !UsesRealData)
        {
            var forks = host.GetRequiredService<ToolForks>();
            var fork = forks.Get(Info);
            engine = fork.Engine;
            settingsDir = forks.SettingsDirectory(Info.Id);
            storageDir = Path.Combine(forks.Directory(Info.Id), "files");
            // New files stay in the fork; files of copied records are read from the real store.
            blobs = new ToolBlobs(fork.Blobs, realBlobs);
        }
        else
        {
            engine = host.GetRequiredService<SyncEngine>();
            settingsDir = paths.ModuleDataDirectory(Info.Id);
            storageDir = Path.Combine(settingsDir, "files");
            blobs = realBlobs is null ? null : new ToolBlobs(realBlobs);
        }
        var platformParts = shell as IToolPlatform;
        _shell = shell;
        _windows = new ToolWindows(Info.Id, platformParts?.Windows);
        var data = _data = new ToolData(Info, engine, loggers);
        _context = new ToolContext(Info, data, new ToolSettings(settingsDir), new ToolMcp(Info), shell, platform, IsDevelopment && !UsesRealData, IsDevelopment ? "dev" : Version);

        var services = new ServiceCollection();
        services.AddSingleton(loggers);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton<IToolContext>(_context);
        services.AddSingleton(_context.Info);
        services.AddSingleton(_context.Data);
        services.AddSingleton(_context.Settings);
        services.AddSingleton(_context.Mcp);
        services.AddSingleton(shell);
        services.AddSingleton<IToolFiles>(new ToolFiles(LoadContext.Directory));
        // SDK 1.3
        services.AddSingleton<Sdk.Data.IToolStorage>(new ToolStorage(storageDir));
        if (blobs is not null)
        {
            services.AddSingleton<Sdk.Data.IToolBlobs>(blobs);
            services.AddSingleton<Sdk.Data.IToolBlobCache>(blobs); // SDK 1.5
        }
        services.AddSingleton<Sdk.Shell.IToolNavigation>(new ToolNavigation(Info.Id, shell));
        services.AddSingleton<Sdk.Shell.IToolWindows>(_windows);
        services.AddSingleton<Sdk.Shell.IToolWebView>(new ToolWebView(platformParts?.WebView));
        // SDK 1.5
        services.AddSingleton<Sdk.Shell.IToolNotifications>(new ToolNotifications(shell));
        services.AddSingleton<Sdk.Shell.IToolDevice>(new ToolDevice(platformParts?.DeviceName ?? Environment.MachineName));
        services.AddSingleton<Sdk.Shell.IToolCapture>(new ToolCapture(() => platformParts?.CaptureTargets ?? []));
        // SDK 1.4: releasing, for the Deploy tool only; a build from source (developer mode) only reaches the test repository.
        if (Info.Id == ToolReleaseGate.ToolId && platformParts?.Releases is { } releases)
        {
            var development = IsDevelopment;
            services.AddSingleton<Sdk.Releasing.IReleaseGate>(new ToolReleaseGate(
                development ? releases.Sandbox : () => releases.Real, development, releases.OpenSettings));
        }
        _tool.ConfigureServices(services, _context);
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    /// <summary>
    /// The tool's services once started, for what the platform makes itself and the tool cannot hand over (Android's
    /// accessibility and media services of a built-in tool); null before.
    /// </summary>
    public IServiceProvider? Services => _services;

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

    /// <summary>Whether the tool's background work runs (<see cref="StartBackgroundAsync"/>).</summary>
    public bool IsBackgroundRunning => _background is not null;

    /// <summary>
    /// Starts the tool's background work (<see cref="IToolBackground"/>), once. A part that fails is logged and the
    /// others go on; the first failure is returned (null when all started).
    /// </summary>
    public async Task<string?> StartBackgroundAsync(ILogger logger, CancellationToken ct = default)
    {
        var services = _services ?? throw new InvalidOperationException("The tool is not started.");
        if (_background is not null) return null;
        var parts = _background = services.GetServices<IToolBackground>().ToList();
        string? problem = null;
        foreach (var part in parts)
        {
            try
            {
                await part.StartAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Tool {Id} {Version}: {Part} did not start", Info.Id, Version, part.GetType().Name);
                problem ??= ex.GetBaseException().Message;
            }
        }
        return problem;
    }

    /// <summary>
    /// The tool is being removed: stops its background work, then lets it undo what it set up outside Helm
    /// (<see cref="IToolRemoval"/>). Returns the first failure (null when all went well); the removal goes on either way.
    /// </summary>
    public async Task<string?> RemoveAsync(ILogger logger, CancellationToken ct = default)
    {
        await StopBackgroundAsync(logger).ConfigureAwait(false);
        if (_services is not { } services) return null;
        string? problem = null;
        foreach (var part in services.GetServices<IToolRemoval>())
        {
            try
            {
                await part.RemoveAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Tool {Id} {Version}: {Part} did not finish removing", Info.Id, Version, part.GetType().Name);
                problem ??= ex.GetBaseException().Message;
            }
        }
        return problem;
    }

    /// <summary>Stops the tool's background work, if it runs.</summary>
    public async Task StopBackgroundAsync(ILogger? logger = null)
    {
        var parts = Interlocked.Exchange(ref _background, null);
        if (parts is null) return;
        foreach (var part in parts.Reverse())
        {
            try
            {
                await part.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Tool {Id} {Version}: {Part} did not stop cleanly", Info.Id, Version, part.GetType().Name);
            }
        }
    }

    public void Dispose()
    {
        // Background work holds hooks and threads: it stops before the tool's services and load context go.
        if (_background is not null && !StopBackgroundAsync().Wait(TimeSpan.FromSeconds(5)))
            _background = null;
        // The tool's windows show its controls: they go before its load context does.
        if (_windows is { } windows && _shell is { } shell) shell.Post(windows.CloseAll);
        _windows = null;
        _services?.Dispose();
        _services = null;
        _data?.Dispose();
        _data = null;
        _context = null;
        if (LoadContext.IsCollectible) LoadContext.Unload();
    }

    private sealed record ToolContext(ToolInfo Info, Sdk.Data.IToolData Data, Sdk.Data.IToolSettings Settings, IToolMcp Mcp,
        IToolShell Shell, string Platform, bool IsDevelopment, string Version) : IToolContext;
}
