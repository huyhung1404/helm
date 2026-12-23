using Helm.Sdk.Data;
using Helm.Sdk.Releasing;

namespace Helm.Tools.Deploy;

/// <summary>The real page's data and actions: the repository folder (git), GitHub's public reads, the batch runner.</summary>
public sealed class DeployBackend : IDeployBackend
{
    /// <summary>Where Hùng's clone usually is (used until a folder is chosen).</summary>
    public const string DefaultFolder = @"C:\Project\Helm";

    private readonly IReleaseGate _gate;
    private readonly BatchRunner _runner;
    private readonly PublicGitHub _github;
    private readonly DeployStore _store;
    private readonly IToolSettingsStore<DeploySettings> _settings;
    private readonly OverlayHost _overlay;

    public DeployBackend(IReleaseGate gate, BatchRunner runner, PublicGitHub github, DeployStore store, IToolSettingsStore<DeploySettings> settings, OverlayHost overlay)
    {
        _gate = gate;
        _runner = runner;
        _github = github;
        _store = store;
        _settings = settings;
        _overlay = overlay;
        runner.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public string Repository => _gate.Repository;

    public bool Sandbox => _gate.IsSandbox;

    public bool TokenSet => _gate.IsConfigured;

    public string? RepoFolder
    {
        get => _settings.Current.RepoFolder ?? (Directory.Exists(Path.Combine(DefaultFolder, ".git")) ? DefaultFolder : null);
        set => _settings.Update(s => s.RepoFolder = string.IsNullOrWhiteSpace(value) ? null : value);
    }

    public BatchModel? Running => _runner.Current;

    public BatchProgress? Progress => _runner.Latest ?? _runner.Current?.Progress;

    public bool IsRunning => _runner.IsRunning;

    public event EventHandler? Changed;

    public async Task<DeployData> LoadAsync(CancellationToken ct = default)
    {
        var history = _store.History();
        if (string.IsNullOrEmpty(_gate.Repository))
            return new DeployData([], [], [], [], history, "Deploy đang chạy ở chế độ dev: đặt repo thử trong General → Releases → Test repository trước.");
        var releases = await Try(() => _github.ReleasesAsync(ct), []);
        var published = await Try(() => _github.ToolsAsync(ct), []);
        if (!_gate.IsSupported) return new DeployData([], [], releases, Rows(null, published, []), history, "Deploy cần Helm trên PC.");
        if (RepoFolder is not { } folder) return new DeployData([], [], releases, Rows(null, published, []), history, "Chọn thư mục repo Helm ở trên.");

        var repo = await new RepoReader(new ProcessGit(folder)).ReadAsync(fetch: true, ct).ConfigureAwait(false);
        var ci = repo.Problem is null ? await Try(() => _github.CiAsync(repo.Head, ct), CiState.Unknown) : CiState.Unknown;
        var candidates = ReleasePlanner.Candidates(repo, published);
        var problems = ci == CiState.Red ? await Try(() => _github.CiProblemsAsync(repo.Head, ct: ct), []) : [];
        var checks = ReleasePlanner.Checks(repo, _gate.Repository, ci, _gate.IsConfigured, candidates.Any(c => c.Kind == ItemKind.Helm), problems);
        return new DeployData(candidates, checks, releases, Rows(repo, published, candidates), history, repo.Problem);
    }

    public Task<string?> StartAsync(IReadOnlyList<CandidateRow> picked) =>
        RepoFolder is { } folder ? _runner.StartAsync(new ProcessGit(folder), picked) : Task.FromResult<string?>("Chọn thư mục repo Helm trước.");

    public void Stop() => _runner.Stop();

    public void ShowOverlay() => _overlay.Show();

    public void OpenTokenSettings() => _gate.OpenSettings();

    /// <summary>One row per tool: what is published, what waits in the repository.</summary>
    private static IReadOnlyList<ToolVersions> Rows(RepoSnapshot? repo, IReadOnlyList<PublishedTool> published, IReadOnlyList<Candidate> candidates)
    {
        var ids = (repo?.Tools.Where(t => t.Windows).Select(t => t.Id) ?? []).Concat(published.Select(p => p.Id)).Distinct().ToList();
        return ids.Select(id =>
        {
            var source = repo?.Tools.FirstOrDefault(t => t.Id == id);
            var pub = published.FirstOrDefault(p => p.Id == id);
            var preview = pub?.Preview is { } p && (pub.Stable is null || ReleaseFiles.Compare(p, pub.Stable) > 0) ? p : null;
            var next = candidates.FirstOrDefault(c => c.Key == id && c.Kind == ItemKind.Tool)?.To;
            return new ToolVersions(id, source is null ? id : ReleasePlanner.Name(source), Color(id), pub?.Stable, preview, [], source?.Changes.Count ?? 0, next);
        }).ToList();
    }

    private static string Color(string id)
    {
        string[] colours = ["#22D3EE", "#A78BFA", "#F59E0B", "#F97316", "#34D399", "#60A5FA", "#F472B6"];
        return colours[Math.Abs(id.Aggregate(17, (h, c) => h * 31 + c)) % colours.Length];
    }

    private static async Task<T> Try<T>(Func<Task<T>> read, T fallback)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return fallback;
        }
    }
}
