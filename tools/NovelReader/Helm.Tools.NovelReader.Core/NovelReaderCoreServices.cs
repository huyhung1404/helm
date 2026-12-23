using Helm.Sdk;
using Helm.Sdk.Data;
using Helm.Tools.NovelReader.Dictionaries;
using Helm.Tools.NovelReader.Host;
using Helm.Tools.NovelReader.Library;
using Helm.Tools.NovelReader.Reports;
using Helm.Tools.NovelReader.Speech;
using Helm.Tools.NovelReader.Speech.VieNeu;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.NovelReader;

public static class NovelReaderCoreServices
{
    /// <summary>
    /// The platform-neutral part of Novel Reader: <see cref="AddNovelReaderAgentCore"/>, the dictionaries, the voices
    /// and the page view model. The platform part calls this from its own registration, after registering its
    /// <see cref="IAudioOutput"/>, its own speech engines and the services of <see cref="Host"/> (IUiDispatcher…).
    /// </summary>
    public static IServiceCollection AddNovelReaderCore(this IServiceCollection services, IToolContext context)
    {
        services.AddNovelReaderAgentCore(context);
        services.AddSingleton<DictionaryLibrary>();
        // The VieNeu voices, running in Helm (downloaded once, on the user's word); platforms add their own engines
        // (Windows voices, the phone's) as ISpeechEngine too.
        services.AddSingleton(sp => new VieNeuInstaller(
            new VieNeuFiles(Path.Combine(sp.GetRequiredService<INovelFolders>().Root, "models", "vieneu-v3-turbo")),
            sp.GetRequiredService<ILogger<VieNeuInstaller>>()));
        services.AddSingleton<VieNeuSpeechEngine>();
        services.AddSingleton<ISpeechEngine>(sp => sp.GetRequiredService<VieNeuSpeechEngine>());
        // Edge's read-aloud service, only for Xiaoxiao saying a Chinese word pressed in study mode (no reading voices).
        services.AddSingleton<ISpeechEngine, EdgeSpeechEngine>();
        services.AddSingleton(sp => new SpeechCatalog(sp.GetServices<ISpeechEngine>()));
        services.TryAddSingleton<NovelReaderViewModel>();
        return services;
    }

    /// <summary>
    /// What an agent reaches without the reader: the synced collections (their names make the "novel." sync group), the
    /// novels' store (their texts are files, read only when asked), the reports of wrong translations, the device
    /// settings, and the tools for agents. <see cref="AddNovelReaderCore"/> adds the dictionaries, the voices and the
    /// page; Fairy's connector stops here (no dictionaries: a report comes without what Helm shows for it today, and
    /// names are looked for in Helm).
    /// </summary>
    public static IServiceCollection AddNovelReaderAgentCore(this IServiceCollection services, IToolContext context)
    {
        // Opened now, so the collections sync while the tool is on even before anything reads them.
        var data = context.Data;
        services.AddSingleton(data.Collection(NovelStore.BookOptions));
        services.AddSingleton(data.Collection(NovelStore.EntryOptions));
        services.AddSingleton(data.Collection(NovelStore.ProgressOptions));
        services.AddSingleton(data.Collection(DictionaryLibrary.Options));
        services.AddSingleton(data.Collection(TranslationReportStore.Options));
        services.AddSingleton(OpenSettings(context.Settings));
        services.AddSingleton<INovelFolders>(sp => new NovelFolders(sp.GetRequiredService<IToolStorage>().Directory));
        services.AddSingleton(sp => new NovelBlobs(sp.GetRequiredService<IToolBlobs>(), sp.GetRequiredService<IToolBlobCache>()));
        services.AddSingleton(sp => new NovelStore(
            sp.GetRequiredService<IToolCollection<NovelBook>>(),
            sp.GetRequiredService<IToolCollection<NovelEntry>>(),
            sp.GetRequiredService<IToolCollection<NovelProgress>>(),
            sp.GetRequiredService<NovelBlobs>()));
        services.AddSingleton(sp => new TranslationReportStore(sp.GetRequiredService<IToolCollection<TranslationReport>>()));

        // Tools for an AI (MCP: Helm, Fairy's connector). They are added now; what they read is made once the tool's
        // services are (NovelServices, filled when the tool starts).
        var started = new NovelServices();
        services.AddSingleton(started);
        services.AddToolBackground<NovelServices.Starter>();
        var mcp = context.Mcp;
        foreach (var tool in new NovelReaderMcpTools(started.Get<NovelStore>, started.Find<DictionaryLibrary>).Tools) mcp.Add(tool);
        foreach (var tool in new TranslationReportMcpTools(started.Get<TranslationReportStore>, started.Get<NovelStore>, started.Find<DictionaryLibrary>).Tools)
            mcp.Add(tool);
        return services;
    }

    /// <summary>The device settings (the store a built-in Novel Reader kept them in), upgraded to this version once.</summary>
    public static IToolSettingsStore<NovelReaderSettings> OpenSettings(IToolSettings settings)
    {
        var store = settings.Get<NovelReaderSettings>("settings");
        if (store.Current.Version < NovelReaderSettings.CurrentVersion)
            store.Update(s =>
            {
                s.Migrate(s.Version);
                s.Version = NovelReaderSettings.CurrentVersion;
            });
        return store;
    }

    private sealed class NovelFolders(string root) : INovelFolders
    {
        public string Root { get; } = root;
    }
}

/// <summary>
/// The tool's services once they are made, for what must be added before (its MCP tools). Filled by
/// <see cref="Starter"/>, the tool's background work, which Helm starts with the tool.
/// </summary>
public sealed class NovelServices
{
    private IServiceProvider? _provider;

    public IServiceProvider? Provider
    {
        get => Volatile.Read(ref _provider);
        set => Volatile.Write(ref _provider, value);
    }

    /// <exception cref="InvalidOperationException">The tool has not started yet.</exception>
    public T Get<T>() where T : notnull =>
        (Provider ?? throw new InvalidOperationException("Novel Reader is still starting: try again in a moment.")).GetRequiredService<T>();

    /// <summary>The service, or null when the tool has none (the connector has no dictionaries) or has not started.</summary>
    public T? Find<T>() where T : class => Provider?.GetService<T>();

    /// <summary>Hands the tool's services to <see cref="NovelServices"/> as the tool starts.</summary>
    public sealed class Starter(IServiceProvider provider, NovelServices services) : IToolBackground
    {
        public Task StartAsync(CancellationToken ct)
        {
            services.Provider = provider;
            return Task.CompletedTask;
        }

        public Task StopAsync() => Task.CompletedTask;
    }
}
