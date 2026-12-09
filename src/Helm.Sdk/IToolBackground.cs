namespace Helm.Sdk;

/// <summary>
/// Work a tool does while it is on, without its page open (a keyboard hook, a watcher). Registered with
/// <see cref="ToolServices.AddToolBackground{T}"/>. Helm starts it when the tool is turned on (and when Helm starts with
/// it on), and stops it when the tool is turned off, before a new version takes its place, and when Helm closes. Since
/// SDK 1.1.
/// </summary>
public interface IToolBackground
{
    /// <summary>Starts the work; a failure is logged and shown on the tool's page, and Helm goes on.</summary>
    Task StartAsync(CancellationToken ct);

    /// <summary>Stops it and lets go of everything it holds (hooks, threads, files), so the tool can be unloaded.</summary>
    Task StopAsync();
}

/// <summary>
/// The files of the tool's package on this device. A package may carry files that are not .NET assemblies (native DLLs
/// a tool installs elsewhere, data files); they are verified like the rest. Since SDK 1.1; in services as itself.
/// </summary>
public interface IToolFiles
{
    /// <summary>The folder the package's lib/ files are in (a dev build: its output folder).</summary>
    string Directory { get; }

    /// <summary>The full path of a file of the package, by its path under lib/ ("native/shell/x64/a.dll").</summary>
    string PathOf(string relative);
}

/// <summary>
/// Undoes what a tool set up outside Helm (an input method registered with Windows, files in Program Files) when the
/// user removes the tool in General → Tools. Registered with <see cref="ToolServices.AddToolRemoval{T}"/>. Helm calls it
/// once, while the tool still runs and after its background work has stopped; the tool's data stays. Since SDK 1.2.
/// </summary>
public interface IToolRemoval
{
    Task RemoveAsync(CancellationToken ct);
}
