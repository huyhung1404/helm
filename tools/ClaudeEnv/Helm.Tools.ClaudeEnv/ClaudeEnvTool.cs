using Helm.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// Env Switch: which proxy or account Claude Code uses, for the whole PC and per project; running sessions take a change from
/// their next message, and the project's sessions or VS Code window can be restarted with it. A PC only.
/// </summary>
public sealed class ClaudeEnvTool : IHelmTool
{
    // A planet with its ring, and a small moon, filled in a 24 box.
    public ToolInfo Info { get; } = new("claude-env", "Env Switch", "Chọn proxy hoặc tài khoản cho Claude Code, riêng từng dự án.", ToolGroup.WindowsAndDesktop,
        Icon: "F1 M12 5 A7 7 0 0 1 18.6 9.6 C15.5 12.2 10.6 14.6 5.6 15.1 A7 7 0 0 1 12 5 Z M18.98 11.6 A7 7 0 0 1 7.1 17 C11.6 16.3 15.9 14.3 18.98 11.6 Z "
            + "M4.7 11.3 C2.4 13.6 1.2 15.8 2 17 C3.2 18.8 8.6 17.8 14 14.9 C19.4 12 23 8.3 22 6.4 C21.5 5.4 19.7 5.2 17.4 5.7 L18.2 6.8 C19.5 6.6 20.3 6.7 20.5 7.1 C21 8.1 17.8 11 13.3 13.4 C8.8 15.8 4.3 16.9 3.6 16 C3.2 15.4 3.7 14.2 4.9 12.8 Z "
            + "M5.5 3 A1.8 1.8 0 1 1 5.5 6.6 A1.8 1.8 0 1 1 5.5 3 Z",
        Color: "#9B6BFF");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var settings = context.Settings.Get<ClaudeEnvSettings>("claude-env");
        services.AddSingleton(sp => new ClaudeEnvBackend(new ProfileStore(settings), new WindowsApps(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            (sp.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance).CreateLogger("Helm.Tools.ClaudeEnv")));
        services.AddSingleton<IToolBackground>(sp => sp.GetRequiredService<ClaudeEnvBackend>());
        services.AddSingleton<IClaudeEnvBackend>(sp => sp.GetRequiredService<ClaudeEnvBackend>());
        services.AddTransient(sp => new ClaudeEnvViewModel(sp.GetRequiredService<IClaudeEnvBackend>()));
        services.AddToolPage<ClaudeEnvView>();
    }
}
