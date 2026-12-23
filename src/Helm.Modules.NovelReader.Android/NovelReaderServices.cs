using Helm.Core.Modules;
using Helm.Tools.NovelReader.Playback;
using Helm.Tools.NovelReader.Platform;
using Helm.Tools.NovelReader.Speech;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.NovelReader;

public static class NovelReaderServices
{
    public static IServiceCollection AddNovelReaderModule(this IServiceCollection services) =>
        services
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
            .AddNovelReaderCore()
            // Novel Lens (an accessibility service, Lens/LensService): the reading app's pages in study form.
            .AddSingleton<Lens.LensTranslator>()
            .AddAndroidModule<NovelReaderModule, NovelReaderContentPage>()
            .AddTransient<NovelReaderContentPage>();
}
