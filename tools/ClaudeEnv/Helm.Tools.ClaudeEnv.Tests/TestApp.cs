using Avalonia;
using Avalonia.Headless;
using Helm.Core.Ui;

[assembly: AvaloniaTestApplication(typeof(Helm.Tools.ClaudeEnv.Tests.TestApp))]

namespace Helm.Tools.ClaudeEnv.Tests;

/// <summary>The app the view's tests run in: Helm's theme, real text layout (Skia + HarfBuzz), no window on screen.</summary>
public sealed class TestApp : Application
{
    public override void Initialize() => Styles.Add(new HelmTheme());

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseSkia().UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
