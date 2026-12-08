using Helm.Shell.Windows;
using Helm.App.Shell;
using Helm.Core;
using Helm.Core.Services;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Helm.App.Hosting;

internal static class HelmHost
{
    public static IHost Build(HelmPaths paths, string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            DisableDefaults = true,
        });

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(dispose: false);

        // Velopack-aware location first so Core's TryAdd fallback is skipped.
        builder.Services.AddSingleton<Core.Services.IAppLocation, Updates.VelopackAppLocation>();

        // Core infrastructure (settings, hooks, hotkeys, window/monitor services, module registry)
        builder.Services.AddHelmCore(paths);

        // Helm's old AI records on the sync server: still known to sync, read by nothing.
        builder.Services.AddLeftoverAiCollections();

        // Modules — each module assembly exposes one registration extension.
        HelmModules.Register(builder.Services);
        // Tools from packages (docs/tool-packages.md): installed ones, after what waits in the inbox.
        PackagedTools.Register(builder.Services, paths);

        // Shell services
        builder.Services.AddSingleton<Core.Services.IUiDispatcher, UiDispatcher>();
        builder.Services.AddSingleton<ThemeService>();
        builder.Services.AddSingleton<AppShellHost>();
        builder.Services.AddSingleton<IShellNavigation>(sp => sp.GetRequiredService<AppShellHost>());
        builder.Services.AddSingleton<Helm.Shell.Windows.IShellWindowsHost>(sp => sp.GetRequiredService<AppShellHost>());
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<IClipboardService, ClipboardService>();
        builder.Services.AddSingleton<IDeviceInfo, DeviceInfo>();
        builder.Services.AddSingleton<TrayService>();
        builder.Services.AddSingleton<IUserNotifications>(sp => sp.GetRequiredService<TrayService>());
        builder.Services.AddSingleton<ShellController>();
        builder.Services.AddSingleton<Updates.VelopackUpdateService>();
        builder.Services.AddSingleton<Core.Services.IUpdateService>(sp => sp.GetRequiredService<Updates.VelopackUpdateService>());

        // Helm's MCP server: the tools of the modules that are on, for AI agents (Claude Code, VS Code, any MCP client).
        // Calls that change things ask first by Helm's policy (docs/mcp-security.md); the activity log stays on this device.
        builder.Services.AddSingleton<Mcp.McpConsentService>();
        builder.Services.AddSingleton(sp => new Core.Mcp.McpConsentPolicy(
            sp.GetRequiredService<Mcp.McpConsentService>(),
            new Core.Mcp.McpActivityLog(Core.Mcp.McpActivityLog.FileIn(paths)),
            () => sp.GetRequiredService<ISettingsStoreFactory>().Get<Core.Mcp.McpSettings>(Core.Mcp.McpSettings.StoreId).Current.AskBeforeChanges,
            () => Environment.IsPrivilegedProcess,
            notify: (title, message) => sp.GetRequiredService<IUserNotifications>().Show(title, message)));
        builder.Services.AddSingleton<Core.Mcp.IMcpConsent>(sp => sp.GetRequiredService<Core.Mcp.McpConsentPolicy>());
        builder.Services.AddSingleton(sp =>
        {
            var host = new Core.Mcp.McpPipeHost(paths, () =>
            {
                var settings = sp.GetRequiredService<ISettingsStoreFactory>().Get<Core.Mcp.McpSettings>(Core.Mcp.McpSettings.StoreId).Current;
                if (!settings.Enabled) return null;
                var modules = sp.GetRequiredService<Core.Modules.IModuleHost>();
                var tools = sp.GetServices<Core.Mcp.IMcpToolProvider>()
                    .Where(p => p.ModuleId is not { } id || modules.Find(id)?.IsEnabled == true)
                    .SelectMany(p => p.Tools)
                    .Where(t => settings.AllowChanges || t.ReadOnly);
                return new Core.Mcp.McpServer(tools, Helm.Shell.Services.AppInfo.Version, Core.Mcp.McpEndpoint.Instructions,
                    sp.GetRequiredService<ILoggerFactory>().CreateLogger<Core.Mcp.McpServer>(), sp.GetRequiredService<Core.Mcp.IMcpConsent>());
            }, sp.GetRequiredService<ILogger<Core.Mcp.McpPipeHost>>());
            // "Allow for this session" ends with the connection it was given to.
            var policy = sp.GetRequiredService<Core.Mcp.McpConsentPolicy>();
            host.ConnectionsChanged += (_, _) => policy.KeepConnections(host.Connections.Select(c => c.Id));
            return host;
        });

        // Shell view models (the shell itself is AppShellHost's)
        builder.Services.AddSingleton<UpdatesViewModel>();
        builder.Services.AddSingleton<SyncViewModel>();
        builder.Services.AddSingleton<BackgroundActivitiesViewModel>();
        builder.Services.AddSingleton<SyncIndicatorViewModel>();
        builder.Services.AddShellWindows();

        // Bug reports: the black box, the synced bugs, the AI agents' bug_ tools, the report window and the page
        // (the menu's footer).
        Helm.Shell.BugReports.BugReportsServices.AddBugReports(builder.Services, Helm.Shell.BugReports.BugDeviceKind.Pc);
        builder.Services.AddSingleton<BugReports.PcBugReporter>();
        builder.Services.AddSingleton<Helm.Shell.Windows.IPcBugReporting>(sp => sp.GetRequiredService<BugReports.PcBugReporter>());

        return builder.Build();
    }
}
