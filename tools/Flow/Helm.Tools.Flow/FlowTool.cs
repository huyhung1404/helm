using Helm.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Flow;

/// <summary>
/// Flow: the waterfall of a piece of work (what was done, ideas, talks, decisions, branches tried, merged and dropped)
/// and "Now" (where it stands) for coming back to it after being away. Hùng and Claude (MCP) write it alike.
/// </summary>
public sealed class FlowTool : IHelmTool
{
    // The flow itself: a main line from a node at the top to one at the bottom, a branch leaving it and joining again
    // (with its own node). Filled shapes in a 24 box, as Helm fills a package's icon.
    public ToolInfo Info { get; } = new("flow", "Flow", "Mỗi việc đang ở đâu, và đã đi tới đó thế nào.", ToolGroup.Planning,
        Icon: "M6 3 H9 V21 H6 Z M9 5 L15.5 9.5 L15.5 12.5 L9 8 Z M15.5 11.5 L15.5 14.5 L9 19 L9 16 Z "
            + "M4 4 A3.5 3.5 0 1 0 11 4 A3.5 3.5 0 1 0 4 4 Z M4 20 A3.5 3.5 0 1 0 11 20 A3.5 3.5 0 1 0 4 20 Z "
            + "M13 12 A3.5 3.5 0 1 0 20 12 A3.5 3.5 0 1 0 13 12 Z",
        Color: "#22D3EE");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var log = new FlowCollectionLog(context.Data);
        var store = new FlowStore(log);
        services.AddSingleton(store);
        services.AddSingleton<IFlowSeen>(new ToolFlowSeen(context.Settings));
        // Developer mode works on a copy of the data that never syncs: made-up flows to try the tool on are safe there.
        Action? seed = context.IsDevelopment ? () => FlowDemo.SeedInto(log) : null;
        services.AddTransient(sp => new FlowViewModel(store, sp.GetRequiredService<IFlowSeen>(), context.Shell.Post, seed));
        services.AddToolPage<FlowView>();
        FlowMcp.Register(context.Mcp, store);
    }
}
