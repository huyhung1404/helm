using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.Sdk.Mcp;

namespace Helm.Tools.Spaces;

/// <summary>Spaces' backend once the tool runs (set at start), and the UI thread the cards live on.</summary>
internal sealed class SpacesHolder
{
    public SpacesService? Service { get; set; }
    public Action<Action>? Post { get; set; }
}

/// <summary>
/// Spaces' tools for agents: which project is in front and what each space holds (<c>space_list</c>), and bringing a
/// space to the front or back to plain Windows (<c>space_focus</c>), as the hotkeys do.
/// </summary>
internal static class SpacesMcp
{
    public static void Register(IToolMcp mcp, SpacesHolder holder)
    {
        foreach (var tool in Tools(holder)) mcp.Add(tool);
    }

    public static IReadOnlyList<ToolMcpTool> Tools(SpacesHolder holder) =>
    [
        new("space_list",
            "The user's spaces (one per project, each a set of windows): which one is in front now (focused), each space's name, hotkey, state (focused / running hidden / closed), its windows (title, open or not, news count) and how many closed windows Helm can open again. Use it to know which project the user works on.",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            (_, _) => OnUi(holder, List)) { ReadOnly = true },

        new("space_focus",
            "Brings a space to the front like its hotkey: its windows come back (closed ones open again when none is open), every other window is hidden. space = a space's name or id from space_list; \"windows\" = only the windows in no space; omit it to go back to plain Windows (every window shown).",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["space"] = new JsonObject { ["type"] = "string", ["description"] = "A space's name or id, \"windows\", or omitted to leave focus." } },
            },
            (args, _) => OnUi(holder, s => Focus(s, args))),
    ];

    private static object? List(SpacesService service)
    {
        var windows = service.WindowsCard();
        return new
        {
            focused = windows.IsFocused ? "windows" : service.Cards().FirstOrDefault(c => c.IsFocused)?.Name,
            spaces = service.Cards().Select(c => new
            {
                id = c.Id,
                name = c.Name,
                hotkey = c.HotkeyText,
                state = c.State.ToString().ToLowerInvariant(),
                news = c.Notifications,
                reopenable = c.Reopenable,
                windows = c.Windows.Select(w => new { title = w.Title, open = w.IsOpen, news = w.Badge }),
            }),
            windows_space = new { open = windows.Windows.Count, news = windows.Notifications },
            muting_hidden_apps = service.MuteHidden,
        };
    }

    private static object? Focus(SpacesService service, JsonElement args)
    {
        var wanted = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("space", out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()?.Trim() : null;
        if (string.IsNullOrEmpty(wanted))
        {
            service.Leave();
            return new { focused = (string?)null, note = "Back to plain Windows: every window is shown." };
        }
        if (string.Equals(wanted, "windows", StringComparison.OrdinalIgnoreCase))
        {
            service.Focus(SpacesController.WindowsSpace);
            return new { focused = "windows" };
        }
        var card = service.Cards().FirstOrDefault(c => c.Id == wanted)
            ?? service.Cards().FirstOrDefault(c => string.Equals(c.Name, wanted, StringComparison.CurrentCultureIgnoreCase));
        if (card is null) return new { error = $"No space \"{wanted}\". Spaces: {string.Join(", ", service.Cards().Select(c => c.Name))}." };
        service.Focus(card.Id);
        return new { focused = card.Name };
    }

    private static Task<object?> OnUi(SpacesHolder holder, Func<SpacesService, object?> work)
    {
        if (holder.Service is not { } service || holder.Post is not { } post)
            return Task.FromResult<object?>(new { error = "Spaces is not running in Helm (turn the tool on)." });
        var done = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                done.TrySetResult(work(service));
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        });
        return done.Task;
    }
}
