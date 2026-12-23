using Avalonia.Threading;
using Helm.Sdk;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost.Dev;

public enum ToolDevState
{
    /// <summary>A build runs (or waits for the edits to settle).</summary>
    Building,
    /// <summary>The last build works and runs.</summary>
    Ready,
    /// <summary>The last build failed, or the tool it made did not open; the version before keeps running.</summary>
    Failed,
}

/// <summary>One tool in developer mode: its source is watched, built on every change and loaded again in place.</summary>
public sealed class ToolDevSession : IDisposable
{
    private readonly ToolDeveloper _owner;
    private FileSystemWatcher? _watcher;
    private Timer? _quiet;

    internal ToolDevSession(ToolDeveloper owner, ToolDevEntry entry)
    {
        _owner = owner;
        Entry = entry;
    }

    public ToolDevEntry Entry { get; }

    public string Id => Entry.Id;

    public ToolDevState State { get; internal set; } = ToolDevState.Ready;

    /// <summary>What went wrong last (build errors, or the error the new version threw); empty when it works.</summary>
    public IReadOnlyList<string> Errors { get; internal set; } = [];

    /// <summary>When the running build was loaded, and how long loading it and its first page took.</summary>
    public DateTimeOffset? LoadedAt { get; internal set; }

    public TimeSpan? LoadTook { get; internal set; }

    public TimeSpan? BuildTook { get; internal set; }

    /// <summary>The tool is not in the menu yet (new tool): it appears at Helm's next start.</summary>
    public bool NeedsRestart { get; internal set; }

    /// <summary>When the test data was copied from the real data.</summary>
    public DateTimeOffset? TestDataCopiedAt => _owner.TestDataCopiedAt(Id);

    public Task RebuildAsync() => _owner.BuildAsync(this);

    /// <summary>Copies the real data into the test data again (the test data's changes are lost) and reloads the tool.</summary>
    public Task<int> ResetTestDataAsync() => _owner.ResetTestDataAsync(this);

    internal bool Building;

    internal bool BuildAgain;

    internal void Watch(TimeSpan quiet)
    {
        var folder = Directory.Exists(Entry.Source) ? Entry.Source : Path.GetDirectoryName(Entry.Project)!;
        _quiet = new Timer(_ => _ = _owner.BuildAsync(this), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        FileSystemEventHandler changed = (_, e) => OnChange(e.FullPath, quiet);
        _watcher.Changed += changed;
        _watcher.Created += changed;
        _watcher.Deleted += changed;
        _watcher.Renamed += (_, e) => OnChange(e.FullPath, quiet);
        _watcher.EnableRaisingEvents = true;
    }

    private void OnChange(string path, TimeSpan quiet)
    {
        if (!ToolBuilder.IsSource(path)) return;
        _quiet?.Change(quiet, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
        _quiet?.Dispose();
        _quiet = null;
    }
}

/// <summary>
/// Developer mode on a PC (docs/tool-packages.md §4): a tool runs from its source folder in the main Helm, built with
/// the .NET SDK after every change and loaded again in place, on a copy of its data (<see cref="ToolForks"/>) that is
/// never synced. Turning it off goes back to the installed package, if any.
/// </summary>
public sealed class ToolDeveloper : IDisposable
{
    /// <summary>How long the source must stay unchanged before a build starts.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(800);

    private readonly ToolDevRegistry _registry;
    private readonly ToolRuntime _runtime;
    private readonly ToolForks _forks;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly Dictionary<string, ToolDevSession> _sessions = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();

    public ToolDeveloper(ToolDevRegistry registry, ToolRuntime runtime, ToolForks forks, Updates.ToolUpdater updater, ILoggerFactory loggers, TimeProvider? time = null)
    {
        _registry = registry;
        _runtime = runtime;
        _forks = forks;
        _time = time ?? TimeProvider.System;
        _log = loggers.CreateLogger("Helm.ToolHost.Dev");
        _forks.Refreshed += (_, id) => Raise(id);
        Releaser = new ToolReleaser(this, updater, new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, loggers);
    }

    public ToolDevRegistry Registry => _registry;

    /// <summary>Release from developer mode: tag, CI, install.</summary>
    public ToolReleaser Releaser { get; }

    internal void RaiseChanged(string id) => Raise(id);

    /// <summary>Something about a tool's developer mode changed (the tool's id); raised on any thread.</summary>
    public event EventHandler<string>? Changed;

    public IReadOnlyList<ToolDevSession> Sessions
    {
        get
        {
            lock (_sessions) return [.. _sessions.Values];
        }
    }

    public ToolDevSession? Session(string id)
    {
        lock (_sessions) return _sessions.GetValueOrDefault(id);
    }

    /// <summary>At Helm's start: deletes test data kept past a week, then watches and builds each tool in developer mode.</summary>
    public void Start()
    {
        foreach (var id in _registry.Expired(_time.GetUtcNow()))
        {
            try
            {
                _forks.Delete(id);
            }
            catch (IOException ex)
            {
                _log.LogWarning(ex, "Old test data of {Id} could not be deleted", id);
            }
        }
        foreach (var entry in _registry.Tools)
        {
            var session = Open(entry);
            session.NeedsRestart = Slot(entry.Id) is null;
            // Edits made while Helm was closed.
            _ = BuildAsync(session);
        }
        Releaser.Resume(_stop.Token);
    }

    /// <summary>
    /// Turns developer mode on for the tool in <paramref name="folder"/>: builds it, copies its data for testing and,
    /// when the tool is in the menu already, runs the build in its place.
    /// </summary>
    /// <param name="expectedId">The tool the user picked the folder for; null for a new tool.</param>
    /// <exception cref="ToolPackageException">No project, the build failed, or it is another tool.</exception>
    /// <param name="realData">Run the build on the real data instead of a copy (nothing is copied).</param>
    public async Task<ToolDevSession> TurnOnAsync(string folder, string? expectedId, CancellationToken ct = default, bool realData = false)
    {
        var project = ToolBuilder.FindProject(folder, out var problem) ?? throw new ToolPackageException(problem!);
        var trial = Path.Combine(_registry.Root, ".new");
        var built = await ToolBuilder.BuildAsync(project, trial, ct).ConfigureAwait(false);
        if (!built.Ok) throw new ToolPackageException(string.Join(Environment.NewLine, built.Errors));

        ToolInfo info;
        var probe = ToolInstance.Load(built.EntryPath!, "dev", expectedId, development: true);
        try
        {
            info = probe.Info;
        }
        finally
        {
            probe.Dispose();
        }
        if (Session(info.Id) is not null) throw new ToolPackageException($"{info.Name} is in developer mode already.");

        // A release left from an earlier time in developer mode.
        var oldRelease = Path.Combine(_registry.Root, info.Id, "release.json");
        if (File.Exists(oldRelease)) File.Delete(oldRelease);
        var entry = new ToolDevEntry(info.Id, Directory.Exists(folder) ? Path.GetFullPath(folder) : Path.GetDirectoryName(project)!, project, _time.GetUtcNow(), realData);
        CopyInto(trial, _registry.BinDirectory(info.Id));
        _registry.Add(entry);
        var session = Open(entry);
        session.BuildTook = built.Took;
        if (Slot(info.Id) is null)
        {
            session.NeedsRestart = true;
            Raise(info.Id);
        }
        else
        {
            await Dispatcher.UIThread.InvokeAsync(() => Load(session)).GetTask().ConfigureAwait(false);
        }
        _log.LogInformation("Developer mode on for {Id} from {Source}", info.Id, entry.Source);
        return session;
    }

    /// <summary>
    /// Turns developer mode off: the installed package runs again (a new tool leaves the menu at Helm's next start).
    /// The test data is kept a week.
    /// </summary>
    public async Task TurnOffAsync(string id)
    {
        ToolDevSession? session;
        lock (_sessions)
        {
            _sessions.Remove(id, out session);
        }
        session?.Dispose();
        _registry.Remove(id, _time.GetUtcNow());
        if (Slot(id) is { } slot && slot.Current.IsDevelopment && _runtime.Catalog.Store.Candidates().FirstOrDefault(c => c.Manifest.Id == id) is { } package)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                try
                {
                    _runtime.Pages(slot).SwapIn(ToolInstance.Load(package.EntryPath, package.Manifest.Version, id, development: false, collectible: true));
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "{Id} {Version} did not start after developer mode", id, package.Manifest.Version);
                }
            }).GetTask().ConfigureAwait(false);
        }
        _forks.Close(id);
        _log.LogInformation("Developer mode off for {Id}", id);
        Raise(id);
    }

    internal DateTimeOffset? TestDataCopiedAt(string id) =>
        Slot(id)?.Current is { IsDevelopment: true, UsesRealData: false } tool ? _forks.CopiedAt(tool.Info) : null;

    internal async Task<int> ResetTestDataAsync(ToolDevSession session)
    {
        var slot = Slot(session.Id) ?? throw new InvalidOperationException("The tool is not running yet: restart Helm first.");
        if (session.Entry.RealData) throw new InvalidOperationException($"{slot.Current.Info.Name} runs on its real data: there is no test data to reset.");
        var copied = _forks.Refresh(slot.Current.Info);
        // The page shows what it read when it opened: load the build again so it reads the fresh copy.
        await Dispatcher.UIThread.InvokeAsync(() => Load(session)).GetTask().ConfigureAwait(false);
        return copied;
    }

    internal async Task BuildAsync(ToolDevSession session)
    {
        lock (session)
        {
            if (session.Building)
            {
                session.BuildAgain = true;
                return;
            }
            session.Building = true;
        }
        try
        {
            do
            {
                lock (session) session.BuildAgain = false;
                session.State = ToolDevState.Building;
                Raise(session.Id);
                var output = _registry.BuildDirectory(session.Id);
                ToolBuildResult built;
                try
                {
                    built = await ToolBuilder.BuildAsync(session.Entry.Project, output, _stop.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                session.BuildTook = built.Took;
                if (!built.Ok)
                {
                    session.State = ToolDevState.Failed;
                    session.Errors = built.Errors;
                    _log.LogInformation("Developer build of {Id} failed: {Error}", session.Id, built.Errors.FirstOrDefault());
                    Raise(session.Id);
                    continue;
                }
                var bin = _registry.BinDirectory(session.Id);
                // Every assembly of the build, not only the entry: a change in a tool's second assembly (its UI) alone
                // leaves the entry byte for byte the same.
                var same = Directory.EnumerateFiles(output, "*.dll").All(dll => SameFile(dll, Path.Combine(bin, Path.GetFileName(dll))));
                CopyInto(output, bin);
                if (same && session.State != ToolDevState.Failed && Slot(session.Id)?.Current.IsDevelopment == true)
                {
                    // Nothing changed (builds are deterministic): no reload.
                    session.State = ToolDevState.Ready;
                    session.Errors = [];
                    Raise(session.Id);
                    continue;
                }
                if (Slot(session.Id) is null)
                {
                    session.State = ToolDevState.Ready;
                    session.Errors = [];
                    session.NeedsRestart = true;
                    Raise(session.Id);
                    continue;
                }
                await Dispatcher.UIThread.InvokeAsync(() => Load(session)).GetTask().ConfigureAwait(false);
            }
            while (BuildAgain(session));
        }
        finally
        {
            lock (session) session.Building = false;
        }
    }

    private static bool BuildAgain(ToolDevSession session)
    {
        lock (session) return session.BuildAgain;
    }

    /// <summary>Loads the build in the tool's bin folder in place of the running version (UI thread).</summary>
    private void Load(ToolDevSession session)
    {
        var slot = Slot(session.Id);
        if (slot is null) return;
        var entry = Path.Combine(_registry.BinDirectory(session.Id), ToolBuilder.AssemblyNameOf(session.Entry.Project) + ".dll");
        try
        {
            var next = ToolInstance.Load(entry, "dev", session.Id, development: true, realData: session.Entry.RealData);
            session.LoadTook = _runtime.Pages(slot).SwapIn(next);
            session.LoadedAt = _time.GetUtcNow();
            session.State = ToolDevState.Ready;
            session.Errors = [];
            _log.LogInformation("Developer build of {Id} loaded in {Ms} ms", session.Id, (int)session.LoadTook.Value.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            session.State = ToolDevState.Failed;
            session.Errors = [$"The new build did not open: {ex.GetBaseException().Message}", .. (ex.GetBaseException().StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(8)];
            _log.LogWarning(ex, "Developer build of {Id} did not open", session.Id);
        }
        Raise(session.Id);
    }

    private ToolDevSession Open(ToolDevEntry entry)
    {
        var session = new ToolDevSession(this, entry);
        lock (_sessions) _sessions[entry.Id] = session;
        try
        {
            session.Watch(Quiet);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            session.State = ToolDevState.Failed;
            session.Errors = [$"{entry.Source} cannot be watched: {ex.Message}"];
        }
        return session;
    }

    private ToolSlot? Slot(string id) => _runtime.Catalog.Slots.GetValueOrDefault(id);

    private void Raise(string id) => Changed?.Invoke(this, id);

    private static bool SameFile(string a, string b)
    {
        if (!File.Exists(b)) return false;
        var x = new FileInfo(a);
        var y = new FileInfo(b);
        return x.Length == y.Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    private static void CopyInto(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var session in Sessions) session.Dispose();
        _stop.Dispose();
    }
}
