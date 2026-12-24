using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Helm.Tools.ClaudeEnv;

/// <param name="Root">The folder checked out.</param>
/// <param name="Git">Its git folder.</param>
/// <param name="Common">The repository's git folder: another one for a worktree.</param>
public sealed record GitRepository(string Root, string Git, string Common)
{
    public bool IsWorktree => !ProjectFolders.Same(Git, Common);

    /// <summary>The repository checked out in this very folder; null when there is none.</summary>
    public static GitRepository? At(string folder)
    {
        var git = Path.Combine(folder, ".git");
        try
        {
            if (File.Exists(git))
            {
                var line = File.ReadAllText(git).Trim();
                if (!line.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                git = Path.GetFullPath(line["gitdir:".Length..].Trim(), Path.GetFullPath(folder));
            }
            if (!Directory.Exists(git)) return null;
            var common = Path.Combine(git, "commondir");
            return new(folder, git, File.Exists(common) ? Path.GetFullPath(File.ReadAllText(common).Trim(), git) : git);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The repository a folder is in.</summary>
    public static GitRepository? Around(string folder)
    {
        for (var dir = new DirectoryInfo(folder); dir is not null; dir = dir.Parent)
            if (At(dir.FullName) is { } repo) return repo;
        return null;
    }

    /// <summary>The other folders its branches are checked out in, wherever they are.</summary>
    public IReadOnlyList<string> Worktrees()
    {
        var list = Path.Combine(Common, "worktrees");
        if (!Directory.Exists(list)) return [];
        var found = new List<string>();
        foreach (var entry in Directory.EnumerateDirectories(list))
        {
            try
            {
                var git = Path.GetFullPath(File.ReadAllText(Path.Combine(entry, "gitdir")).Trim(), entry);
                if (File.Exists(git)) found.Add(ProjectFolders.Normal(Path.GetDirectoryName(git)!));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Being made or removed.
            }
        }
        return found;
    }
}

/// <summary>Keeps a project's settings.local.json, which holds a token, out of its git repository.</summary>
public static class GitGuard
{
    private const string Pattern = "**/.claude/settings.local.json*";

    /// <summary>
    /// Before a token is written. The file goes on the repository's own ignore list (.git/info/exclude, never committed).
    /// Ignoring does nothing for a file git tracks already: that one is marked skip-worktree, so git does not see the change
    /// (status, add, commit -a and stash leave it alone). Its cost: git refuses to switch to a branch where the
    /// file differs, until the project follows the PC again.
    /// </summary>
    public static void Protect(string project)
    {
        if (GitRepository.Around(project) is not { } repo) return;
        var file = FileIn(repo, project);
        if (IsTracked(repo, file)) Run(repo, "update-index", "--skip-worktree", "--", file);

        var exclude = Path.Combine(repo.Common, "info", "exclude");
        var text = File.Exists(exclude) ? File.ReadAllText(exclude) : "";
        if (text.Split('\n').Any(l => l.Trim() == Pattern)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(exclude)!);
        File.AppendAllText(exclude, (text.Length > 0 && !text.EndsWith('\n') ? "\n" : "") + "# Helm Env Switch: this file holds a token\n" + Pattern + "\n");
    }

    /// <summary>
    /// After our values are gone from the file: git sees a tracked one again. When it says the same as git's copy it becomes
    /// that copy, so it does not show as changed for its layout alone.
    /// </summary>
    public static void Release(string project)
    {
        if (GitRepository.Around(project) is not { } repo) return;
        var file = FileIn(repo, project);
        if (!IsTracked(repo, file) || !Run(repo, "ls-files", "-v", "--", file).StartsWith("S ", StringComparison.Ordinal)) return;
        Run(repo, "update-index", "--no-skip-worktree", "--", file);
        var path = Path.Combine(repo.Root, file);
        if (!File.Exists(path) || Same(File.ReadAllText(path), Run(repo, "show", ":" + file))) Run(repo, "checkout-index", "-f", "-u", "--", file);
    }

    private static bool Same(string a, string b)
    {
        try
        {
            var options = new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true };
            return JsonNode.DeepEquals(JsonNode.Parse(a.TrimStart('\uFEFF'), documentOptions: options), JsonNode.Parse(b.TrimStart('\uFEFF'), documentOptions: options));
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static string FileIn(GitRepository repo, string project) =>
        Path.GetRelativePath(repo.Root, Path.Combine(project, ".claude", "settings.local.json")).Replace('\\', '/');

    /// <summary>Looks in git's index itself: git is started only for a tracked file.</summary>
    private static bool IsTracked(GitRepository repo, string file)
    {
        var index = Path.Combine(repo.Git, "index");
        if (!File.Exists(index)) return false;
        // A newer index shortens paths, so only the end of the name is sure to be there; git has the last word.
        return File.ReadAllBytes(index).AsSpan().IndexOf(Encoding.UTF8.GetBytes("settings.local.json\0")) >= 0 && Run(repo, "ls-files", "--", file).Length > 0;
    }

    private static string Run(GitRepository repo, params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = repo.Root, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        try
        {
            using var git = Process.Start(info)!;
            var problem = git.StandardError.ReadToEndAsync();
            var text = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode == 0 ? text : throw new InvalidOperationException("Git báo lỗi nên Helm không ghi token vào đây: " + problem.Result.Trim());
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException("Git đang theo dõi file cấu hình của dự án mà máy không chạy được lệnh git, nên Helm không ghi token vào đây.");
        }
    }
}

/// <summary>Projects that change together: a repository with the worktrees of its branches, or a folder of such forks.</summary>
/// <param name="Folder">What the card stands for; the first of <paramref name="Members"/>.</param>
/// <param name="Members">Every folder to write, for Claude Code reads the settings of the very folder it runs in only.</param>
public sealed record ProjectGroup(string Folder, IReadOnlyList<string> Members)
{
    /// <summary>
    /// The groups for these folders: one that is in another's group is not listed on its own. A folder without a repository
    /// of its own stands for the repositories in it when it was added by hand, or when it is a folder of forks: at
    /// least half of them worktrees, of three repositories at most. Any other, such as C:\Project, is only itself.
    /// </summary>
    public static IReadOnlyList<ProjectGroup> Of(IReadOnlyList<string> folders, IReadOnlyList<string> added)
    {
        var groups = folders.Select(f => new ProjectGroup(f, MembersOf(f, added.Any(a => ProjectFolders.Same(a, f))))).ToList();
        // A worktree known on its own brings its repository, so its siblings are seen too.
        var kept = new List<ProjectGroup>();
        foreach (var group in groups.OrderByDescending(g => g.Members.Count))
            if (!kept.Any(k => k.Members.Contains(group.Folder, StringComparer.OrdinalIgnoreCase))) kept.Add(group);
        return folders.Select(f => kept.Find(k => k.Folder == f)).OfType<ProjectGroup>().ToList();
    }

    private static List<string> MembersOf(string folder, bool isAdded)
    {
        var members = new List<string> { folder };
        if (GitRepository.At(folder) is { } own)
        {
            if (!own.IsWorktree) members.AddRange(own.Worktrees());
        }
        else
        {
            var inside = Inside(folder);
            if (inside.Count > 1 && (isAdded || (inside.Count(r => r.IsWorktree) * 2 >= inside.Count && inside.Select(r => ProjectFolders.Normal(r.Common)).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 3)))
                foreach (var repo in inside)
                {
                    members.Add(ProjectFolders.Normal(repo.Root));
                    if (!repo.IsWorktree) members.AddRange(repo.Worktrees());
                }
        }
        return members.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<GitRepository> Inside(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder).Select(GitRepository.At).OfType<GitRepository>().ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
