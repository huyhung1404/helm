using Helm.Sdk;
using Helm.Sdk.Releasing;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Deploy;

/// <summary>
/// Deploy: releases Helm and tools in batches ("lô"), each approved with one 9-dot pattern, shows their progress in a
/// floating bar, and keeps the versions (promote, yank, history). A PC only.
/// </summary>
public sealed class DeployTool : IHelmTool
{
    // A rocket going up: body, window, two fins and the flame, filled in a 24 box.
    public ToolInfo Info { get; } = new("deploy", "Deploy", "Phát hành Helm và các tool theo lô, vẽ hình một lần.", ToolGroup.SecurityAndServers,
        Icon: "M12 2 C15.5 4.5 17 8.5 17 13 L17 16 L7 16 L7 13 C7 8.5 8.5 4.5 12 2 Z M10 9.5 A2 2 0 1 0 14 9.5 A2 2 0 1 0 10 9.5 Z "
            + "M7 12 L4 15.5 L4 18 L7 16.5 Z M17 12 L20 15.5 L20 18 L17 16.5 Z M9.5 17 L14.5 17 L12 22 Z",
        Color: "#F97316");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var settings = context.Settings.Get<DeploySettings>("deploy");
        services.AddSingleton(settings);
        services.AddSingleton(sp => new DeployStore(sp.GetRequiredService<Helm.Sdk.Data.IToolStorage>().Directory));
        // GitHub's public reads go to the gate's repository: the test repository in developer mode.
        services.AddSingleton(sp => new PublicGitHub(Http, sp.GetRequiredService<IReleaseGate>().Repository));
        services.AddToolBackground<BatchRunner>();
        services.AddSingleton(sp => new OverlayHost(sp.GetRequiredService<BatchRunner>(), settings, () => context.Shell.OpenTool(Info.Id)));
        services.AddToolBackground<OverlayLifetime>();
        services.AddSingleton<IDeployBackend>(sp =>
        {
            var backend = new DeployBackend(sp.GetRequiredService<IReleaseGate>(), sp.GetRequiredService<BatchRunner>(), sp.GetRequiredService<PublicGitHub>(),
                sp.GetRequiredService<DeployStore>(), settings, sp.GetRequiredService<OverlayHost>());
            var runner = sp.GetRequiredService<BatchRunner>();
            runner.Started += (_, _) => sp.GetRequiredService<OverlayHost>().Show();
            return backend;
        });
        services.AddTransient(sp => new DeployViewModel(sp.GetRequiredService<IDeployBackend>()));

        // Agents: deploy_status and deploy_start (the pattern is still Hùng's to draw).
        var holder = new DeployHolder { Post = context.Shell.Post, OpenPage = () => context.Shell.OpenTool(Info.Id) };
        services.AddSingleton(holder);
        services.AddToolBackground<DeployMcpLink>();
        DeployMcp.Register(context.Mcp, holder);
        services.AddToolPage<DeployView>();
    }
}

/// <summary>Gives the agents' tools the backend when Deploy starts (no page has to be open).</summary>
public sealed class DeployMcpLink(DeployHolder holder, IDeployBackend backend) : IToolBackground
{
    public Task StartAsync(CancellationToken ct)
    {
        holder.Backend = backend;
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        holder.Backend = null;
        return Task.CompletedTask;
    }
}
