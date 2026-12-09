using Helm.Core.Mcp;
using Helm.Sdk;
using Helm.Sdk.Mcp;

namespace Helm.ToolHost;

/// <summary>Collects a tool's MCP tools while it starts.</summary>
internal sealed class ToolMcp(ToolInfo info) : IToolMcp
{
    private readonly List<ToolMcpTool> _tools = [];

    public IReadOnlyList<ToolMcpTool> Tools
    {
        get
        {
            lock (_tools) return [.. _tools];
        }
    }

    public void Add(ToolMcpTool tool)
    {
        if (string.IsNullOrWhiteSpace(tool.Name) || !tool.Name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            throw new ArgumentException($"{info.Name}: bad MCP tool name “{tool.Name}” (snake_case).", nameof(tool));
        lock (_tools)
        {
            if (_tools.Any(t => t.Name == tool.Name)) throw new ArgumentException($"{info.Name}: MCP tool “{tool.Name}” added twice.", nameof(tool));
            _tools.Add(tool);
        }
    }
}

/// <summary>
/// A packaged tool's MCP tools on Helm's MCP server, offered while the tool is on: those of the version in use, so in
/// developer mode an agent gets the build's tools, working on the test data.
/// </summary>
/// <remarks>
/// A connection lists the tools once, when the agent connects, but the version in use can change while it stays
/// connected (a developer-mode rebuild, an update in place): each call runs the tool of the version in use at the
/// time of the call, never one of the version that was in use when the agent connected.
/// </remarks>
public sealed class ToolMcpProvider(ToolSlot slot, Func<ToolPages> pages) : IMcpToolProvider
{
    public string? ModuleId => slot.Id;

    public IEnumerable<McpTool> Tools
    {
        get
        {
            pages().EnsureStarted();
            return slot.Current.McpTools.Select(t => new McpTool(t.Name, t.Description, t.InputSchema, (args, ct) => RunCurrent(t.Name, args, ct))
            {
                ReadOnly = t.ReadOnly,
                Destructive = t.Destructive,
            });
        }
    }

    private Task<object?> RunCurrent(string name, System.Text.Json.JsonElement args, CancellationToken ct)
    {
        pages().EnsureStarted();
        var tool = slot.Current.McpTools.FirstOrDefault(t => t.Name == name)
            ?? throw new McpToolException($"{name} is no longer offered by this version of the tool: reconnect to Helm's MCP server.");
        return tool.Run(args, ct);
    }
}
