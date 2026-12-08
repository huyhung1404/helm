using Helm.Sdk.Data;
using Helm.Sdk.Mcp;
using Helm.Sdk.Shell;

namespace Helm.Sdk;

/// <summary>What Helm gives a tool. One per loaded tool; also injectable in the tool's services.</summary>
public interface IToolContext
{
    ToolInfo Info { get; }

    /// <summary>The tool's synced data (only collections named "&lt;id&gt;.…").</summary>
    IToolData Data { get; }

    /// <summary>The tool's settings on this device (not synced).</summary>
    IToolSettings Settings { get; }

    /// <summary>The tool's tools for AI agents (Helm's MCP server).</summary>
    IToolMcp Mcp { get; }

    /// <summary>Notifications, clipboard, the UI thread, opening pages.</summary>
    IToolShell Shell { get; }

    /// <summary>"windows" or "android".</summary>
    string Platform { get; }

    /// <summary>
    /// Dev mode: this is a build from the tool's source, and <see cref="Data"/> and <see cref="Settings"/> are a fork
    /// of the real ones that never syncs. A tool needs to do nothing about it; it may show it.
    /// </summary>
    bool IsDevelopment { get; }

    /// <summary>The package version running ("0.3.0"; a dev build: "dev").</summary>
    string Version { get; }
}
