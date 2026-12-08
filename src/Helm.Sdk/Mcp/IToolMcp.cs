using System.Text.Json;
using System.Text.Json.Nodes;

namespace Helm.Sdk.Mcp;

/// <summary>
/// The tool's MCP tools: offered by Helm's MCP server to AI agents while the tool is on. Helm asks the user before a call
/// that changes something (its MCP settings), so a tool only states what each one does.
/// </summary>
public interface IToolMcp
{
    /// <summary>Adds a tool; its name should start with the tool's id ("flow_get").</summary>
    void Add(ToolMcpTool tool);
}

/// <param name="Name">snake_case, unique in Helm.</param>
/// <param name="Description">What it does and when to call it, for the agent.</param>
/// <param name="InputSchema">JSON Schema of the arguments (an object schema).</param>
/// <param name="Run">The call: its result is sent back as JSON.</param>
public sealed record ToolMcpTool(string Name, string Description, JsonObject InputSchema,
    Func<JsonElement, CancellationToken, Task<object?>> Run)
{
    /// <summary>Only reads: agents may call it without the user's OK.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Deletes the user's data or replaces more than a plain edit.</summary>
    public bool Destructive { get; init; }
}
