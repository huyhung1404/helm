using System.Text.Json;
using Helm.Core.Mcp;

namespace Helm.ToolHost.Dev;

/// <summary>
/// Developer mode for AI agents (General → Tools → Develop… without the clicks): list the tool packages, turn developer
/// mode on for a tool's source folder, rebuild, turn it off. Turning it on builds and runs code from a folder inside
/// Helm, with Helm's rights (often Administrator), so Helm asks the user every time (high danger: never allowed for the
/// rest of a session), showing the folder. Offered only where developer mode exists (a PC).
/// </summary>
public sealed class ToolDevMcpTools(ToolDeveloper developer, ToolCatalog catalog) : IMcpToolProvider
{
    public string? ModuleId => null;

    public IEnumerable<McpTool> Tools =>
    [
        new("tools_list",
            "Helm's tool packages on this PC: each tool's id, the version running, whether it runs a developer build (its source folder, build state and errors). Read this before tool_dev_on/off.",
            McpArgs.Schema(),
            (_, _) => Task.FromResult<object?>(List()))
        {
            ReadOnly = true,
        },
        new("tool_dev_on",
            "Turns developer mode on for the tool package whose source is in a folder (the folder holding tool.json, e.g. <repo>/tools/Review): Helm builds it, runs that build instead of the installed version on a copy of the tool's data that never syncs (or, with real_data, on the real data), and rebuilds on every saved change. The user is asked first, every time.",
            McpArgs.Schema(("folder", McpArgs.Text("The tool's source folder (full path)."), true),
                ("real_data", McpArgs.Flag("Run the build on the tool's real data, settings and files instead of a copy (only when the user asked for it)."), false)),
            (args, ct) => OnAsync(args, ct))
        {
            AskFirst = (args, _) => Task.FromResult<McpConsentRequest?>(AskOn(args)),
        },
        new("tool_dev_rebuild",
            "Builds a tool in developer mode again from its source now and loads it in place (saving a file does it too).",
            McpArgs.Schema(("tool", McpArgs.Text("The tool's id (tools_list)."), true)),
            (args, _) => RebuildAsync(args)),
        new("tool_dev_off",
            "Turns developer mode off for a tool: the installed (signed) version runs again on the real data.",
            McpArgs.Schema(("tool", McpArgs.Text("The tool's id (tools_list)."), true)),
            (args, _) => OffAsync(args)),
    ];

    private object List()
    {
        var sessions = developer.Sessions.ToDictionary(s => s.Id);
        return new
        {
            tools = catalog.Entries().Select(e => new
            {
                id = e.Id,
                name = e.Name,
                version = e.Running ?? e.Version,
                developer = sessions.TryGetValue(e.Id, out var s)
                    ? new { source = s.Entry.Source, realData = s.Entry.RealData, state = s.State.ToString().ToLowerInvariant(), errors = s.Errors, needsRestart = s.NeedsRestart }
                    : null,
                problem = e.Problem,
            }),
        };
    }

    private static McpConsentRequest AskOn(JsonElement args)
    {
        var folder = McpArgs.String(args, "folder") ?? "";
        var real = McpArgs.Bool(args, "real_data") == true;
        return new McpConsentRequest(
            "tool_dev_on",
            McpRisk.Change,
            real ? "Chế độ developer cho tool trong thư mục này, trên DỮ LIỆU THẬT" : "Chế độ developer cho tool trong thư mục này",
            real
                ? "Helm build tool từ thư mục này và chạy bản build đó thay cho bản đã cài, trên dữ liệu thật của tool (đồng bộ sang các máy khác). Mỗi lần lưu file, Helm build lại."
                : "Helm build tool từ thư mục này và chạy bản build đó thay cho bản đã cài, trên bản sao dữ liệu (không đồng bộ). Mỗi lần lưu file, Helm build lại.",
            "Code trong thư mục đó sẽ chạy bên trong Helm, với quyền của Helm (thường là Administrator). Chỉ cho phép với mã nguồn của Anh.",
            folder,
            "Tools",
            Elevated: true,
            McpDanger.High);
    }

    private async Task<object?> OnAsync(JsonElement args, CancellationToken ct)
    {
        var folder = McpArgs.RequiredString(args, "folder");
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            throw new McpToolException($"No folder at {folder}: give the full path of the tool's source folder.");
        try
        {
            var session = await developer.TurnOnAsync(folder, expectedId: null, ct, realData: McpArgs.Bool(args, "real_data") == true).ConfigureAwait(false);
            return new { tool = session.Id, realData = session.Entry.RealData, state = session.State.ToString().ToLowerInvariant(), needsRestart = session.NeedsRestart, errors = session.Errors };
        }
        catch (ToolPackageException ex)
        {
            throw new McpToolException(ex.Message);
        }
    }

    private async Task<object?> RebuildAsync(JsonElement args)
    {
        var session = Session(args);
        await session.RebuildAsync().ConfigureAwait(false);
        return new { tool = session.Id, state = session.State.ToString().ToLowerInvariant(), errors = session.Errors };
    }

    private async Task<object?> OffAsync(JsonElement args)
    {
        var session = Session(args);
        await developer.TurnOffAsync(session.Id).ConfigureAwait(false);
        var running = catalog.Entries().FirstOrDefault(e => e.Id == session.Id);
        return new { tool = session.Id, developer = false, version = running?.Version };
    }

    private ToolDevSession Session(JsonElement args)
    {
        var id = McpArgs.RequiredString(args, "tool");
        return developer.Session(id) ?? throw new McpToolException($"{id} is not in developer mode (tools_list shows which are).");
    }
}
