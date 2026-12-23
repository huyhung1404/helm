using Helm.Core.Modules;
using Helm.Sdk;
using Helm.Sdk.Shell;
using Helm.ToolHost;
using Helm.Tools.NovelReader.Playback;
using Helm.Tools.NovelReader.Platform;
using Helm.Tools.NovelReader.Speech;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.NovelReader;

public static class NovelReaderServices
{
    /// <summary>
    /// Novel Reader stays built into the Android app until the phone gets its package (docs/tool-packages.md P5): the
    /// same tool as the PC's package, hosted by <see cref="BuiltInTool"/> on the same SDK context, with what only the
    /// phone has. <see cref="NovelReaderModule"/> puts it in the drawer.
    /// </summary>
    public static IServiceCollection AddNovelReaderModule(this IServiceCollection services, Func<IServiceProvider, IToolShell> shell) =>
        services
            .AddBuiltInTool(NovelReaderIds.Info, sp => new AndroidNovelReaderTool(sp), "android", shell)
            .AddAndroidModule<NovelReaderModule, NovelReaderContentPage>()
            .AddTransient<NovelReaderContentPage>();
}

/// <summary>Novel Reader's services on Android: the shared core, and the phone's voices, player, pickers and Novel Lens.</summary>
/// <param name="helm">Helm's own services, which a tool built into the app may use (a package never could).</param>
public sealed class AndroidNovelReaderTool(IServiceProvider helm) : IHelmTool
{
    public ToolInfo Info => NovelReaderIds.Info;

    public void ConfigureServices(IServiceCollection services, IToolContext context) =>
        services
            // What the shared core asks the app for (Host/NovelHost.cs), from Helm's services.
            .AddSingleton<Host.IUiDispatcher>(new HelmUi(helm.GetRequiredService<Helm.Core.Services.IUiDispatcher>()))
            .AddSingleton<Host.IClipboardService>(new HelmClipboard(helm.GetRequiredService<Helm.Shell.Services.IClipboardService>()))
            .AddSingleton<Host.IDialogService>(new HelmDialogs(helm.GetRequiredService<Helm.Shell.Services.IDialogService>()))
            .AddSingleton<Host.IDeviceInfo>(new HelmDevice(helm.GetRequiredService<Helm.Shell.Services.IDeviceInfo>()))
            .AddSingleton<Host.IProcessLauncher>(new HelmLauncher(helm.GetRequiredService<Helm.Core.Services.IProcessLauncher>()))
            .AddSingleton<INovelPlatform, AndroidNovelPlatform>()
            // The phone's own voices (Google's Vietnamese ones, offline); the shared core adds VieNeu's.
            .AddSingleton<AndroidTtsEngine>()
            .AddSingleton<ISpeechEngine>(sp => sp.GetRequiredService<AndroidTtsEngine>())
            // The player, with the background service, its notification and the lock-screen controls.
            .AddSingleton<AndroidAudioOutput>()
            .AddSingleton<IAudioOutput>(sp => sp.GetRequiredService<AndroidAudioOutput>())
            // A long press on a word in study mode (and on Novel Lens) says it in Mandarin, through a player of its own.
            .AddSingleton<IClipPlayer, AndroidClipPlayer>()
            .AddSingleton<WordPronouncer>()
            .AddNovelReaderCore(context)
            // Novel Lens (an accessibility service, Lens/LensService): the reading app's pages in study form.
            .AddSingleton<Lens.LensTranslator>();

    private sealed class HelmUi(Helm.Core.Services.IUiDispatcher ui) : Host.IUiDispatcher
    {
        public bool CheckAccess() => ui.CheckAccess();

        public void Post(Action action) => ui.Post(action);

        public Task InvokeAsync(Action action) => ui.InvokeAsync(action);
    }

    private sealed class HelmClipboard(Helm.Shell.Services.IClipboardService clipboard) : Host.IClipboardService
    {
        public void SetText(string text) => clipboard.SetText(text);
    }

    private sealed class HelmDialogs(Helm.Shell.Services.IDialogService dialogs) : Host.IDialogService
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirmText) => dialogs.ConfirmAsync(title, message, confirmText);
    }

    private sealed class HelmDevice(Helm.Shell.Services.IDeviceInfo device) : Host.IDeviceInfo
    {
        public string DeviceName => device.DeviceName;
    }

    private sealed class HelmLauncher(Helm.Core.Services.IProcessLauncher launcher) : Host.IProcessLauncher
    {
        public void OpenFolder(string path) => launcher.OpenFolder(path);

        public void OpenUrl(string url) => launcher.OpenUrl(url);
    }
}
