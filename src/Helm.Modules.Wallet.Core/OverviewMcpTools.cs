using System.Text.Json;
using Helm.Core.Mcp;
using Helm.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Modules.Wallet;

/// <summary>
/// The Wallet overview's layout for AI agents: list the cards in order (with their size and how much each matters now),
/// move one, resize one, or order everything as Helm suggests. The layout syncs, so every device follows. The view model
/// is the page's, so every call runs on the UI thread; it is resolved on first use (it loads the store).
/// </summary>
public sealed class OverviewMcpTools(IServiceProvider services, IUiDispatcher ui) : IMcpToolProvider
{
    public string? ModuleId => WalletIds.ModuleId;

    private WalletViewModel Wallet => services.GetRequiredService<WalletViewModel>();

    public IEnumerable<McpTool> Tools =>
    [
        new("wallet_overview",
            "The Wallet overview (Tổng quan): its cards in the order shown, each with its key, title (Tiền hiện có, Chi bắt buộc, " +
            "Hoá đơn · Tiền nhà…), size in cells (columns x rows, up to 4x4) and how much it matters now (0-130; the order " +
            "\"suggested\" sorts by it). The layout is the same on every device.",
            McpTool.NoArguments(), (_, _) => OnUi(List))
        {
            ReadOnly = true,
            Brief = "The overview's cards in order: key, title, size (cols x rows), how much it matters now.",
        },
        new("wallet_overview_move",
            "Move overview cards: one card to a position (1 = first; \"last\" for the end), or a list of cards first in that order " +
            "(the others follow as they were).",
            McpArgs.Schema(
                ("card", McpArgs.Text("A card's key or title (from wallet_overview), with position."), false),
                ("position", McpArgs.Text("1-based place, or \"last\"."), false),
                ("order", McpArgs.List("Several cards (keys or titles) to put first, in this order."), false)),
            (args, _) => OnUi(() => Move(args)))
        {
            Undo = (result, _) => OnUi(() =>
            {
                Wallet.ArrangeOverview([.. result.GetProperty("before").EnumerateArray().Select(k => k.GetString()!)]);
                return (object?)null;
            }),
            Brief = "Move a card to a position (1 = first, \"last\"), or put several first in order.",
            BriefResult = McpTool.Keep("order"),
        },
        new("wallet_overview_resize",
            "Resize an overview card in cells: columns 1-4 (a phone shows 2), rows 1-4. Bigger cards show more (a list, a chart).",
            McpArgs.Schema(
                ("card", McpArgs.Text("A card's key or title."), true),
                ("columns", McpArgs.Number("1-4."), false),
                ("rows", McpArgs.Number("1-4."), false),
                ("default", McpArgs.Flag("Back to the card's own size."), false)),
            (args, _) => OnUi(() => Resize(args)))
        {
            Undo = (result, _) => OnUi(() =>
            {
                if (Wallet.FindCard(result.GetProperty("key").GetString()!) is { } card)
                    Wallet.ResizeCard(card, result.GetProperty("before_columns").GetInt32(), result.GetProperty("before_rows").GetInt32());
                return (object?)null;
            }),
            Brief = "Resize a card: columns and rows 1-4, or default.",
            BriefResult = McpTool.Keep("title", "size"),
        },
        new("wallet_overview_suggested",
            "Order every overview card by how much it matters now (a late bill, money waiting for a category, next month's mandatory " +
            "payments near the month's end first), as the overview's \"Xếp theo đề xuất\".",
            McpTool.NoArguments(), (_, _) => OnUi(Suggested))
        {
            Undo = (result, _) => OnUi(() =>
            {
                Wallet.ArrangeOverview([.. result.GetProperty("before").EnumerateArray().Select(k => k.GetString()!)]);
                return (object?)null;
            }),
            Brief = "Order every card by how much it matters now.",
            BriefResult = McpTool.Keep("order"),
        },
    ];

    private async Task<object?> OnUi(Func<object?> work)
    {
        object? result = null;
        Exception? failed = null;
        await ui.InvokeAsync(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        }).ConfigureAwait(false);
        if (failed is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
        return result;
    }

    private object List()
    {
        var wallet = Wallet;
        return wallet.OverviewItems.Where(c => c.CanMove).Select((c, i) =>
        {
            var (cols, rows) = wallet.CardSize(c);
            return new { position = i + 1, key = c.Key, title = c.Title, size = $"{cols}x{rows}", matters = Math.Round(c.Score) };
        }).ToList();
    }

    private IReadOnlyList<string> Order() => [.. Wallet.OverviewItems.Where(c => c.CanMove).Select(c => c.Key)];

    private OverviewCard Card(string wanted) =>
        Wallet.FindCard(wanted) ?? throw new McpToolException($"There is no single card {wanted}. Cards: {string.Join(", ", Wallet.OverviewItems.Where(c => c.CanMove).Select(c => c.Title))}.");

    private object Move(JsonElement args)
    {
        var before = Order();
        var wallet = Wallet;
        if (McpArgs.Strings(args, "order") is { Count: > 0 } several)
            wallet.ArrangeOverview([.. several.Select(w => Card(w).Key)]);
        else
        {
            var card = Card(McpArgs.String(args, "card") ?? throw new McpToolException("Give card and position, or order."));
            var text = McpArgs.String(args, "position") ?? "1";
            var index = text.Trim().Equals("last", StringComparison.OrdinalIgnoreCase) ? before.Count - 1
                : int.TryParse(text, out var n) && n >= 1 ? n - 1 : throw new McpToolException("position is 1, 2, … or last.");
            var list = before.Where(k => k != card.Key).ToList();
            list.Insert(Math.Min(index, list.Count), card.Key);
            wallet.ArrangeOverview(list);
        }
        return new { before, order = Order().Select(k => wallet.FindCard(k)?.Title ?? k).ToList() };
    }

    private object Resize(JsonElement args)
    {
        var wallet = Wallet;
        var card = Card(McpArgs.RequiredString(args, "card"));
        var (beforeCols, beforeRows) = wallet.CardSize(card);
        var (cols, rows) = McpArgs.Bool(args, "default") == true ? card.DefaultSize
            : (McpArgs.Int(args, "columns") ?? beforeCols, McpArgs.Int(args, "rows") ?? beforeRows);
        if (cols is < 1 or > WalletViewModel.MaxCardCells || rows is < 1 or > WalletViewModel.MaxCardCells)
            throw new McpToolException($"Columns and rows are 1-{WalletViewModel.MaxCardCells}.");
        wallet.ResizeCard(card, cols, rows);
        wallet.RefreshOverviewSizes();
        return new { key = card.Key, title = card.Title, size = $"{cols}x{rows}", before_columns = beforeCols, before_rows = beforeRows };
    }

    private object Suggested()
    {
        var before = Order();
        Wallet.SortOverviewBySuggestion();
        return new { before, order = Order().Select(k => Wallet.FindCard(k)?.Title ?? k).ToList() };
    }
}
