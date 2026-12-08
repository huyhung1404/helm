using System.Text.Json.Nodes;
using Helm.Sdk;
using Helm.Sdk.Data;
using Helm.Sdk.Mcp;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Hello;

public sealed class HelloTool : IHelmTool
{
    public ToolInfo Info { get; } = new("hello", "Hello", "A sample tool package.", ToolGroup.Planning,
        Icon: "M4 4 H20 V16 H9 L4 20 Z", Color: "#F59E0B");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var counts = context.Data.Collection(new ToolCollectionOptions<Count> { Name = "hello.counts" });
        services.AddSingleton(counts);
        services.AddSingleton<HelloModel>();
        services.AddToolPage<HelloView>();

        context.Mcp.Add(new ToolMcpTool("hello_count", "How many times Hello's button was pressed.", new JsonObject { ["type"] = "object" },
            (_, _) => Task.FromResult<object?>(new { count = counts.Get(HelloModel.Key)?.Value ?? 0 })) { ReadOnly = true });
    }
}

public sealed class Count
{
    public int Value { get; set; }
}

public sealed class HelloSettings
{
    public int Opened { get; set; }
}

public sealed class HelloModel(IToolCollection<Count> counts, IToolContext context)
{
    public const string Key = "button";

    public int Value => counts.Get(Key)?.Value ?? 0;

    public int Press()
    {
        var next = Value + 1;
        counts.Upsert(Key, new Count { Value = next });
        return next;
    }

    public int Opened()
    {
        var store = context.Settings.Get<HelloSettings>("hello");
        store.Update(s => s.Opened++);
        return store.Current.Opened;
    }

    public string Where => $"{context.Platform} · v{context.Version}{(context.IsDevelopment ? " · dev" : "")}";
}
