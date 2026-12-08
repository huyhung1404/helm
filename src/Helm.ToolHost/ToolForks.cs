using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Sdk;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// The tools' test data for developer mode (docs/tool-packages.md §4: a dev build never touches real data). A tool's
/// fork lives in &lt;data&gt;/dev/&lt;id&gt;/: a replica holding a copy of its records (never synced) and a copy of its
/// device settings. The first use fills it from the real data; <see cref="Refresh"/> copies the real data again.
/// </summary>
public sealed class ToolForks(HelmPaths paths, SyncEngine real, ISecretProtector protector, ILoggerFactory loggers) : IDisposable
{
    private readonly Dictionary<string, SyncFork> _open = new(StringComparer.Ordinal);
    private readonly ILogger _log = loggers.CreateLogger("Helm.ToolHost.Forks");

    /// <summary>Raised after a tool's test data was copied from the real data again (the id).</summary>
    public event EventHandler<string>? Refreshed;

    public string Directory(string id) => Path.Combine(paths.Root, "dev", id);

    public string SettingsDirectory(string id) => Path.Combine(Directory(id), "settings");

    /// <summary>The tool's fork, opened once; filled from the real data the first time.</summary>
    public SyncFork Get(ToolInfo info)
    {
        lock (_open)
        {
            if (_open.TryGetValue(info.Id, out var fork)) return fork;
            fork = SyncFork.Open(Directory(info.Id), protector, loggers);
            _open[info.Id] = fork;
            if (fork.CopiedAt is null) Fill(info, fork);
            return fork;
        }
    }

    /// <summary>When the tool's test data was last copied from the real data; null before the first copy.</summary>
    public DateTimeOffset? CopiedAt(ToolInfo info)
    {
        lock (_open) return _open.TryGetValue(info.Id, out var fork) ? fork.CopiedAt : null;
    }

    /// <summary>Throws away the tool's test data and copies the real data again.</summary>
    /// <returns>How many records were copied.</returns>
    public int Refresh(ToolInfo info)
    {
        int copied;
        lock (_open) copied = Fill(info, Get(info));
        Refreshed?.Invoke(this, info.Id);
        return copied;
    }

    /// <summary>Closes the tool's fork (it leaves developer mode); its files stay until <see cref="Delete"/>.</summary>
    public void Close(string id)
    {
        lock (_open)
        {
            if (_open.Remove(id, out var fork)) fork.Dispose();
        }
    }

    /// <summary>Deletes everything developer mode kept for the tool: test data, settings, builds.</summary>
    public void Delete(string id)
    {
        Close(id);
        var directory = Directory(id);
        if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, recursive: true);
    }

    public void Dispose()
    {
        lock (_open)
        {
            foreach (var fork in _open.Values) fork.Dispose();
            _open.Clear();
        }
    }

    private int Fill(ToolInfo info, SyncFork fork)
    {
        var copied = fork.CopyFrom(real, info.DataPrefix);
        var settings = SettingsDirectory(info.Id);
        if (System.IO.Directory.Exists(settings)) System.IO.Directory.Delete(settings, recursive: true);
        System.IO.Directory.CreateDirectory(settings);
        var source = paths.ModuleDataDirectory(info.Id);
        if (System.IO.Directory.Exists(source))
        {
            foreach (var file in System.IO.Directory.EnumerateFiles(source, "*.json"))
                File.Copy(file, Path.Combine(settings, Path.GetFileName(file)), overwrite: true);
        }
        _log.LogInformation("Test data of {Id}: {Count} records copied from the real data", info.Id, copied);
        return copied;
    }
}
