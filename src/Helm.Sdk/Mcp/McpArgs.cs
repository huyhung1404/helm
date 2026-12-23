using System.Text.Json;
using System.Text.Json.Nodes;

namespace Helm.Sdk.Mcp;

/// <summary>
/// Reading a <see cref="ToolMcpTool"/>'s arguments (typed getters that say what is wrong: an
/// <see cref="ArgumentException"/>, which the agent reads as the call's error) and writing its input schema. The same
/// helpers Helm's own tools use. Since SDK 1.5.
/// </summary>
public static class McpArgs
{
    public static string? String(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : throw new ArgumentException($"{name} must be a string.")
            : null;

    public static string RequiredString(JsonElement args, string name) =>
        String(args, name) is { Length: > 0 } value ? value : throw new ArgumentException($"{name} is required.");

    public static int? Int(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.TryGetInt32(out var n) ? n : throw new ArgumentException($"{name} must be a whole number.")
            : null;

    public static bool? Bool(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    public static IReadOnlyList<string> Strings(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()! : throw new ArgumentException($"{name} must be a list of strings.")).ToList()
            : [];

    /// <summary>The schema of a tool without arguments.</summary>
    public static JsonObject NoArguments() => new() { ["type"] = "object", ["properties"] = new JsonObject() };

    /// <summary>A JSON Schema object with these properties (name → schema) and required names.</summary>
    public static JsonObject Schema(params (string Name, JsonObject Schema, bool Required)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, schema, _) in properties) props[name] = schema;
        var schemaObject = new JsonObject { ["type"] = "object", ["properties"] = props };
        var required = properties.Where(p => p.Required).Select(p => (JsonNode)p.Name).ToArray();
        if (required.Length > 0) schemaObject["required"] = new JsonArray(required);
        return schemaObject;
    }

    public static JsonObject Text(string description) => new() { ["type"] = "string", ["description"] = description };

    public static JsonObject Number(string description) => new() { ["type"] = "integer", ["description"] = description };

    public static JsonObject Flag(string description) => new() { ["type"] = "boolean", ["description"] = description };

    public static JsonObject OneOf(string description, params string[] values) =>
        new() { ["type"] = "string", ["description"] = description, ["enum"] = new JsonArray(values.Select(v => (JsonNode)v).ToArray()) };

    public static JsonObject List(string description) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description };
}
