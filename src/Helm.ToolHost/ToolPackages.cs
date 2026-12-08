using Helm.Core.Mcp;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>A packaged tool as General → Tools lists it.</summary>
public sealed record ToolCatalogEntry(string Id, string Name, string? Version, IReadOnlyList<string> Versions, string? PreviousVersion, string? Problem, bool Loaded);

/// <summary>The packaged tools of this run: what loaded, what did not and why, and the versions to fall back to.</summary>
public sealed class ToolCatalog(ToolPackageStore store, IReadOnlyDictionary<string, ToolInstance> loaded, IReadOnlyDictionary<string, string> loadProblems)
{
    public ToolPackageStore Store { get; } = store;

    public IReadOnlyDictionary<string, ToolInstance> Loaded { get; } = loaded;

    public IReadOnlyList<ToolCatalogEntry> Entries() => Store.Entries().Select(e =>
    {
        Loaded.TryGetValue(e.Id, out var tool);
        loadProblems.TryGetValue(e.Id, out var problem);
        return new ToolCatalogEntry(e.Id, tool?.Info.Name ?? e.Id, e.Current, e.Versions, Store.PreviousVersion(e.Id), problem ?? e.Problem, tool is not null);
    }).ToList();
}

public static class ToolPackages
{
    /// <summary>
    /// Finds the packaged tools before Helm's services are built: installs what waits in the inboxes, verifies and loads
    /// each tool's version in use (falling back to older ones), and registers for each loaded tool its sync group, its
    /// MCP provider and, through <paramref name="addModule"/>, the platform's menu module. Never throws: a tool that
    /// does not load is listed in <see cref="ToolCatalog"/> with the reason.
    /// </summary>
    /// <param name="ensureStarted">The platform's way to start a tool (it knows the shell): used by the MCP provider.</param>
    /// <param name="log">Helm's services are not built yet: the platform's logger for this step.</param>
    public static ToolCatalog Add(IServiceCollection services, HelmPaths paths, string platform, IEnumerable<string>? extraInboxes,
        Action<IServiceCollection, ToolInstance> addModule, Func<IServiceProvider, ToolInstance, Action> ensureStarted, ILogger log)
    {
        var store = new ToolPackageStore(Path.Combine(paths.Root, "tool-packages"), platform, ToolTrust.Keys, log);
        var loaded = new Dictionary<string, ToolInstance>(StringComparer.Ordinal);
        var problems = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            store.ProcessInboxes(extraInboxes);
            foreach (var candidate in store.Candidates())
            {
                try
                {
                    var tool = ToolInstance.Load(candidate);
                    loaded[tool.Info.Id] = tool;
                    services.AddSyncGroup(tool.Info.DataPrefix, tool.Info.Name);
                    services.AddSingleton<IMcpToolProvider>(sp => new ToolMcpProvider(tool, ensureStarted(sp, tool)));
                    addModule(services, tool);
                    log.LogInformation("Tool {Id} {Version} loaded", tool.Info.Id, tool.Version);
                }
                catch (Exception ex)
                {
                    problems[candidate.Manifest.Id] = ex.GetBaseException().Message;
                    store.RecordFailure(candidate.Manifest.Id, ex.GetBaseException().Message);
                    log.LogError(ex, "Tool {Id} {Version} did not load", candidate.Manifest.Id, candidate.Manifest.Version);
                }
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Tool packages could not be read");
        }
        var catalog = new ToolCatalog(store, loaded, problems);
        services.AddSingleton(catalog);
        return catalog;
    }
}
