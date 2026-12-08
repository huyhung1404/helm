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

/// <summary>A packaged tool's MCP tools on Helm's MCP server, offered while the tool is on.</summary>
public sealed class ToolMcpProvider(ToolInstance tool, Action ensureStarted) : IMcpToolProvider
{
    public string? ModuleId => tool.Info.Id;

    public IEnumerable<McpTool> Tools
    {
        get
        {
            ensureStarted();
            return tool.McpTools.Select(t => new McpTool(t.Name, t.Description, t.InputSchema, t.Run)
            {
                ReadOnly = t.ReadOnly,
                Destructive = t.Destructive,
            });
        }
    }
}
