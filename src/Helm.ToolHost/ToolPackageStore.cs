using System.IO.Compression;
using System.Text.Json;
using Helm.Sdk;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>An installed, verified package version ready to load.</summary>
public sealed record ToolCandidate(ToolManifest Manifest, string Directory)
{
    public string EntryPath => Path.Combine(Directory, Manifest.Entry.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>What the store knows about one tool (General → Tools).</summary>
/// <param name="Removed">The user removed the tool: it no longer loads or updates; "Install again" brings it back.</param>
/// <param name="Name">Its name, kept when it was removed (nothing of it loads to say it then); null otherwise.</param>
public sealed record ToolStoreEntry(string Id, string? Current, IReadOnlyList<string> Versions, IReadOnlyList<string> Bad, string? Problem, bool Removed = false,
    string? Name = null);

/// <summary>
/// The tool packages on this device:
/// <code>
/// &lt;root&gt;/inbox/*.zip              installed at the next start (adb push, a copied file, the updater)
/// &lt;root&gt;/&lt;id&gt;/&lt;version&gt;/…        manifest.json, signature, lib/…
/// &lt;root&gt;/&lt;id&gt;/state.json          the version in use, failed opens, versions that failed
/// </code>
/// Every package is verified when installed (signature, platform, SDK, file hashes) and its hashes again before each
/// load. The last <see cref="Keep"/> versions stay for rollback; a version whose page failed to open
/// <see cref="FailuresBeforeRollback"/> times in a row is set aside for the one before it.
/// </summary>
public sealed class ToolPackageStore(string root, string platform, IReadOnlyList<string> trustedKeys, ILogger logger)
{
    public const int Keep = 3;
    public const int FailuresBeforeRollback = 2;

    public string Root { get; } = root;

    public string Inbox => Path.Combine(Root, "inbox");

    // ---- install ---------------------------------------------------------------------------------------------------

    /// <summary>Installs every zip in the inboxes (Helm's own and <paramref name="more"/>), then deletes it. Never throws.</summary>
    public IReadOnlyList<string> ProcessInboxes(IEnumerable<string>? more = null)
    {
        var done = new List<string>();
        foreach (var inbox in new[] { Inbox }.Concat(more ?? []))
        {
            if (!System.IO.Directory.Exists(inbox)) continue;
            foreach (var zip in System.IO.Directory.GetFiles(inbox, "*.zip").Order(StringComparer.Ordinal))
            {
                try
                {
                    var manifest = Install(zip);
                    done.Add($"{manifest.Id} {manifest.Version}");
                    logger.LogInformation("Tool package {Id} {Version} installed from {Zip}", manifest.Id, manifest.Version, zip);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Tool package {Zip} was not installed", zip);
                }
                finally
                {
                    TryDelete(zip);
                }
            }
        }
        return done;
    }

    /// <summary>Verifies and installs a package zip, and makes it the version in use.</summary>
    /// <exception cref="ToolPackageException">Not signed by a trusted key, another platform, a newer SDK, a file that
    /// does not match its hash, or a path outside lib/.</exception>
    public ToolManifest Install(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var manifestBytes = ReadEntry(zip, "manifest.json") ?? throw new ToolPackageException("No manifest.json.");
        var signature = ReadEntry(zip, "signature") is { } s ? System.Text.Encoding.ASCII.GetString(s) : throw new ToolPackageException("Not signed.");
        if (!ToolSignature.Verify(manifestBytes, signature, trustedKeys)) throw new ToolPackageException("The signature is not from a trusted key.");
        var manifest = ToolManifest.Parse(manifestBytes);
        CheckFits(manifest);

        var entries = zip.Entries.Where(e => !e.FullName.EndsWith('/')).ToDictionary(e => e.FullName, StringComparer.Ordinal);
        foreach (var name in entries.Keys)
        {
            if (name is "manifest.json" or "signature") continue;
            if (!manifest.Files.ContainsKey(name)) throw new ToolPackageException($"“{name}” is not in the manifest.");
        }

        var toolDir = Path.Combine(Root, manifest.Id);
        var target = Path.Combine(toolDir, manifest.Version);
        var temp = Path.Combine(toolDir, $".installing-{Guid.NewGuid():N}");
        System.IO.Directory.CreateDirectory(temp);
        try
        {
            foreach (var (path, hash) in manifest.Files)
            {
                if (!entries.TryGetValue(path, out var entry)) throw new ToolPackageException($"“{path}” is missing.");
                var file = Path.Combine(temp, path.Replace('/', Path.DirectorySeparatorChar));
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using (var from = entry.Open())
                using (var to = File.Create(file))
                    from.CopyTo(to);
                using var check = File.OpenRead(file);
                if (ToolSignature.Sha256(check) != hash) throw new ToolPackageException($"“{path}” does not match its hash.");
            }
            File.WriteAllBytes(Path.Combine(temp, "manifest.json"), manifestBytes);
            File.WriteAllText(Path.Combine(temp, "signature"), signature);
            if (System.IO.Directory.Exists(target)) System.IO.Directory.Delete(target, recursive: true);
            System.IO.Directory.Move(temp, target);
        }
        catch
        {
            TryDeleteDirectory(temp);
            throw;
        }

        var state = ReadState(manifest.Id);
        state.Current = manifest.Version;
        state.Failures = 0;
        state.Bad.Remove(manifest.Version);
        state.Removed = false; // installed by hand (an inbox) after it was removed: it is wanted again
        WriteState(manifest.Id, state);
        Prune(manifest.Id, state);
        return manifest;
    }

    // ---- load ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The version of each tool to load now: the one in use, or, when it failed too often or no longer verifies, the
    /// newest older one that verifies. Problems are logged and listed in <see cref="Entries"/>.
    /// </summary>
    public IReadOnlyList<ToolCandidate> Candidates()
    {
        var list = new List<ToolCandidate>();
        if (!System.IO.Directory.Exists(Root)) return list;
        foreach (var toolDir in System.IO.Directory.GetDirectories(Root))
        {
            var id = Path.GetFileName(toolDir);
            if (!ToolInfo.IsValidId(id)) continue;
            var state = ReadState(id);
            if (state.Removed)
            {
                // Removed last run: its files go now, before anything of it is loaded. state.json stays, so the updater
                // does not bring the tool back.
                foreach (var dir in System.IO.Directory.GetDirectories(toolDir)) TryDeleteDirectory(dir);
                if (state.Current is not null)
                {
                    logger.LogInformation("Tool {Id} removed", id);
                    state.Current = null;
                    WriteState(id, state);
                }
                continue;
            }
            if (state.Current is null) continue;

            if (state.Failures >= FailuresBeforeRollback)
            {
                logger.LogWarning("Tool {Id} {Version} failed to open {Count} times: setting it aside", id, state.Current, state.Failures);
                SetAside(id, state, $"{state.Current} failed to open {state.Failures} times");
            }

            while (state.Current is { } version)
            {
                var problem = Verify(id, version, out var candidate);
                if (candidate is not null)
                {
                    list.Add(candidate);
                    break;
                }
                logger.LogError("Tool {Id} {Version} cannot be loaded: {Problem}", id, version, problem);
                SetAside(id, state, $"{version}: {problem}");
            }
            WriteState(id, state);
        }
        return list;
    }

    /// <summary>A page of the tool opened: the version works.</summary>
    public void RecordOpened(string id)
    {
        var state = ReadState(id);
        if (state.Failures == 0) return;
        state.Failures = 0;
        WriteState(id, state);
    }

    /// <summary>The tool failed to load or its page failed to open; <see cref="FailuresBeforeRollback"/> in a row sets the version aside at the next start.</summary>
    public void RecordFailure(string id, string problem)
    {
        var state = ReadState(id);
        state.Failures++;
        state.LastProblem = problem;
        WriteState(id, state);
    }

    /// <summary>Uses another installed version from the next start (General → Tools, "Use previous version").</summary>
    public void UseVersion(string id, string version)
    {
        if (!System.IO.Directory.Exists(Path.Combine(Root, id, version))) throw new ToolPackageException($"{id} {version} is not installed.");
        var state = ReadState(id);
        state.Current = version;
        state.Failures = 0;
        state.Bad.Remove(version);
        WriteState(id, state);
    }

    /// <summary>
    /// The user removed the tool (General → Tools): from the next start it does not load, its files are deleted and the
    /// updater leaves it out. Its data stays.
    /// </summary>
    public void MarkRemoved(string id, string? name = null)
    {
        var state = ReadState(id);
        state.Removed = true;
        state.Name = name ?? state.Name;
        WriteState(id, state);
    }

    /// <summary>
    /// Forgets a removed tool whose files are gone (its state too), once it can no longer be installed again (the index
    /// no longer lists it): it leaves General → Tools. False when it is not such a tool.
    /// </summary>
    public bool Forget(string id)
    {
        var state = ReadState(id);
        if (!state.Removed || state.Current is not null || InstalledVersions(id).Any()) return false;
        TryDeleteDirectory(Path.Combine(Root, id));
        logger.LogInformation("Tool {Id} forgotten: removed, and no longer offered", id);
        return true;
    }

    /// <summary>Undoes <see cref="MarkRemoved"/>: the tool loads again (still installed) or the updater installs it again.</summary>
    public void Restore(string id)
    {
        var state = ReadState(id);
        if (!state.Removed) return;
        state.Removed = false;
        WriteState(id, state);
    }

    /// <summary>The newest installed version older than the one in use, not set aside; null when there is none.</summary>
    public string? PreviousVersion(string id)
    {
        var state = ReadState(id);
        if (state.Current is null || !ToolVersion.TryParse(state.Current, out var current)) return null;
        return InstalledVersions(id)
            .Where(v => v.CompareTo(current) < 0 && !state.Bad.Contains(v.ToString()))
            .OrderDescending().Select(v => v.ToString()).FirstOrDefault();
    }

    public IReadOnlyList<ToolStoreEntry> Entries()
    {
        if (!System.IO.Directory.Exists(Root)) return [];
        return System.IO.Directory.GetDirectories(Root)
            .Select(Path.GetFileName).OfType<string>().Where(ToolInfo.IsValidId)
            .Select(id =>
            {
                var state = ReadState(id);
                return new ToolStoreEntry(id, state.Current, InstalledVersions(id).OrderDescending().Select(v => v.ToString()).ToList(), state.Bad.ToList(), state.LastProblem, state.Removed, state.Name);
            })
            .ToList();
    }

    // ---- internals -------------------------------------------------------------------------------------------------

    private string? Verify(string id, string version, out ToolCandidate? candidate)
    {
        candidate = null;
        var dir = Path.Combine(Root, id, version);
        try
        {
            var manifestBytes = File.ReadAllBytes(Path.Combine(dir, "manifest.json"));
            var signature = File.ReadAllText(Path.Combine(dir, "signature"));
            if (!ToolSignature.Verify(manifestBytes, signature, trustedKeys)) return "the signature is not from a trusted key";
            var manifest = ToolManifest.Parse(manifestBytes);
            if (manifest.Id != id || manifest.Version != version) return "the manifest does not match its folder";
            CheckFits(manifest);
            foreach (var (path, hash) in manifest.Files)
            {
                using var file = File.OpenRead(Path.Combine(dir, path.Replace('/', Path.DirectorySeparatorChar)));
                if (ToolSignature.Sha256(file) != hash) return $"{path} was changed";
            }
            candidate = new ToolCandidate(manifest, dir);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ToolPackageException or JsonException)
        {
            return ex.Message;
        }
    }

    private void CheckFits(ToolManifest manifest)
    {
        if (manifest.Platform != platform) throw new ToolPackageException($"The package is for {manifest.Platform}, not {platform}.");
        if (!SdkVersion.Supports(manifest.SdkVersion))
            throw new ToolPackageException($"The tool needs Helm SDK {manifest.Sdk}; this Helm has {SdkVersion.Current.ToString(2)}. Update Helm.");
    }

    /// <summary>Marks the version in use as bad and falls back to the previous good one (or none).</summary>
    private void SetAside(string id, ToolState state, string problem)
    {
        if (state.Current is { } bad && !state.Bad.Contains(bad)) state.Bad.Add(bad);
        state.LastProblem = problem;
        state.Failures = 0;
        state.Current = PreviousVersionFrom(id, state);
    }

    private string? PreviousVersionFrom(string id, ToolState state)
    {
        var bad = state.Bad.ToHashSet(StringComparer.Ordinal);
        var current = state.Current is { } c && ToolVersion.TryParse(c, out var v) ? v : (ToolVersion?)null;
        return InstalledVersions(id)
            .Where(x => !bad.Contains(x.ToString()) && (current is null || x.CompareTo(current.Value) < 0))
            .OrderDescending().Select(x => x.ToString()).FirstOrDefault();
    }

    private void Prune(string id, ToolState state)
    {
        var keep = InstalledVersions(id).OrderDescending().Select(v => v.ToString()).Take(Keep).ToHashSet(StringComparer.Ordinal);
        if (state.Current is not null) keep.Add(state.Current);
        foreach (var dir in System.IO.Directory.GetDirectories(Path.Combine(Root, id)))
        {
            var name = Path.GetFileName(dir);
            if (ToolVersion.TryParse(name, out _) && !keep.Contains(name)) TryDeleteDirectory(dir);
        }
    }

    private IEnumerable<ToolVersion> InstalledVersions(string id)
    {
        var dir = Path.Combine(Root, id);
        if (!System.IO.Directory.Exists(dir)) yield break;
        foreach (var sub in System.IO.Directory.GetDirectories(dir))
            if (ToolVersion.TryParse(Path.GetFileName(sub), out var v)) yield return v;
    }

    private static byte[]? ReadEntry(ZipArchive zip, string name)
    {
        if (zip.GetEntry(name) is not { } entry) return null;
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private string StatePath(string id) => Path.Combine(Root, id, "state.json");

    private ToolState ReadState(string id)
    {
        try
        {
            return File.Exists(StatePath(id)) ? JsonSerializer.Deserialize<ToolState>(File.ReadAllBytes(StatePath(id)), ToolManifest.Json) ?? new() : new();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "The state of tool {Id} is unreadable; starting over", id);
            return new();
        }
    }

    private void WriteState(string id, ToolState state)
    {
        System.IO.Directory.CreateDirectory(Path.Combine(Root, id));
        var temp = StatePath(id) + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state, ToolManifest.Json));
        File.Move(temp, StatePath(id), overwrite: true);
    }

    private void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogWarning(ex, "Could not delete {File}", file); }
    }

    private void TryDeleteDirectory(string dir)
    {
        try { if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { logger.LogWarning(ex, "Could not delete {Dir}", dir); }
    }

    private sealed class ToolState
    {
        public string? Current { get; set; }
        public int Failures { get; set; }
        public List<string> Bad { get; set; } = [];
        public string? LastProblem { get; set; }
        public bool Removed { get; set; }
        public string? Name { get; set; }
    }
}
