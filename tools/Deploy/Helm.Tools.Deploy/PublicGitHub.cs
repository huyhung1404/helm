using System.Net.Http.Headers;
using System.Text.Json;

namespace Helm.Tools.Deploy;

/// <summary>
/// What Deploy reads from GitHub without a token (the repository is public; 60 calls an hour, so it reads little):
/// CI of a commit, Helm's releases, the tools index, a run after its batch closed. While a batch is open it reads through
/// the batch instead (<see cref="Reader"/>), which has 5000 calls an hour.
/// </summary>
public sealed class PublicGitHub(HttpClient http, string repository)
{
    /// <summary>The title of the workflow's warning for a test that failed, then passed when run again (scripts/test-retry.ps1).</summary>
    public const string FlakyTitle = "Passed on retry";

    public string Repository { get; } = repository;

    /// <summary>Reads a path under the repository with Helm's token (an open batch's ReadAsync); null: without one.</summary>
    public Func<string, CancellationToken, Task<string>>? Reader { get; set; }

    /// <param name="raw">An API file read: the file itself, not its JSON description.</param>
    private async Task<JsonDocument> GetAsync(string url, CancellationToken ct, bool raw = false)
    {
        var api = $"https://api.github.com/repos/{Repository}/";
        if (Reader is { } reader && url.StartsWith(api, StringComparison.Ordinal))
        {
            try
            {
                return JsonDocument.Parse(await reader(url[api.Length..], ct).ConfigureAwait(false));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // The batch just closed, or its token may not read this: the public way below.
            }
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Helm-Deploy", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(raw ? "application/vnd.github.raw" : "application/vnd.github+json"));
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.Headers.TryGetValues("x-ratelimit-remaining", out var left) && left.First() == "0" && !response.IsSuccessStatusCode)
        {
            var until = response.Headers.TryGetValues("x-ratelimit-reset", out var reset) && long.TryParse(reset.First(), out var unix)
                ? $", đọc lại được lúc {DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime():HH:mm}" : "";
            throw new HttpRequestException($"GitHub hết lượt đọc không token (60 lần/giờ cho cả máy){until}.", null, response.StatusCode);
        }
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"GitHub {(int)response.StatusCode} cho {url}", null, response.StatusCode);
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
    }

    /// <summary>The CI workflow's state on a commit.</summary>
    public async Task<CiState> CiAsync(string sha, CancellationToken ct = default)
    {
        using var doc = await GetAsync($"https://api.github.com/repos/{Repository}/actions/workflows/ci.yml/runs?head_sha={sha}&per_page=5", ct).ConfigureAwait(false);
        var runs = doc.RootElement.GetProperty("workflow_runs").EnumerateArray().ToList();
        if (runs.Count == 0) return CiState.Unknown;
        if (runs.Any(r => r.GetProperty("status").GetString() != "completed")) return CiState.Running;
        return runs.All(r => r.GetProperty("conclusion").GetString() == "success") ? CiState.Green : CiState.Red;
    }

    /// <summary>
    /// Why CI is red on a commit, read without a token: the failure annotations of each failed job (CI writes one per
    /// failed test; the compiler writes build errors), else the failed step's name. At most <paramref name="max"/>.
    /// </summary>
    public async Task<IReadOnlyList<string>> CiProblemsAsync(string sha, int max = 6, CancellationToken ct = default)
    {
        using var doc = await GetAsync($"https://api.github.com/repos/{Repository}/actions/workflows/ci.yml/runs?head_sha={sha}&per_page=5", ct).ConfigureAwait(false);
        var failedRuns = doc.RootElement.GetProperty("workflow_runs").EnumerateArray()
            .Where(r => r.GetProperty("status").GetString() == "completed" && r.GetProperty("conclusion").GetString() is not ("success" or "skipped"))
            .Select(r => r.GetProperty("id").GetInt64()).ToList();
        var problems = new List<string>();
        foreach (var run in failedRuns)
        {
            problems.AddRange((await RunNotesAsync(run, ct).ConfigureAwait(false)).Failures);
            if (problems.Count > 0) break; // one failed run says enough (the other branch runs the same commit)
        }
        return problems.Distinct().Take(max).ToList();
    }

    /// <summary>
    /// What a run's last attempt says about itself: why each failed job failed (its failure annotations: a test's name and
    /// message, a build error; else the failed step), and the tests that passed only when run again.
    /// </summary>
    public async Task<RunNotes> RunNotesAsync(long run, CancellationToken ct = default)
    {
        using var jobs = await GetAsync($"https://api.github.com/repos/{Repository}/actions/runs/{run}/jobs?per_page=50", ct).ConfigureAwait(false);
        var (failures, flaky) = (new List<string>(), new List<string>());
        foreach (var job in jobs.RootElement.GetProperty("jobs").EnumerateArray())
        {
            var failed = job.GetProperty("conclusion").GetString() == "failure";
            if (!failed && job.GetProperty("conclusion").GetString() != "success") continue;
            using var notes = await GetAsync($"https://api.github.com/repos/{Repository}/check-runs/{job.GetProperty("id").GetInt64()}/annotations?per_page=50", ct)
                .ConfigureAwait(false);
            flaky.AddRange(FlakyTests(notes.RootElement));
            if (!failed) continue;
            var found = FailureNotes(notes.RootElement);
            failures.AddRange(found.Count > 0 ? found : [FailedStep(job)]);
        }
        return new RunNotes(failures.Distinct().ToList(), flaky.Distinct().ToList());
    }

    /// <summary>The tests that failed and then passed when run again, by name.</summary>
    public static IReadOnlyList<string> FlakyTests(JsonElement annotations) =>
        annotations.EnumerateArray()
            .Where(a => a.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == FlakyTitle)
            .Select(a => (a.GetProperty("message").GetString() ?? "").Split('\n')[0].Trim())
            .Where(m => m.Length > 0)
            .ToList();

    /// <summary>The failure annotations, without GitHub's own "Process completed with exit code" line.</summary>
    public static IReadOnlyList<string> FailureNotes(JsonElement annotations) =>
        annotations.EnumerateArray()
            .Where(a => a.GetProperty("annotation_level").GetString() == "failure")
            .Select(a => (a.GetProperty("message").GetString() ?? "").Trim())
            .Where(m => m.Length > 0 && !m.StartsWith("Process completed with exit code", StringComparison.Ordinal))
            .Select(m => m.Replace("\r", "").Split('\n')[0])
            .ToList();

    private static string FailedStep(JsonElement job)
    {
        var name = job.GetProperty("name").GetString();
        var step = job.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array
            ? steps.EnumerateArray().FirstOrDefault(s => s.GetProperty("conclusion").GetString() == "failure") : default;
        return step.ValueKind == JsonValueKind.Object ? $"{name}: bước \"{step.GetProperty("name").GetString()}\" hỏng" : $"{name} hỏng";
    }

    public async Task<IReadOnlyList<HelmRelease>> ReleasesAsync(CancellationToken ct = default)
    {
        using var doc = await GetAsync($"https://api.github.com/repos/{Repository}/releases?per_page=8", ct).ConfigureAwait(false);
        var list = new List<HelmRelease>();
        var latestSeen = false;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.GetProperty("draft").GetBoolean()) continue;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith('v')) continue;
            var pre = r.GetProperty("prerelease").GetBoolean();
            var latest = !pre && !latestSeen;
            latestSeen |= latest;
            var date = r.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String ? p.GetDateTimeOffset() : DateTimeOffset.MinValue;
            list.Add(new HelmRelease(tag[1..], date, latest, FirstBullet(r.TryGetProperty("body", out var b) ? b.GetString() : null)));
        }
        return list;
    }

    /// <summary>Each tool's Windows versions in the signed index (read, not verified: Helm verifies before installing).</summary>
    /// <param name="fresh">
    /// Read through GitHub's API instead of raw.githubusercontent.com, whose cache serves the old index for minutes
    /// after a release (and ignores query strings). The API counts against the hourly limit: only to check a release.
    /// </param>
    public async Task<IReadOnlyList<PublishedTool>> ToolsAsync(CancellationToken ct = default, bool fresh = false)
    {
        using var doc = fresh
            ? await GetAsync($"https://api.github.com/repos/{Repository}/contents/tool-index.json?ref=tool-packages", ct, raw: true).ConfigureAwait(false)
            : await GetAsync($"https://raw.githubusercontent.com/{Repository}/tool-packages/tool-index.json", ct).ConfigureAwait(false);
        var list = new List<PublishedTool>();
        foreach (var tool in doc.RootElement.GetProperty("tools").EnumerateObject())
        {
            if (!tool.Value.TryGetProperty("windows", out var windows)) continue;
            string? Version(string channel) => windows.TryGetProperty(channel, out var e) ? e.GetProperty("version").GetString() : null;
            list.Add(new PublishedTool(tool.Name, Version("stable"), Version("preview")));
        }
        return list;
    }

    /// <summary>Helm's release for the tag is published with its Windows setup and both APKs, each with a digest; else why not.</summary>
    public async Task<string?> CheckHelmReleaseAsync(string tag, CancellationToken ct = default)
    {
        using var doc = await GetAsync($"https://api.github.com/repos/{Repository}/releases/tags/{tag}", ct).ConfigureAwait(false);
        if (doc.RootElement.GetProperty("draft").GetBoolean()) return "Bản phát hành vẫn là nháp.";
        var assets = doc.RootElement.GetProperty("assets").EnumerateArray()
            .ToDictionary(a => a.GetProperty("name").GetString()!, a => a.TryGetProperty("digest", out var d) ? d.GetString() : null);
        foreach (var name in new[] { "Helm-win-Setup.exe", "Helm-android.apk" })
        {
            if (!assets.TryGetValue(name, out var digest)) return $"Thiếu {name}.";
            if (digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal)) return $"{name} không có mã băm SHA-256.";
        }
        return null;
    }

    /// <summary>A run and its steps without a token (after the batch closed).</summary>
    public async Task<(RunView Run, IReadOnlyList<StepView> Steps)> RunAsync(long id, CancellationToken ct = default)
    {
        using var run = await GetAsync($"https://api.github.com/repos/{Repository}/actions/runs/{id}", ct).ConfigureAwait(false);
        using var jobs = await GetAsync($"https://api.github.com/repos/{Repository}/actions/runs/{id}/jobs?per_page=50", ct).ConfigureAwait(false);
        var r = run.RootElement;
        var view = new RunView(id, r.GetProperty("status").GetString()!, r.GetProperty("conclusion").GetString(), r.GetProperty("html_url").GetString()!);
        return (view, Steps(jobs.RootElement));
    }

    internal static IReadOnlyList<StepView> Steps(JsonElement jobs)
    {
        var list = new List<StepView>();
        foreach (var j in jobs.GetProperty("jobs").EnumerateArray())
        {
            var job = j.GetProperty("name").GetString()!;
            if (!j.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array) continue;
            foreach (var s in steps.EnumerateArray())
                list.Add(new StepView(job, s.GetProperty("name").GetString()!, s.GetProperty("status").GetString()!, s.GetProperty("conclusion").GetString(),
                    Time(s, "started_at"), Time(s, "completed_at")));
        }
        return list;
    }

    private static DateTimeOffset? Time(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetDateTimeOffset() : null;

    private static string FirstBullet(string? body)
    {
        var line = (body ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("- ", StringComparison.Ordinal));
        if (line is null) return "";
        var text = line[2..].Replace("`", "");
        return text.Length > 90 ? text[..90] + "…" : text;
    }
}
