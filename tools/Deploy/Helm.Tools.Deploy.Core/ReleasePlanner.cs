using System.Text.RegularExpressions;

namespace Helm.Tools.Deploy;

/// <summary>A tool's versions in the tools index (Windows), as published.</summary>
public sealed record PublishedTool(string Id, string? Stable, string? Preview);

public enum CiState
{
    Unknown,
    Running,
    Green,
    Red,
}

/// <summary>What may go into the next batch, and what must hold before it starts.</summary>
public static partial class ReleasePlanner
{
    /// <summary>Helm when CHANGELOG has an [Unreleased] section; each tool with commits since its tag; each preview not yet stable.</summary>
    public static IReadOnlyList<Candidate> Candidates(RepoSnapshot repo, IReadOnlyList<PublishedTool> published)
    {
        var list = new List<Candidate>();
        if (repo.Problem is not null) return list;
        if (repo.Unreleased.Count > 0)
        {
            var from = repo.HelmLastTag?.TrimStart('v') ?? repo.HelmVersion ?? "0.0.0";
            list.Add(new Candidate("helm", "Helm", ItemKind.Helm, from, ReleaseFiles.NextMinor(from), repo.Unreleased.Select(Short).ToList()));
        }
        foreach (var tool in repo.Tools.Where(t => t.Windows))
        {
            var last = tool.LastVersion;
            var newer = last is null || ReleaseFiles.Compare(tool.Version, last) > 0;
            if (tool.Changes.Count == 0 && !newer) continue;
            var to = last is null ? tool.Version : newer ? tool.Version : ReleaseFiles.NextPatch(last);
            list.Add(new Candidate(tool.Id, Name(tool), ItemKind.Tool, last, to, tool.Changes.Select(Subject).ToList()));
        }
        foreach (var p in published)
        {
            if (p.Preview is null || (p.Stable is not null && ReleaseFiles.Compare(p.Preview, p.Stable) <= 0)) continue;
            var name = repo.Tools.FirstOrDefault(t => t.Id == p.Id) is { } t ? Name(t) : p.Id;
            list.Add(new Candidate(p.Id + ":stable", name, ItemKind.Promote, p.Preview + " preview", p.Preview + " stable",
                [p.Stable is null ? "Chưa có bản stable nào." : $"Stable hiện tại: {p.Stable}"], Stable: true));
        }
        return list;
    }

    /// <summary>The checks shown under the candidates (a blocking one stops the batch).</summary>
    /// <param name="ciProblems">Why CI is red (failed tests, build errors), shown in its check.</param>
    public static IReadOnlyList<PreCheck> Checks(RepoSnapshot repo, string repository, CiState ci, bool tokenSet, bool helmPicked,
        IReadOnlyList<string>? ciProblems = null)
    {
        if (repo.Problem is not null) return [new("Repository", false, repo.Problem)];
        var checks = new List<PreCheck>
        {
            string.Equals(repo.Origin, repository, StringComparison.OrdinalIgnoreCase)
                ? new("Repository", true, $"origin = {repository}")
                : new("Repository", false, $"origin của thư mục là {repo.Origin ?? "?"}, không phải {repository}."),
            repo.Branch != "main"
                ? new("On main", false, $"Đang ở nhánh {repo.Branch}: chuyển sang main.")
                : !repo.Clean ? new("On main", false, "Có thay đổi chưa commit: commit hoặc cất đi trước.")
                : new("On main", true, "main, không có thay đổi chưa commit."),
            repo.UpToDate
                ? new("Up to date", true, $"main = origin/main = origin/develop = {Short7(repo.Head)}")
                : new("Up to date", false, repo.OriginMain is null ? "Không thấy origin/main." :
                    repo.Head != repo.OriginMain ? $"main ({Short7(repo.Head)}) khác origin/main ({Short7(repo.OriginMain)}): pull hoặc push trước."
                    : $"origin/develop ({Short7(repo.OriginDevelop ?? "?")}) khác origin/main: gộp develop vào main trước."),
            ci switch
            {
                CiState.Green => new("CI green", true, "Build và test đều qua trên commit này."),
                CiState.Running => new("CI green", false, "CI còn đang chạy trên commit này: đợi nó xong.", Blocking: false),
                CiState.Red => new("CI green", false, ciProblems is { Count: > 0 }
                    ? "CI trên commit này bị đỏ:\n" + string.Join("\n", ciProblems.Select(p => "• " + p))
                    : "CI trên commit này bị đỏ: sửa trước khi phát hành."),
                _ => new("CI green", false, "Chưa thấy CI cho commit này.", Blocking: false),
            },
            tokenSet ? new("Token", true, "Token phát hành đã đặt (General → Releases).") : new("Token", false, "Chưa có token: đặt trong General → Releases."),
        };
        if (helmPicked && repo.Unreleased.Count == 0) checks.Insert(3, new("Changelog", false, "CHANGELOG không có mục [Unreleased]: viết thay đổi vào đó trước."));
        else if (repo.Unreleased.Count > 0) checks.Insert(3, new("Changelog", true, $"[Unreleased] có {repo.Unreleased.Count} dòng: thành mục của bản mới."));
        return checks;
    }

    public static string Name(ToolSourceInfo tool) => tool.Folder;

    private static string Short7(string sha) => sha.Length > 7 ? sha[..7] : sha;

    /// <summary>A CHANGELOG bullet cut at its first sentence.</summary>
    private static string Short(string bullet)
    {
        var text = Regex.Replace(bullet, @"`([^`]*)`", "$1");
        var end = text.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 && end < 140 ? text[..end] : text.Length > 140 ? text[..140] + "…" : text;
    }

    /// <summary>"feat(flow): add x" → "add x".</summary>
    public static string Subject(string subject) => ConventionalPrefix().Replace(subject, "");

    [GeneratedRegex(@"^[a-z]+(\([^)]*\))?!?:\s*")]
    private static partial Regex ConventionalPrefix();
}
