using Helm.Core.Settings;
using Helm.Sdk;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost.Updates;

/// <summary>What one update check found for a tool.</summary>
public sealed record ToolUpdatePlan(string Id, ToolIndexEntry Entry);

/// <summary>Where a packaged tool stands with its updates.</summary>
public enum ToolUpdateState
{
    /// <summary>No check has worked yet this run.</summary>
    NotChecked,
    UpToDate,
    /// <summary>A newer version is out and this tool updates only when told (<see cref="ToolUpdater.UpdateNowAsync"/>).</summary>
    Available,
    /// <summary>A new tool or version is installed and runs once Helm restarts (on a PC: or its page reloads).</summary>
    WaitsForRestart,
    /// <summary>An update failed, needs a newer Helm, or the tool has no usable version.</summary>
    Problem,
    /// <summary>In developer mode: updates wait until it is off.</summary>
    Development,
}

/// <summary>A packaged tool's line in General → Updates.</summary>
/// <param name="Version">The version running (else installed); null when none is usable.</param>
/// <param name="Target">The version available or waiting for a restart.</param>
/// <param name="Detail">A sentence for the state (what failed, what to do); null when the state says it all.</param>
/// <param name="AutoUpdate">New versions install on their own; off: they are offered.</param>
public sealed record ToolUpdateStatus(string Id, string Name, string? Version, ToolUpdateState State, string? Target, string? Detail, bool AutoUpdate);

/// <summary>Where the index and the packages come from; tests and test rigs give their own.</summary>
public interface IToolIndexSource
{
    /// <summary>The index and its signature.</summary>
    Task<(byte[] Json, string Signature)> GetIndexAsync(CancellationToken ct);

    Task<byte[]> DownloadAsync(string url, CancellationToken ct);
}

/// <summary>
/// The index on GitHub: the branch "tool-packages" of Helm's repository, which only CI writes (the index and the
/// packages), read through raw.githubusercontent.com: no API, so no rate limit. Not a GitHub release: the repository's
/// releases are immutable once published, and Helm's own updater reads the latest release. HELM_TOOL_INDEX points at
/// another index (a URL, or a local file whose packages are local files too).
/// </summary>
public sealed class GitHubToolIndexSource(HttpClient http) : IToolIndexSource
{
    public const string Repository = "huyhung1404/helm";
    public const string Branch = "tool-packages";
    public static readonly string DefaultIndexUrl = $"https://raw.githubusercontent.com/{Repository}/{Branch}/tool-index.json";

    public static string IndexUrl => Environment.GetEnvironmentVariable("HELM_TOOL_INDEX") is { Length: > 0 } custom ? custom : DefaultIndexUrl;

    public async Task<(byte[] Json, string Signature)> GetIndexAsync(CancellationToken ct)
    {
        var url = IndexUrl;
        var json = await DownloadAsync(url, ct).ConfigureAwait(false);
        var signature = System.Text.Encoding.ASCII.GetString(await DownloadAsync(url + ".sig", ct).ConfigureAwait(false));
        return (json, signature);
    }

    public Task<byte[]> DownloadAsync(string url, CancellationToken ct) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile ? File.ReadAllBytesAsync(uri.LocalPath, ct)
        : !url.Contains("://", StringComparison.Ordinal) ? File.ReadAllBytesAsync(url, ct)
        : http.GetByteArrayAsync(url, ct);
}

/// <summary>
/// Keeps the packaged tools up to date (docs/tool-packages.md §2): reads the signed index at start and every 6 hours,
/// and installs what this device's channel (Helm's own update channel) should have and does not. An installed version
/// is offered to the running tool at once on a PC (it swaps in place when no page of the tool is open, otherwise the
/// page offers "Reload"); on Android it runs from the next start.
/// </summary>
public sealed class ToolUpdater : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    public static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(30);

    private readonly ToolRuntime _runtime;
    private readonly IToolIndexSource _source;
    private readonly Func<string> _channel;
    private readonly IReadOnlyList<string> _trustedKeys;
    private readonly bool _swapInPlace;
    private readonly TimeProvider _time;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, string> _notes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ToolUpdatePlan> _available = new(StringComparer.Ordinal);
    private ITimer? _timer;

    /// <param name="channel">"stable" or "preview": the device's channel, read at each check.</param>
    /// <param name="swapInPlace">Offer an installed version to the running tool (PC); false: from the next start (Android).</param>
    public ToolUpdater(ToolRuntime runtime, IToolIndexSource source, Func<string> channel, IReadOnlyList<string> trustedKeys, bool swapInPlace,
        ILoggerFactory loggers, TimeProvider? time = null)
    {
        _runtime = runtime;
        _source = source;
        _channel = channel;
        _trustedKeys = trustedKeys;
        _swapInPlace = swapInPlace;
        _time = time ?? TimeProvider.System;
        _log = loggers.CreateLogger("Helm.ToolHost.Updates");
        // "Install again" on a removed tool: no need to wait hours for the next check.
        runtime.Restored += (_, _) => _ = CheckAsync(CancellationToken.None);
    }

    /// <summary>The packaged tools of this run (General → Tools lists them through it).</summary>
    public ToolRuntime Runtime => _runtime;

    /// <summary>A check finished or a tool's note changed; raised on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The last index read (null before the first check that worked).</summary>
    public ToolIndex? Index { get; private set; }

    public DateTimeOffset? LastChecked { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>A line about a tool's update ("Installed 0.3.0: restart Helm", "Needs a newer Helm"); null when none.</summary>
    public string? Note(string id)
    {
        lock (_notes) return _notes.GetValueOrDefault(id);
    }

    /// <summary>The channel read at each check: Helm's own ("stable" or "preview").</summary>
    public string Channel => _channel();

    /// <summary>
    /// Each packaged tool's update state, for General → Updates: the version running, a newer one offered or waiting
    /// for a restart, or what went wrong. Worked out from what is installed, so it still holds after later checks.
    /// </summary>
    public IReadOnlyList<ToolUpdateStatus> Status()
    {
        var list = new List<ToolUpdateStatus>();
        foreach (var e in _runtime.Catalog.Entries().Where(e => !e.Removed).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var note = Note(e.Id);
            var auto = IsAutoUpdate(e.Id);
            ToolUpdatePlan? offer;
            lock (_notes) offer = _available.GetValueOrDefault(e.Id);
            var version = e.Running ?? e.Version;
            ToolUpdateStatus status;
            if (e.Development)
                status = new(e.Id, e.Name, version, ToolUpdateState.Development, null, "Updates wait until developer mode is off.", auto);
            else if (e.Version is null || e.Problem is not null && !e.Loaded)
                status = new(e.Id, e.Name, version, ToolUpdateState.Problem, null, e.Problem ?? "No usable version.", auto);
            else if (offer is not null)
                // An offer comes first: it is the one thing to do here (a tool not running yet still says so).
                status = new(e.Id, e.Name, version, ToolUpdateState.Available, offer.Entry.Version,
                    e.Loaded ? null : $"{e.Version} is installed: restart Helm to add it.", auto);
            else if (!e.Loaded)
                status = new(e.Id, e.Name, null, ToolUpdateState.WaitsForRestart, e.Version, "Installed: restart Helm to add it.", auto);
            else if (e.Running is { } running && running != e.Version)
                status = new(e.Id, e.Name, running, ToolUpdateState.WaitsForRestart, e.Version,
                    _swapInPlace ? "Reload it on its page, or restart Helm." : "It starts the next time Helm opens.", auto);
            else if (note is not null && (note.Contains("did not install", StringComparison.Ordinal) || note.Contains("needs a newer Helm", StringComparison.Ordinal)))
                status = new(e.Id, e.Name, version, ToolUpdateState.Problem, null, note, auto);
            else
                status = new(e.Id, e.Name, version, LastChecked is null ? ToolUpdateState.NotChecked : ToolUpdateState.UpToDate, null,
                    note is not null && note.StartsWith(UpdatedPrefix, StringComparison.Ordinal) ? note : null, auto);
            list.Add(status);
        }
        return list;
    }

    // ---- which tools update on their own ----------------------------------------------------------------------------

    private string PrefsFile => Path.Combine(_runtime.Catalog.Store.Root, "update-prefs.json");

    private HashSet<string>? _manual;

    /// <summary>Tools whose new versions are only offered; kept next to the packages, on this device.</summary>
    private HashSet<string> Manual
    {
        get
        {
            if (_manual is not null) return _manual;
            try
            {
                _manual = File.Exists(PrefsFile)
                    ? new HashSet<string>(System.Text.Json.JsonSerializer.Deserialize<UpdatePrefs>(File.ReadAllText(PrefsFile))?.Manual ?? [], StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal);
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                _log.LogWarning("Tool update choices unreadable: {Error}", ex.Message);
                _manual = new HashSet<string>(StringComparer.Ordinal);
            }
            return _manual;
        }
    }

    /// <summary>New versions of the tool install on their own (the default); off: they are offered in General → Updates.</summary>
    public bool IsAutoUpdate(string id)
    {
        lock (_notes) return !Manual.Contains(id);
    }

    public void SetAutoUpdate(string id, bool on)
    {
        lock (_notes)
        {
            if (on ? !Manual.Remove(id) : !Manual.Add(id)) return;
            Directory.CreateDirectory(_runtime.Catalog.Store.Root);
            File.WriteAllText(PrefsFile, System.Text.Json.JsonSerializer.Serialize(new UpdatePrefs { Manual = Manual.Order(StringComparer.Ordinal).ToList() }));
        }
        Changed?.Invoke(this, EventArgs.Empty);
        // Turned back on: what was offered installs now.
        if (on && _available.ContainsKey(id)) _ = UpdateNowAsync(id);
    }

    /// <summary>Installs the version offered for a tool that does not update on its own.</summary>
    /// <returns>False when nothing was offered or it did not install (the reason is in its status).</returns>
    public async Task<bool> UpdateNowAsync(string id)
    {
        ToolUpdatePlan? plan;
        lock (_notes) plan = _available.GetValueOrDefault(id);
        if (plan is null) return false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await InstallAsync(plan, CancellationToken.None).ConfigureAwait(false);
            lock (_notes) _available.Remove(id);
            return true;
        }
        catch (Exception ex) when (ex is ToolPackageException or HttpRequestException or IOException or FormatException or TaskCanceledException)
        {
            _log.LogError(ex, "Tool {Id} {Version} did not install", plan.Id, plan.Entry.Version);
            SetNote(plan.Id, $"{plan.Entry.Version} did not install: {ex.Message}");
            return false;
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class UpdatePrefs
    {
        public List<string> Manual { get; set; } = [];
    }

    private string StateFile => Path.Combine(_runtime.Catalog.Store.Root, "index-seen.txt");

    /// <summary>Checks soon after Helm starts, then every 6 hours.</summary>
    public void Start()
    {
        _timer = _time.CreateTimer(_ => _ = CheckAsync(CancellationToken.None), null, FirstCheck, Interval);
    }

    /// <summary>Reads the index and installs what is missing. Never throws: a failure is kept in <see cref="LastError"/>.</summary>
    /// <returns>The versions installed.</returns>
    public async Task<IReadOnlyList<ToolUpdatePlan>> CheckAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var index = await ReadIndexAsync(ct).ConfigureAwait(false);
            // A removed tool the index no longer lists cannot be installed again: it leaves General → Tools.
            foreach (var gone in _runtime.Catalog.Store.Entries().Where(e => e.Removed && index.For(e.Id, _runtime.Platform, _channel()) is null))
                _runtime.Catalog.Store.Forget(gone.Id);
            var plans = Plan(index, _runtime.Catalog.Store.Entries(), _runtime.Platform, _channel(), out var notes);
            lock (_notes)
            {
                _notes.Clear();
                foreach (var (id, note) in notes) _notes[id] = note;
                _available.Clear();
                // A tool that updates only when told: its new version is offered, not installed.
                foreach (var plan in plans.Where(p => Manual.Contains(p.Id))) _available[plan.Id] = plan;
            }
            var installed = new List<ToolUpdatePlan>();
            foreach (var plan in plans.Where(p => IsAutoUpdate(p.Id)))
            {
                try
                {
                    await InstallAsync(plan, ct).ConfigureAwait(false);
                    installed.Add(plan);
                }
                catch (Exception ex) when (ex is ToolPackageException or HttpRequestException or IOException or FormatException)
                {
                    _log.LogError(ex, "Tool {Id} {Version} did not install", plan.Id, plan.Entry.Version);
                    SetNote(plan.Id, $"{plan.Entry.Version} did not install: {ex.Message}");
                }
            }
            LastError = null;
            return installed;
        }
        catch (Exception ex) when (ex is ToolPackageException or HttpRequestException or IOException or TaskCanceledException)
        {
            LastError = ex.Message;
            _log.LogWarning("Tool updates: {Error}", ex.Message);
            return [];
        }
        finally
        {
            LastChecked = _time.GetUtcNow();
            _gate.Release();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Reads and verifies the index; refuses one older than the last one seen.</summary>
    public async Task<ToolIndex> ReadIndexAsync(CancellationToken ct)
    {
        var (json, signature) = await _source.GetIndexAsync(ct).ConfigureAwait(false);
        var index = ToolIndex.Verify(json, signature, _trustedKeys);
        var seen = File.Exists(StateFile) && DateTimeOffset.TryParse(File.ReadAllText(StateFile), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : DateTimeOffset.MinValue;
        if (index.Updated < seen) throw new ToolPackageException($"The tool index is older ({index.Updated:u}) than one already seen ({seen:u}).");
        Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
        File.WriteAllText(StateFile, index.Updated.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Index = index;
        return index;
    }

    /// <summary>
    /// What to install: for every tool of the index on this platform, the channel's version when it is newer than
    /// every installed one, not set aside on this device, and needs no newer SDK than Helm's.
    /// </summary>
    public static IReadOnlyList<ToolUpdatePlan> Plan(ToolIndex index, IReadOnlyList<ToolStoreEntry> installed, string platform, string channel,
        out IReadOnlyDictionary<string, string> notes)
    {
        var plans = new List<ToolUpdatePlan>();
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in index.Tools.Keys.Where(ToolInfo.IsValidId).Order(StringComparer.Ordinal))
        {
            var entry = index.For(id, platform, channel);
            if (entry is null || !ToolVersion.TryParse(entry.Version, out var version)) continue;
            var have = installed.FirstOrDefault(e => e.Id == id);
            if (have is { Removed: true }) continue;
            if (have is not null)
            {
                if (have.Bad.Contains(entry.Version)) continue;
                if (have.Versions.Any(v => ToolVersion.TryParse(v, out var h) && h.CompareTo(version) >= 0)) continue;
            }
            if (!Version.TryParse(entry.Sdk, out var sdk) || !SdkVersion.Supports(sdk))
            {
                found[id] = $"{entry.Version} needs a newer Helm (SDK {entry.Sdk}).";
                continue;
            }
            plans.Add(new ToolUpdatePlan(id, entry));
        }
        notes = found;
        return plans;
    }

    /// <summary>Downloads, checks and installs one version (the index's hash, then the package's own signature and hashes).</summary>
    public async Task InstallAsync(ToolUpdatePlan plan, CancellationToken ct)
    {
        var bytes = await _source.DownloadAsync(plan.Entry.Url, ct).ConfigureAwait(false);
        if (ToolSignature.Sha256(bytes) != plan.Entry.Sha256) throw new ToolPackageException("The download does not match the index's hash.");
        var temp = Path.Combine(_runtime.Catalog.Store.Root, $".download-{Guid.NewGuid():N}.zip");
        Directory.CreateDirectory(_runtime.Catalog.Store.Root);
        await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
        ToolManifest manifest;
        try
        {
            manifest = _runtime.Catalog.Store.Install(temp);
        }
        finally
        {
            File.Delete(temp);
        }
        if (manifest.Id != plan.Id || manifest.Version != plan.Entry.Version)
            throw new ToolPackageException($"The index said {plan.Id} {plan.Entry.Version}; the package is {manifest.Id} {manifest.Version}.");
        _log.LogInformation("Tool {Id} {Version} installed", manifest.Id, manifest.Version);
        Offer(manifest.Id, manifest.Version);
    }

    private void Offer(string id, string version)
    {
        if (!_runtime.Catalog.Slots.TryGetValue(id, out var slot))
        {
            SetNote(id, $"{version} installed: restart Helm to add it.");
            return;
        }
        if (!_swapInPlace)
        {
            SetNote(id, $"{version} installed: it runs from Helm's next start.");
            return;
        }
        // A tool in developer mode keeps its build; turning developer mode off loads this version.
        if (slot.Current.IsDevelopment) return;
        var candidate = _runtime.Catalog.Store.Candidates().FirstOrDefault(c => c.Manifest.Id == id && c.Manifest.Version == version);
        if (candidate is null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _runtime.Pages(slot).Offer(candidate));
        // Said once it runs (Status shows it then): a swap in place has no restart to wait for, so nothing else would.
        SetNote(id, $"{UpdatedPrefix}{version} at {_time.GetLocalNow():HH:mm}, without a restart.");
    }

    private const string UpdatedPrefix = "Updated to ";

    private void SetNote(string id, string note)
    {
        lock (_notes) _notes[id] = note;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _gate.Dispose();
    }
}
