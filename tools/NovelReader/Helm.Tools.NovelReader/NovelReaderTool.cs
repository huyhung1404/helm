using Helm.Sdk;
using Helm.Tools.NovelReader.Grammar;
using Helm.Tools.NovelReader.Host;
using Helm.Tools.NovelReader.Speech;
using Helm.Tools.NovelReader.Speech.VieNeu;
using Helm.Tools.NovelReader.Ui;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.NovelReader;

/// <summary>
/// Novel Reader, a tool package (docs/tool-packages.md P5), on Windows. The dictionaries load when a novel is opened and
/// are freed when the tool is turned off; in the background only <see cref="NovelSourceWatcher"/> runs, looking for new
/// chapters of the web novels that ask for it. The page is the shared <see cref="NovelReaderView"/>; its settings are a
/// sheet inside it. Built into Helm as "novel-reader" until 2026-12; Helm moves what it left on the PC (ToolMoves).
/// </summary>
public sealed class NovelReaderTool : IHelmTool
{
    public ToolInfo Info => NovelReaderIds.Info;

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        services
            // What the shared core asks the app for (Host/NovelHost.cs), from the SDK and Avalonia.
            .AddSingleton<IUiDispatcher>(new WindowsUi(context.Shell))
            .AddSingleton<IClipboardService, WindowsClipboard>()
            .AddSingleton<IDialogService, WindowsDialogs>()
            .AddSingleton<IProcessLauncher, WindowsLauncher>()
            .AddSingleton<IDeviceInfo>(sp => new ToolDevice(sp.GetRequiredService<Helm.Sdk.Shell.IToolDevice>()))
            // Windows voices (what reading falls back on before the VieNeu voice is downloaded) and the media player with
            // the system media controls. The VieNeu voice itself comes with the shared core.
            .AddSingleton<ISpeechEngine, WindowsSpeechEngine>()
            .AddSingleton<WindowsAudioOutput>()
            .AddSingleton<IAudioOutput>(sp => sp.GetRequiredService<WindowsAudioOutput>())
            // A long press on a word in study mode says it in Mandarin, through a player of its own.
            .AddSingleton<IClipPlayer, WindowsClipPlayer>()
            .AddSingleton<WordPronouncer>()
            // Word classes for colouring subjects, verbs and objects under the mouse (jieba's list, built into this package).
            .AddSingleton(_ => new WordClassDictionary(OpenWordClasses))
            // Scrape from web (Edge through DevTools), and the look for new chapters of web novels.
            .AddSingleton<NovelScraperService>()
            .AddSingleton<NovelScraperViewModel>()
            .AddSingleton<NovelSourceWatcher>()
            .AddNovelReaderCore(context)
            .AddSingleton(sp => new NovelReaderViewModel(
                sp.GetRequiredService<Library.NovelStore>(), sp.GetRequiredService<Dictionaries.DictionaryLibrary>(),
                sp.GetRequiredService<Helm.Sdk.Data.IToolSettingsStore<NovelReaderSettings>>(), sp.GetRequiredService<IUiDispatcher>(),
                sp.GetRequiredService<IDialogService>(), sp.GetRequiredService<IDeviceInfo>(), sp.GetRequiredService<SpeechCatalog>(),
                sp.GetRequiredService<IAudioOutput>(), sp.GetRequiredService<IProcessLauncher>(), sp.GetRequiredService<IClipboardService>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<NovelReaderViewModel>>(), vieneu: sp.GetRequiredService<VieNeuInstaller>(),
                pronouncer: sp.GetRequiredService<WordPronouncer>(), reports: sp.GetRequiredService<Reports.TranslationReportStore>(),
                capture: sp.GetRequiredService<Helm.Sdk.Shell.IToolCapture>()))
            .AddTransient<WindowsNovelReaderPageHost>()
            .AddTransient(sp =>
            {
                var host = sp.GetRequiredService<WindowsNovelReaderPageHost>();
                var view = new NovelReaderView(sp.GetRequiredService<NovelReaderViewModel>(), host, sp.GetRequiredService<IClipboardService>());
                host.View = view;
                return view;
            })
            .AddToolPage<NovelReaderView>()
            .AddToolBackground<NovelReaderBackground>();
    }

    internal static Stream OpenWordClasses() =>
        new System.IO.Compression.GZipStream(
            typeof(NovelReaderTool).Assembly.GetManifestResourceStream("Helm.Tools.NovelReader.word-classes.txt.gz")
                ?? throw new InvalidOperationException("The word classes are missing from the build."),
            System.IO.Compression.CompressionMode.Decompress);

    private sealed class ToolDevice(Helm.Sdk.Shell.IToolDevice device) : IDeviceInfo
    {
        public string DeviceName => device.Name;
    }
}

/// <summary>
/// What runs while the tool is on: the look for new chapters. Stopping it (the tool turned off, Helm exiting or
/// updating, a new version) stops reading aloud, saves where reading stopped and lets the VieNeu model go.
/// </summary>
internal sealed class NovelReaderBackground(NovelSourceWatcher watcher, NovelReaderViewModel viewModel, IUiDispatcher ui,
    VieNeuSpeechEngine voice) : IToolBackground
{
    public Task StartAsync(CancellationToken ct)
    {
        watcher.Start();
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        watcher.Stop();
        await ui.InvokeAsync(viewModel.Release).ConfigureAwait(false);
        voice.Release();
    }
}
