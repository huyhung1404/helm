using Helm.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Tools.Review;

/// <summary>
/// Review: Claude's results to look at (docs/review-tool.md). An agent writes a folder into the inbox; Review draws it
/// (report, pictures found by path, pages, files), opens it, and sends Hùng's answers back. Needs SDK 1.3.
/// </summary>
public sealed class ReviewTool : IHelmTool
{
    // A page with its corner folded and three lines of text, cut out of the page (filled, as Helm fills a package's icon).
    public ToolInfo Info { get; } = new("review", "Review", "Báo cáo của Claude: đọc, xem ảnh, trả lời ngay trong Helm.", ToolGroup.Planning,
        Icon: "M5 2 H14.5 L19 6.5 V22 H5 Z M8 10 H16 V11.8 H8 Z M8 13.6 H16 V15.4 H8 Z M8 17.2 H13 V19 H8 Z",
        Color: "#38BDF8");

    public void ConfigureServices(IServiceCollection services, IToolContext context)
    {
        var holder = new ReviewHolder();
        services.AddSingleton(holder);
        services.AddToolBackground<ReviewService>();
        services.AddSingleton(sp => sp.GetRequiredService<ReviewService>().Model);
        services.AddToolPage<ReviewView>();
        ReviewMcp.Register(context.Mcp, holder);
    }
}
