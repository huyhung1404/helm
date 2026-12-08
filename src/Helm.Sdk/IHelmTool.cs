using Microsoft.Extensions.DependencyInjection;

namespace Helm.Sdk;

/// <summary>
/// A tool package's entry point: one public class with a parameterless constructor in the package's entry assembly.
/// Helm makes it, reads <see cref="Info"/>, then builds the tool's own service container from
/// <see cref="ConfigureServices"/>: Helm's services are never mixed with a tool's, so a tool can be loaded again.
/// </summary>
public interface IHelmTool
{
    ToolInfo Info { get; }

    /// <summary>
    /// Registers the tool's services, its page (<see cref="ToolServices.AddToolPage{TView}"/>) and its MCP tools
    /// (<see cref="IToolContext.Mcp"/>). <paramref name="context"/> and what it holds are also registered for injection.
    /// </summary>
    void ConfigureServices(IServiceCollection services, IToolContext context);
}

/// <summary>Where a tool sits in the menu (the same sections as Helm's own tools).</summary>
public enum ToolGroup
{
    Planning,
    MoneyAndMedia,
    SecurityAndServers,
    WindowsAndDesktop,
    Learning,
    Messages,
}

/// <param name="Id">Stable id, lowercase letters, digits and '-' (e.g. "flow"). Also its data prefix: "flow.".</param>
/// <param name="Name">As the menu shows it.</param>
/// <param name="Description">One line for Home and General → Tools.</param>
/// <param name="Group">Its menu section.</param>
/// <param name="Icon">
/// Its picture: an Avalonia geometry path in a 24×24 box ("M3 3 H21 …"), drawn in the tool's <paramref name="Color"/>
/// (frameless, the same weight as the other tools' icons). Null: a generic box.
/// </param>
/// <param name="Color">The icon's colour (#RRGGBB).</param>
public sealed record ToolInfo(string Id, string Name, string Description, ToolGroup Group, string? Icon = null, string Color = "#4FC3F7")
{
    /// <summary>What every synced collection name of the tool starts with.</summary>
    public string DataPrefix => Id + ".";

    /// <summary>Names Helm uses next to the tools' own folders.</summary>
    private static readonly string[] Reserved = ["inbox", "dev"];

    public static bool IsValidId(string id) =>
        id.Length is > 0 and <= 40 && char.IsAsciiLetterLower(id[0]) && !Reserved.Contains(id)
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
}
