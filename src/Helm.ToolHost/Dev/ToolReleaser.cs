using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Helm.ToolHost.Updates;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost.Dev;

public enum ToolReleaseStep
{
    /// <summary>Checks, the Release build, tests, commit and tag, push.</summary>
    Preparing,
    /// <summary>The tag is pushed; CI builds or waits for approval in Actions.</summary>
    InCi,
    /// <summary>The version is in the index and installed here: developer mode ends.</summary>
    Done,
    /// <summary>A check, the push or CI failed (see the message).</summary>
    Failed,
}

/// <summary>Where a release from developer mode is; kept in &lt;data&gt;/dev/&lt;id&gt;/release.json so a restart resumes it.</summary>
public sealed record ToolReleaseState(string Version, string Tag, string? Commit, ToolReleaseStep Step, string Message, string? Url = null);

/// <summary>
/// Release from developer mode (docs/tool-packages.md §4): checks the tool (its folder committed, a Release build, its
/// tests, the SDK check), sets the new version in tool.json, commits it as "release(&lt;id&gt;): v&lt;version&gt;", tags
/// tool/&lt;id&gt;/v&lt;version&gt; and pushes the tag (the commit goes with it), then follows CI until the index lists
/// that version built from that commit: it installs it here and turns developer mode off.
/// </summary>
public sealed class ToolReleaser
{
    public static readonly TimeSpan PollEvery = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(2);

    private readonly ToolDeveloper _developer;
    private readonly ToolUpdater _updater;
    private readonly HttpClient _http;
    private readonly ILogger _log;

    public ToolReleaser(ToolDeveloper developer, ToolUpdater updater, HttpClient http, ILoggerFactory loggers)
    {
        _developer = developer;
        _updater = updater;
        _http = http;
        _log = loggers.CreateLogger("Helm.ToolHost.Release");
    }

    private string StateFile(string id) => Path.Combine(_developer.Registry.Root, id, "release.json");

    public ToolReleaseState? State(string id)
    {
        try
        {
            return File.Exists(StateFile(id)) ? JsonSerializer.Deserialize<ToolReleaseState>(File.ReadAllBytes(StateFile(id)), ToolManifest.Json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The version the band offers: the next patch after tool.json's.</summary>
    public string? SuggestedVersion(ToolDevSession session)
    {
        try
        {
            return ToolSource.Read(session.Entry.Source) is { } source ? ToolSource.NextPatch(source.Version) : null;
        }
        catch (Exception ex) when (ex is ToolPackageException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Clears a finished or failed release from the band.</summary>
    public void Forget(string id)
    {
        if (File.Exists(StateFile(id))) File.Delete(StateFile(id));
        _developer.RaiseChanged(id);
    }

    /// <summary>Follows releases left waiting for CI when Helm stopped.</summary>
    public void Resume(CancellationToken ct)
    {
        foreach (var session in _developer.Sessions)
        {
            if (State(session.Id) is { Step: ToolReleaseStep.InCi } state) _ = FollowAsync(session, state, ct);
        }
    }

    /// <summary>Prepares and pushes the release of <paramref name="version"/>, then follows CI in the background.</summary>
    /// <returns>False when a step failed (the state says which).</returns>
    public async Task<bool> ReleaseAsync(ToolDevSession session, string version, CancellationToken ct)
    {
        var id = session.Id;
        var tag = $"tool/{id}/v{version}";
        void Step(string message) => Save(id, new ToolReleaseState(version, tag, null, ToolReleaseStep.Preparing, message));
        bool Fail(string message)
        {
            Save(id, new ToolReleaseState(version, tag, null, ToolReleaseStep.Failed, message));
            _log.LogWarning("Release of {Id} {Version}: {Problem}", id, version, message);
            return false;
        }

        var folder = session.Entry.Source;
        Step("Checking…");
        ToolSource? source;
        try
        {
            source = ToolSource.Read(folder);
        }
        catch (ToolPackageException ex)
        {
            return Fail(ex.Message);
        }
        if (source is null) return Fail($"No {ToolSource.FileName} in {folder}: CI finds the tool by it (id, version, windows project).");
        if (source.Id != id) return Fail($"{ToolSource.FileName} says id “{source.Id}”, the tool is “{id}”.");
        if (!ToolVersion.TryParse(version, out var next)) return Fail($"“{version}” is not a version (x.y.z).");
        if (next.CompareTo(ToolVersion.Parse(source.Version)) <= 0) return Fail($"{version} is not newer than {source.Version}.");

        var git = await Git(folder, ct, "status", "--porcelain", "--", ".").ConfigureAwait(false);
        if (!git.Ok) return Fail($"Not a git folder: {git.LastLines(2)}");
        if (git.Output.Trim().Length > 0) return Fail($"Commit the tool's changes first:{Environment.NewLine}{git.LastLines()}");
        if ((await Git(folder, ct, "rev-parse", "-q", "--verify", "refs/tags/" + tag).ConfigureAwait(false)).Ok) return Fail($"The tag {tag} exists already.");

        Step("Building in Release…");
        var output = Path.Combine(_developer.Registry.Root, id, "release");
        if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        var windows = Path.Combine(folder, source.Windows);
        var build = await ToolProcess.RunAsync("dotnet", folder, ct, "build", windows, "-c", "Release", "-o", output, "--nologo", "-v", "q", "-clp:NoSummary", "-p:UseAppHost=false").ConfigureAwait(false);
        if (!build.Ok) return Fail("The Release build failed:" + Environment.NewLine + string.Join(Environment.NewLine, ToolBuilder.Errors(build.Output.Split('\n').Select(l => l.TrimEnd()).ToList(), build.ExitCode, windows)));
        if (ToolSdkCheck.Problems(output) is { Count: > 0 } problems) return Fail(string.Join(Environment.NewLine, problems));
        if (source.Tests is { } tests)
        {
            Step("Running the tests…");
            var test = await ToolProcess.RunAsync("dotnet", folder, ct, "test", Path.Combine(folder, tests), "-c", "Release", "--nologo").ConfigureAwait(false);
            if (!test.Ok) return Fail("The tests failed:" + Environment.NewLine + test.LastLines());
        }

        Step($"Committing and tagging {version}…");
        ToolSource.SetVersion(folder, version);
        var commit = await Git(folder, ct, "commit", "-m", $"release({id}): v{version}", "--", ToolSource.FileName).ConfigureAwait(false);
        if (!commit.Ok)
        {
            ToolSource.SetVersion(folder, source.Version);
            return Fail("git commit failed: " + commit.LastLines(3));
        }
        var sha = (await Git(folder, ct, "rev-parse", "HEAD").ConfigureAwait(false)).Output.Trim();
        var tagged = await Git(folder, ct, "tag", "-a", tag, "-m", $"{session.Entry.Id} {version}").ConfigureAwait(false);
        if (!tagged.Ok) return Fail("git tag failed: " + tagged.LastLines(3));

        Step($"Pushing {tag}…");
        var push = await Git(folder, ct, "push", "origin", "refs/tags/" + tag).ConfigureAwait(false);
        if (!push.Ok)
            return Fail($"The commit and tag {tag} are made here, but the push failed: {push.LastLines(3)}{Environment.NewLine}Push it yourself: git push origin {tag}");

        var state = new ToolReleaseState(version, tag, sha, ToolReleaseStep.InCi, "Pushed. CI builds it; approve the run in Actions.",
            $"https://github.com/{GitHubToolIndexSource.Repository}/actions/workflows/tool-release.yml");
        Save(id, state);
        _log.LogInformation("Release of {Id} {Version} pushed ({Commit})", id, version, sha);
        _ = FollowAsync(session, state, ct);
        return true;
    }

    /// <summary>Asks CI and the index every 2 minutes until the version is published (or CI failed).</summary>
    private async Task FollowAsync(ToolDevSession session, ToolReleaseState state, CancellationToken ct)
    {
        var until = DateTimeOffset.UtcNow + GiveUpAfter;
        while (!ct.IsCancellationRequested && DateTimeOffset.UtcNow < until)
        {
            try
            {
                if (await PublishedAsync(session.Id, state, ct).ConfigureAwait(false) is { } entry)
                {
                    await _updater.InstallAsync(new ToolUpdatePlan(session.Id, entry), ct).ConfigureAwait(false);
                    Save(session.Id, state with { Step = ToolReleaseStep.Done, Message = $"{state.Version} is released and runs here. Developer mode is off." });
                    await _developer.TurnOffAsync(session.Id).ConfigureAwait(false);
                    return;
                }
                if (await RunAsync(state.Tag, ct).ConfigureAwait(false) is { } run)
                {
                    var next = run.Failed
                        ? state with { Step = ToolReleaseStep.Failed, Message = "CI failed: open the run.", Url = run.Url }
                        : state with { Message = run.Status, Url = run.Url };
                    if (next != state) Save(session.Id, state = next);
                    if (run.Failed) return;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or ToolPackageException or IOException or JsonException or TaskCanceledException)
            {
                _log.LogInformation("Release of {Id} {Version}: {Problem}", session.Id, state.Version, ex.Message);
            }
            try
            {
                await Task.Delay(PollEvery, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>The index's entry for this release on this platform, built from the pushed commit; null until then.</summary>
    private async Task<ToolIndexEntry?> PublishedAsync(string id, ToolReleaseState state, CancellationToken ct)
    {
        var index = await _updater.ReadIndexAsync(ct).ConfigureAwait(false);
        var entry = index.Find(id, "windows", ToolIndex.Preview) is { } preview && preview.Version == state.Version ? preview
            : index.Find(id, "windows", ToolIndex.Stable) is { } stable && stable.Version == state.Version ? stable
            : null;
        return entry is not null && (state.Commit is null || entry.Commit == state.Commit) ? entry : null;
    }

    private sealed record CiRun(string Status, bool Failed, string Url);

    /// <summary>The tag's run of tool-release.yml, from GitHub's public API (60 requests an hour without a token).</summary>
    private async Task<CiRun?> RunAsync(string tag, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{GitHubToolIndexSource.Repository}/actions/workflows/tool-release.yml/runs?branch={Uri.EscapeDataString(tag)}&per_page=1");
        request.Headers.UserAgent.ParseAdd("Helm-ToolReleaser");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        if (json?["workflow_runs"]?[0] is not { } run) return null;
        var status = run["status"]?.GetValue<string>();
        var conclusion = run["conclusion"]?.GetValue<string>();
        var url = run["html_url"]?.GetValue<string>() ?? "";
        return status switch
        {
            "waiting" => new CiRun("Waiting for your approval in Actions.", false, url),
            "queued" or "pending" or "requested" => new CiRun("Queued in CI.", false, url),
            "in_progress" => new CiRun("CI is building and publishing it.", false, url),
            "completed" when conclusion == "success" => new CiRun("Published; installing…", false, url),
            "completed" => new CiRun($"CI {conclusion}.", conclusion is "failure" or "cancelled" or "timed_out" or "startup_failure", url),
            _ => new CiRun($"CI: {status}.", false, url),
        };
    }

    private static Task<ToolProcess.Result> Git(string folder, CancellationToken ct, params string[] args) => ToolProcess.RunAsync("git", folder, ct, args);

    private void Save(string id, ToolReleaseState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StateFile(id))!);
        File.WriteAllBytes(StateFile(id), JsonSerializer.SerializeToUtf8Bytes(state, ToolManifest.Json));
        _developer.RaiseChanged(id);
    }
}
