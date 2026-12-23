using Helm.Core.Mcp;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Sdk.Shell;
using Helm.ToolHost.Dev;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>A packaged tool as General → Tools lists it.</summary>
/// <param name="Development">It runs a developer-mode build of its source.</param>
/// <param name="Version">The version in use from Helm's next start (the store's current one).</param>
/// <param name="Running">The version running now (null: not loaded this run).</param>
/// <param name="Removed">The user removed it: it leaves at Helm's next start (or has left), and no longer updates.</param>
public sealed record ToolCatalogEntry(string Id, string Name, string? Version, IReadOnlyList<string> Versions, string? PreviousVersion, string? Problem,
    bool Loaded, bool Development = false, string? Running = null, bool Removed = false);

/// <summary>What General → Tools' "Tool packages" card lists and does: <see cref="ToolRuntime"/> in Helm, made-up tools in the Gallery.</summary>
public interface IToolPackagesSource
{
    IReadOnlyList<ToolCatalogEntry> Entries();

    /// <summary>The tool's icon as the menu shows it; null when it is not in the menu this run.</summary>
    Avalonia.Media.IImage? Icon(string id);

    /// <summary>Helm uses this installed version from its next start.</summary>
    void UseVersion(string id, string version);

    /// <summary>
    /// Removes the tool: it undoes what it set up outside Helm now, and leaves the menu at Helm's next start; its data
    /// stays. Returns what went wrong while undoing (null when nothing did); the tool is removed either way.
    /// </summary>
    Task<string?> RemoveAsync(string id);

    /// <summary>Undoes a removal: the tool stays, or the next update check installs it again.</summary>
    void Restore(string id);
}

/// <summary>The packaged tools of this run: what loaded, what did not and why, and the versions to fall back to.</summary>
public sealed class ToolCatalog(ToolPackageStore store, IReadOnlyDictionary<string, ToolSlot> slots, IReadOnlyDictionary<string, string> loadProblems)
{
    public ToolPackageStore Store { get; } = store;

    /// <summary>The tools in the menu this run, by id.</summary>
    public IReadOnlyDictionary<string, ToolSlot> Slots { get; } = slots;

    public IReadOnlyList<ToolCatalogEntry> Entries()
    {
        var entries = Store.Entries().Select(e =>
        {
            Slots.TryGetValue(e.Id, out var slot);
            loadProblems.TryGetValue(e.Id, out var problem);
            var tool = slot?.Current;
            return new ToolCatalogEntry(e.Id, tool?.Info.Name ?? e.Name ?? e.Id, e.Current, e.Versions, Store.PreviousVersion(e.Id), problem ?? e.Problem,
                tool is not null, tool?.IsDevelopment == true, tool is { IsDevelopment: false } ? tool.Version : null, e.Removed);
        }).ToList();
        // Tools that are only a developer-mode build (no package installed).
        foreach (var slot in Slots.Values.Where(s => entries.All(e => e.Id != s.Id)))
            entries.Add(new ToolCatalogEntry(slot.Id, slot.Current.Info.Name, null, [], null, null, true, slot.Current.IsDevelopment));
        return entries;
    }
}

public static class ToolPackages
{
    /// <summary>
    /// Finds the packaged tools before Helm's services are built: installs what waits in the inboxes, verifies and loads
    /// each tool's version in use (falling back to older ones), and registers for each loaded tool its sync group, its
    /// MCP provider and, through <paramref name="addModule"/>, the platform's menu module. Never throws: a tool that
    /// does not load is listed in <see cref="ToolCatalog"/> with the reason.
    /// </summary>
    /// <param name="shell">The platform's <see cref="IToolShell"/>, from Helm's services.</param>
    /// <param name="development">This platform has developer mode (a PC): the last build of each tool in developer
    /// mode runs in place of its package, packages load so they can be swapped, and <see cref="ToolDeveloper"/> is
    /// registered (the platform calls its Start once Helm runs).</param>
    /// <param name="log">Helm's services are not built yet: the platform's logger for this step.</param>
    public static ToolCatalog Add(IServiceCollection services, HelmPaths paths, string platform, IEnumerable<string>? extraInboxes,
        Action<IServiceCollection, ToolSlot> addModule, Func<IServiceProvider, IToolShell> shell, bool development, ILogger log)
    {
        var store = new ToolPackageStore(Path.Combine(paths.Root, "tool-packages"), platform, ToolTrust.Keys, log);
        var registry = new ToolDevRegistry(Path.Combine(paths.Root, "dev"));
        var slots = new Dictionary<string, ToolSlot>(StringComparer.Ordinal);
        var problems = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (development) AddDevelopmentBuilds(registry, slots, log);
            store.ProcessInboxes(extraInboxes);
            foreach (var candidate in store.Candidates())
            {
                if (slots.ContainsKey(candidate.Manifest.Id)) continue;
                try
                {
                    var tool = ToolInstance.Load(candidate, collectible: development);
                    slots[tool.Info.Id] = new ToolSlot(tool);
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

        foreach (var slot in slots.Values)
        {
            services.AddSyncGroup(slot.Current.Info.DataPrefix, slot.Current.Info.Name);
            services.AddSingleton<IMcpToolProvider>(sp => new ToolMcpProvider(slot, () => sp.GetRequiredService<ToolRuntime>().Pages(slot)));
            addModule(services, slot);
        }
        var catalog = new ToolCatalog(store, slots, problems);
        services.AddSingleton(catalog);
        services.AddSingleton(sp => new ToolRuntime(catalog, sp, shell(sp), platform, sp.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton(sp => new Updates.ToolUpdater(
            sp.GetRequiredService<ToolRuntime>(),
            new Updates.GitHubToolIndexSource(new HttpClient { Timeout = TimeSpan.FromMinutes(2) }),
            () => sp.GetRequiredService<ISettingsStoreFactory>().Get<GeneralSettings>(GeneralSettings.StoreId).Current.Updates.Channel == UpdateChannel.Preview
                ? Updates.ToolIndex.Preview
                : Updates.ToolIndex.Stable,
            ToolTrust.Keys,
            swapInPlace: development,
            sp.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton(sp => new ToolForks(paths, sp.GetRequiredService<SyncEngine>(), sp.GetRequiredService<ISecretProtector>(), sp.GetRequiredService<ILoggerFactory>()));
        if (development)
        {
            services.AddSingleton(registry);
            services.AddSingleton(sp => new ToolDeveloper(registry, sp.GetRequiredService<ToolRuntime>(), sp.GetRequiredService<ToolForks>(),
                sp.GetRequiredService<Updates.ToolUpdater>(), sp.GetRequiredService<ILoggerFactory>()));
            // Developer mode over MCP: an agent turns it on for a source folder (the user is asked every time).
            services.AddSingleton<IMcpToolProvider>(sp => new ToolDevMcpTools(sp.GetRequiredService<ToolDeveloper>(), catalog));
        }
        return catalog;
    }

    private static void AddDevelopmentBuilds(ToolDevRegistry registry, Dictionary<string, ToolSlot> slots, ILogger log)
    {
        foreach (var entry in registry.Tools)
        {
            try
            {
                var dll = Path.Combine(registry.BinDirectory(entry.Id), ToolBuilder.AssemblyNameOf(entry.Project) + ".dll");
                if (!File.Exists(dll)) continue;
                var tool = ToolInstance.Load(dll, "dev", entry.Id, development: true, realData: entry.RealData);
                slots[entry.Id] = new ToolSlot(tool);
                log.LogInformation("Tool {Id}: developer build from {Source}", entry.Id, entry.Source);
            }
            catch (Exception ex)
            {
                // The package (if any) runs instead; developer mode builds again once Helm runs.
                log.LogError(ex, "Tool {Id}: the developer build did not load", entry.Id);
            }
        }
    }
}
