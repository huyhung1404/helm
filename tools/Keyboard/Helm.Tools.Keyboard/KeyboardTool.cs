using Helm.Sdk;
using Helm.Tools.Keyboard.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Keyboard;

/// <summary>
/// Helm Keyboard: type Vietnamese with Telex, go round English, Vietnamese and Chinese with one shortcut, and let every
/// app and web site keep the keyboard last used in it. Windows only. Was built into Helm until it became a package (its
/// data, "keyboard.apps", and its settings carry over).
/// </summary>
public sealed class KeyboardTool : IHelmTool
{
    // A bare keyboard: four keys, three below them offset by half a key, a space bar (the built-in tool's icon, in a 24 box).
    public ToolInfo Info { get; } = new("keyboard", "Helm Keyboard",
        "Type Vietnamese with Telex, go round English, Vietnamese and Chinese with one shortcut, and let every app and web site keep the keyboard you last used in it.",
        ToolGroup.WindowsAndDesktop,
        Icon: "M0 3.84 h3.84 v3.84 h-3.84 Z M6.72 3.84 h3.84 v3.84 h-3.84 Z M13.44 3.84 h3.84 v3.84 h-3.84 Z M20.16 3.84 h3.84 v3.84 h-3.84 Z "
            + "M3.36 10.08 h3.84 v3.84 h-3.84 Z M10.08 10.08 h3.84 v3.84 h-3.84 Z M16.8 10.08 h3.84 v3.84 h-3.84 Z "
            + "M3.36 16.32 h17.28 v3.84 h-17.28 Z",
        Color: "#F97316");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        services.AddSingleton<Desktop>();
        services.AddSingleton<IInputMethods, InputMethods>();
        services.AddSingleton<IBrowserSites, BrowserSites>();
        services.AddSingleton<LowLevelKeyboardHook>();
        services.AddSingleton<KeyboardApps>();
        services.AddSingleton<KeyboardInstaller>();
        services.AddSingleton<KeyboardIndicator>();
        var reports = new ReportsHolder();
        services.AddSingleton(reports);
        services.AddSingleton(sp => reports.Reports = new TypingReports(
            Path.Combine(sp.GetRequiredService<Helm.Sdk.Data.IToolStorage>().Directory, "typing-reports"), context.Version));
        services.AddToolBackground<KeyboardBackground>();
        services.AddToolRemoval<KeyboardToolRemoval>();
        services.AddSingleton<IKeyboardTool>(sp => sp.GetRequiredService<KeyboardBackground>());
        services.AddTransient(sp => new KeyboardViewModel(sp.GetRequiredService<IKeyboardTool>(), context.Shell.Post));
        services.AddTransient(sp => new KeyboardView(sp.GetRequiredService<KeyboardViewModel>()));
        services.AddSingleton(new ToolPage(typeof(KeyboardView)));
        KeyboardMcp.Register(context.Mcp, reports);
    }
}
