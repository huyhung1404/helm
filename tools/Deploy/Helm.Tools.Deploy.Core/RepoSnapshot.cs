using System.Text.Json;

namespace Helm.Tools.Deploy;

/// <summary>A tool folder in the repository (tools/&lt;Folder&gt;/tool.json).</summary>
/// <param name="LastTag">The newest tag tool/&lt;id&gt;/v…; null when never released.</param>
/// <param name="Changes">Commit subjects in its folder since <paramref name="LastTag"/> (all of them when never released).</param>
public sealed record ToolSourceInfo(string Id, string Folder, string Version, bool Windows, string? LastTag, IReadOnlyList<string> Changes)
{
    public string? LastVersion => LastTag?[(LastTag.LastIndexOf("/v", StringComparison.Ordinal) + 2)..];

    public string ToolJsonPath => $"tools/{Folder}/tool.json";
}

/// <summary>What the repository folder says, read fresh before a batch (after a fetch).</summary>
/// <param name="Origin">"owner/name" of the remote origin; null when it is not on GitHub.</param>
/// <param name="Problem">Why the folder cannot be used at all (not a git folder…); null when it can.</param>
public sealed record RepoSnapshot(string Folder, string? Origin, string Branch, string Head, bool Clean, string? OriginMain, string? OriginDevelop,
    string? HelmVersion, string? HelmLastTag, IReadOnlyList<string> Unreleased, IReadOnlyList<ToolSourceInfo> Tools, string? Problem = null)
{
    public static RepoSnapshot Broken(string folder, string problem) => new(folder, null, "", "", false, null, null, null, null, [], [], problem);

    public bool UpToDate => OriginMain is not null && Head == OriginMain && OriginDevelop == OriginMain;
}

/// <summary>Reads a <see cref="RepoSnapshot"/> with git (fetches origin first).</summary>
public sealed class RepoReader(IGit git)
{
    public async Task<RepoSnapshot> ReadAsync(bool fetch, CancellationToken ct = default)
    {
        var folder = git.Folder;
        if (!Directory.Exists(folder)) return RepoSnapshot.Broken(folder, "Thư mục không tồn tại.");
        var top = await git.RunAsync(ct, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        if (!top.Ok) return RepoSnapshot.Broken(folder, "Không phải thư mục git: " + top.Said);
        if (fetch)
        {
            var fetched = await git.RunAsync(ct, "fetch", "--quiet", "--tags", "origin").ConfigureAwait(false);
            if (!fetched.Ok) return RepoSnapshot.Broken(folder, "git fetch không chạy được: " + fetched.Said);
        }
        // The configured URL as written (not rewritten by url.*.insteadOf).
        var origin = GitHubRepository((await git.RunAsync(ct, "config", "--get", "remote.origin.url").ConfigureAwait(false)).Text);
        var branch = (await git.RunAsync(ct, "rev-parse", "--abbrev-ref", "HEAD").ConfigureAwait(false)).Text;
        var head = (await git.RunAsync(ct, "rev-parse", "HEAD").ConfigureAwait(false)).Text;
        var clean = (await git.RunAsync(ct, "status", "--porcelain", "--untracked-files=no").ConfigureAwait(false)) is { Ok: true } s && s.Text.Length == 0;
        var originMain = await Sha("origin/main");
        var originDevelop = await Sha("origin/develop");

        var root = top.Text;
        string? helmVersion = null;
        IReadOnlyList<string> unreleased = [];
        if (File.Exists(Path.Combine(root, ReleaseFiles.PropsFile))) helmVersion = ReleaseFiles.HelmVersion(await File.ReadAllTextAsync(Path.Combine(root, ReleaseFiles.PropsFile), ct).ConfigureAwait(false));
        if (File.Exists(Path.Combine(root, ReleaseFiles.ChangelogFile))) unreleased = ReleaseFiles.Unreleased(await File.ReadAllTextAsync(Path.Combine(root, ReleaseFiles.ChangelogFile), ct).ConfigureAwait(false));
        var helmTag = (await git.RunAsync(ct, "tag", "--list", "v*", "--sort=-v:refname").ConfigureAwait(false)).Lines
            .FirstOrDefault(t => !t.Contains('-') && ReleaseFiles.IsVersion(t));

        var tools = new List<ToolSourceInfo>();
        var toolsDir = Path.Combine(root, "tools");
        if (Directory.Exists(toolsDir))
        {
            foreach (var dir in Directory.GetDirectories(toolsDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var file = Path.Combine(dir, "tool.json");
                if (!File.Exists(file)) continue;
                string id, version;
                bool windows;
                try
                {
                    using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
                    id = doc.RootElement.GetProperty("id").GetString()!;
                    version = doc.RootElement.GetProperty("version").GetString()!;
                    windows = doc.RootElement.TryGetProperty("windows", out _);
                }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
                {
                    continue;
                }
                var name = Path.GetFileName(dir);
                var tag = (await git.RunAsync(ct, "tag", "--list", $"tool/{id}/v*", "--sort=-v:refname").ConfigureAwait(false)).Lines.FirstOrDefault();
                var range = tag is null ? "HEAD" : $"{tag}..HEAD";
                var log = await git.RunAsync(ct, "log", "--format=%s", range, "--", $"tools/{name}").ConfigureAwait(false);
                tools.Add(new ToolSourceInfo(id, name, version, windows, tag, log.Lines.Where(l => !l.StartsWith("Merge ", StringComparison.Ordinal)).ToList()));
            }
        }
        return new RepoSnapshot(root, origin, branch, head, clean, originMain, originDevelop, helmVersion, helmTag, unreleased, tools);

        async Task<string?> Sha(string reference) =>
            await git.RunAsync(ct, "rev-parse", "--verify", "--quiet", reference).ConfigureAwait(false) is { Ok: true } r ? r.Text : null;
    }

    /// <summary>"owner/name" from an origin URL (https or ssh); null when it is not GitHub.</summary>
    public static string? GitHubRepository(string url)
    {
        url = url.Trim();
        foreach (var prefix in new[] { "https://github.com/", "http://github.com/", "git@github.com:", "ssh://git@github.com/" })
        {
            if (!url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = url[prefix.Length..].TrimEnd('/');
            if (rest.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) rest = rest[..^4];
            return rest.Count(c => c == '/') == 1 ? rest : null;
        }
        return null;
    }
}
