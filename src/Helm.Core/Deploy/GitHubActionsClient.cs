using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Helm.Core.Deploy;

/// <summary>A workflow run as Helm reads it.</summary>
public sealed record ActionsRun(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("head_branch")] string? HeadBranch,
    [property: JsonPropertyName("head_sha")] string HeadSha,
    [property: JsonPropertyName("event")] string Event,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("conclusion")] string? Conclusion,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("run_started_at")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("html_url")] string HtmlUrl,
    [property: JsonPropertyName("actor")] ActionsUser? Actor,
    [property: JsonPropertyName("triggering_actor")] ActionsUser? TriggeringActor,
    [property: JsonPropertyName("run_attempt")] int Attempt = 1)
{
    /// <summary>"tool-release.yml" from ".github/workflows/tool-release.yml" (or "...@refs/tags/x").</summary>
    public string WorkflowFile => System.IO.Path.GetFileName(Path.Split('@')[0]);
}

public sealed record ActionsUser([property: JsonPropertyName("login")] string Login);

public sealed record ActionsStep(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("conclusion")] string? Conclusion,
    [property: JsonPropertyName("number")] int Number,
    [property: JsonPropertyName("started_at")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("completed_at")] DateTimeOffset? CompletedAt);

public sealed record ActionsJob(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("conclusion")] string? Conclusion,
    [property: JsonPropertyName("started_at")] DateTimeOffset? StartedAt,
    [property: JsonPropertyName("completed_at")] DateTimeOffset? CompletedAt,
    [property: JsonPropertyName("steps")] IReadOnlyList<ActionsStep>? Steps);

public sealed record PendingDeployment(
    [property: JsonPropertyName("environment")] PendingEnvironment Environment,
    [property: JsonPropertyName("current_user_can_approve")] bool CanApprove);

public sealed record PendingEnvironment([property: JsonPropertyName("id")] long Id, [property: JsonPropertyName("name")] string Name);

/// <summary>Who the token belongs to and when it stops working.</summary>
public sealed record TokenCheck(string Login, DateTimeOffset? ExpiresAt);

public sealed class GitHubApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// The few GitHub Actions calls a release needs, for one repository. Without a token it reads only (public repo,
/// 60 calls an hour); with one it can also approve, cancel and start runs. The token is never logged or shown.
/// </summary>
public sealed partial class GitHubActionsClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly string _token;

    public GitHubActionsClient(HttpClient http, string repository, string? token = null)
    {
        _http = http;
        Repository = repository;
        _token = token ?? "";
    }

    /// <summary>"owner/name".</summary>
    public string Repository { get; }

    public bool HasToken => _token.Length > 0;

    private string Api(string path) => $"https://api.github.com/repos/{Repository}/{path}";

    /// <summary>The token's owner and expiry, or an exception saying why it does not work for this repository.</summary>
    public async Task<TokenCheck> CheckTokenAsync(CancellationToken ct = default)
    {
        using var user = await SendAsync(HttpMethod.Get, "https://api.github.com/user", null, ct).ConfigureAwait(false);
        var login = (await user.Content.ReadFromJsonAsync<ActionsUser>(Json, ct).ConfigureAwait(false))!.Login;
        DateTimeOffset? expires = null;
        if (user.Headers.TryGetValues("github-authentication-token-expiration", out var values)
            && DateTimeOffset.TryParse(values.First().Replace(" UTC", "Z"), out var parsed)) expires = parsed;
        // Reading runs needs "Actions: read" on this repository.
        using var runs = await SendAsync(HttpMethod.Get, Api("actions/runs?per_page=1"), null, ct).ConfigureAwait(false);
        return new TokenCheck(login, expires);
    }

    public async Task<ActionsRun> GetRunAsync(long id, CancellationToken ct = default) =>
        await GetAsync<ActionsRun>(Api($"actions/runs/{id}"), ct).ConfigureAwait(false);

    /// <summary>The newest runs of a workflow, newest first; <paramref name="branch"/> is a branch or a tag name.</summary>
    public async Task<IReadOnlyList<ActionsRun>> ListRunsAsync(string workflowFile, string? branch = null, string? @event = null, int count = 10, CancellationToken ct = default)
    {
        var query = $"per_page={count}";
        if (branch is not null) query += "&branch=" + Uri.EscapeDataString(branch);
        if (@event is not null) query += "&event=" + Uri.EscapeDataString(@event);
        var page = await GetAsync<RunsPage>(Api($"actions/workflows/{Uri.EscapeDataString(workflowFile)}/runs?{query}"), ct).ConfigureAwait(false);
        return page.WorkflowRuns;
    }

    public async Task<IReadOnlyList<ActionsJob>> ListJobsAsync(long runId, CancellationToken ct = default) =>
        (await GetAsync<JobsPage>(Api($"actions/runs/{runId}/jobs?per_page=50"), ct).ConfigureAwait(false)).Jobs;

    /// <summary>The environments the run waits on for a reviewer (empty when it waits on none).</summary>
    public async Task<IReadOnlyList<PendingDeployment>> PendingAsync(long runId, CancellationToken ct = default) =>
        await GetAsync<List<PendingDeployment>>(Api($"actions/runs/{runId}/pending_deployments"), ct).ConfigureAwait(false);

    /// <summary>Approves the run's waiting environments (needs a token whose owner is a required reviewer).</summary>
    public async Task ApproveAsync(long runId, IReadOnlyList<long> environmentIds, string comment, CancellationToken ct = default)
    {
        RequireToken();
        using var _ = await SendAsync(HttpMethod.Post, Api($"actions/runs/{runId}/pending_deployments"),
            new { environment_ids = environmentIds, state = "approved", comment }, ct).ConfigureAwait(false);
    }

    public async Task CancelAsync(long runId, CancellationToken ct = default)
    {
        RequireToken();
        using var _ = await SendAsync(HttpMethod.Post, Api($"actions/runs/{runId}/cancel"), null, ct).ConfigureAwait(false);
    }

    /// <summary>Runs the failed jobs (and those that need them) of a finished run again: its next attempt.</summary>
    public async Task RerunFailedJobsAsync(long runId, CancellationToken ct = default)
    {
        RequireToken();
        using var _ = await SendAsync(HttpMethod.Post, Api($"actions/runs/{runId}/rerun-failed-jobs"), null, ct).ConfigureAwait(false);
    }

    /// <summary>What a release may read by path: nothing private, nothing that leaves the repository.</summary>
    [GeneratedRegex(@"^(releases(/tags/[\w.+-]+)?|actions/(runs/\d+(/jobs)?|workflows/[\w.-]+/runs)|check-runs/\d+/annotations|contents/tool-index\.json)(\?[\w.=&%-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Readable();

    /// <summary>The JSON at a path under the repository, only those <see cref="Readable"/> names (a file: its content).</summary>
    public async Task<string> ReadAsync(string path, CancellationToken ct = default)
    {
        if (!Readable().IsMatch(path)) throw new ArgumentException($"A batch does not read '{path}'.", nameof(path));
        var accept = path.StartsWith("contents/", StringComparison.Ordinal) ? "application/vnd.github.raw+json" : null;
        using var response = await SendAsync(HttpMethod.Get, Api(path), null, ct, accept).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Starts a workflow by hand ("Run workflow") on <paramref name="gitRef"/>.</summary>
    public async Task DispatchAsync(string workflowFile, string gitRef, IReadOnlyDictionary<string, string> inputs, CancellationToken ct = default)
    {
        RequireToken();
        using var _ = await SendAsync(HttpMethod.Post, Api($"actions/workflows/{Uri.EscapeDataString(workflowFile)}/dispatches"),
            new { @ref = gitRef, inputs }, ct).ConfigureAwait(false);
    }

    /// <summary>A file of the repository at a commit (raw, no token: the repository is public).</summary>
    public async Task<byte[]> ReadFileAtAsync(string commitSha, string path, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://raw.githubusercontent.com/{Repository}/{commitSha}/{path}");
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new GitHubApiException(response.StatusCode, $"{path} at {Short(commitSha)}: {(int)response.StatusCode}");
        return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    private void RequireToken()
    {
        if (!HasToken) throw new InvalidOperationException("This needs the release token.");
    }

    private async Task<T> GetAsync<T>(string url, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, url, null, ct).ConfigureAwait(false);
        return (await response.Content.ReadFromJsonAsync<T>(Json, ct).ConfigureAwait(false))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, CancellationToken ct, string? accept = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept ?? "application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Helm", "1.0"));
        if (HasToken) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return response;
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var status = response.StatusCode;
        response.Dispose();
        throw new GitHubApiException(status, Describe(status, text));
    }

    private static string Describe(HttpStatusCode status, string body)
    {
        string? message = null;
        try
        {
            message = JsonDocument.Parse(body).RootElement.GetProperty("message").GetString();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
        }
        return status switch
        {
            HttpStatusCode.Unauthorized => "GitHub không nhận token (hết hạn hoặc đã bị thu hồi).",
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound => $"Token thiếu quyền với repo này ({(int)status}: {message}).",
            _ => $"GitHub trả lỗi {(int)status}: {message ?? "không rõ"}",
        };
    }

    internal static string Short(string sha) => sha.Length > 7 ? sha[..7] : sha;

    private sealed record RunsPage([property: JsonPropertyName("workflow_runs")] List<ActionsRun> WorkflowRuns);

    private sealed record JobsPage([property: JsonPropertyName("jobs")] List<ActionsJob> Jobs);
}
