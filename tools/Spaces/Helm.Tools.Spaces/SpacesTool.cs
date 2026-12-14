using Helm.Sdk;
using Helm.Sdk.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tools.Spaces;

/// <summary>
/// Spaces: one space per project (its windows). A hotkey shows that project's windows and hides every other one
/// (minimized, taskbar button taken away); a floating overlay at the screen edge lists the spaces with their news.
/// Spaces and their pictures sync; which windows are open and hidden stays on each PC. A PC only.
/// </summary>
internal sealed class SpacesRemoval(ILoggerFactory? logs = null) : IToolRemoval
{
    public Task RemoveAsync(CancellationToken ct)
    {
        SpacesService.UninstallHooks((logs ?? NullLoggerFactory.Instance).CreateLogger("Helm.Tools.Spaces"));
        return Task.CompletedTask;
    }
}

public sealed class SpacesTool : IHelmTool
{
    // Two windows, one in front of the other, filled in a 24 box.
    public ToolInfo Info { get; } = new("spaces", "Spaces", "Mỗi dự án một nhóm cửa sổ: một phím để chỉ còn dự án đó trên màn hình.",
        ToolGroup.WindowsAndDesktop,
        Icon: "M3 10 Q3 8 5 8 H14 Q16 8 16 10 V19 Q16 21 14 21 H5 Q3 21 3 19 Z "
            + "M8 5 Q8 3 10 3 H19 Q21 3 21 5 V14 Q21 16 19 16 H17.5 V9.5 Q17.5 6.5 14.5 6.5 H8 Z",
        Color: "#22D3EE");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var settings = context.Settings.Get<SpacesSettings>("spaces");
        services.AddSingleton(settings);
        services.AddSingleton(_ => new SpacesStore(context.Data));
        services.AddSingleton(sp => new SpacesService(sp.GetRequiredService<SpacesStore>(), sp.GetRequiredService<IToolBlobs>(), context.Shell, settings,
            (sp.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance).CreateLogger("Helm.Tools.Spaces"),
            sp.GetService<IToolFiles>()?.PathOf("BrowserExtension"), sp.GetService<IToolStorage>()?.Directory));
        // Removing Spaces takes its hooks out of Claude's settings.
        services.AddToolRemoval<SpacesRemoval>();
        services.AddSingleton<ISpacesBackend>(sp => sp.GetRequiredService<SpacesService>());
        services.AddSingleton(sp => new OverlayHost(sp.GetRequiredService<SpacesService>(), settings));
        services.AddToolBackground<SpacesBackground>();

        // Agents: space_list, space_focus.
        var holder = new SpacesHolder { Post = context.Shell.Post };
        services.AddSingleton(holder);
        SpacesMcp.Register(context.Mcp, holder);
        services.AddTransient(sp => new SpacesViewModel(sp.GetRequiredService<ISpacesBackend>()));
        services.AddToolPage<SpacesView>();
    }
}
