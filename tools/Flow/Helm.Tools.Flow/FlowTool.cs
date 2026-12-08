using Helm.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Flow;

/// <summary>
/// Flow: the waterfall of a piece of work (what was done, ideas, talks, decisions, branches tried, merged and dropped)
/// and "Now" (where it stands) for coming back to it after being away. Hùng and Claude (MCP) write it alike.
/// </summary>
public sealed class FlowTool : IHelmTool
{
    // A waterfall: three falls stepping down to the right.
    public ToolInfo Info { get; } = new("flow", "Flow", "Where each piece of work stands, and how it got there.", ToolGroup.Planning,
        Icon: "M5 3 V9 H11 V15 H17 V21 M5 9 A2 2 0 1 0 5 9.01 M11 15 A2 2 0 1 0 11 15.01 M17 21 A2 2 0 1 0 17 21.01 M5 3 A2 2 0 1 0 5 3.01",
        Color: "#22D3EE");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var store = new FlowStore(new FlowCollectionLog(context.Data));
        services.AddSingleton(store);
        services.AddSingleton<IFlowSeen>(new ToolFlowSeen(context.Settings));
        services.AddTransient(sp => new FlowViewModel(store, sp.GetRequiredService<IFlowSeen>(), context.Shell.Post));
        services.AddToolPage<FlowView>();
        FlowMcp.Register(context.Mcp, store);
    }
}
