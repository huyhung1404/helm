using Helm.Sdk;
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

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        // P1 wires the real batches (IReleaseGate, git); the page shows the demo data until then.
        services.AddTransient(_ => DeployDemo.Page(DeployDemoStage.Running));
        services.AddToolPage<DeployView>();
    }
}
