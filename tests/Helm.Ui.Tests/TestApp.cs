using Avalonia;
using Avalonia.Headless;
using Helm.Core.Ui;

[assembly: AvaloniaTestApplication(typeof(Helm.Ui.Tests.TestApp))]
// One app for all tests. The default sets up a new one per test, and work an earlier test left on another thread could
// take the new UI thread first: the next test then failed before its first line ("a different thread owns it").
[assembly: AvaloniaTestIsolation(AvaloniaTestIsolationLevel.PerAssembly)]

namespace Helm.Ui.Tests;

/// <summary>The app every headless test runs in: Helm's theme, real text layout (Skia + HarfBuzz), no window.</summary>
public sealed class TestApp : Application
{
    public override void Initialize() => Styles.Add(new HelmTheme());

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseSkia().UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
