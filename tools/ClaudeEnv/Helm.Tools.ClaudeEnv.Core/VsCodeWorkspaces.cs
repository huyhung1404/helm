using System.Text.Json;

namespace Helm.Tools.ClaudeEnv;

/// <summary>What a VS Code window has open: a folder or a .code-workspace file, and the folders in it.</summary>
public sealed record VsCodeWorkspace(string Path, IReadOnlyList<string> Folders)
{
    public bool IsFile => Path.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the window's title calls it ("Helm", "GameStudio (Workspace)").</summary>
    public string Title => IsFile ? System.IO.Path.GetFileNameWithoutExtension(Path) + " (Workspace)" : System.IO.Path.GetFileName(Path);

    public bool Holds(string project) => Folders.Any(f => ProjectFolders.Same(f, project));
}

/// <summary>The workspaces VS Code has opened on this PC, from its workspaceStorage folder; and which one a window title names.</summary>
public static class VsCodeWorkspaces
{
    private static readonly JsonDocumentOptions Loose = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <param name="userFolder">%APPDATA%\Code\User</param>
    public static IReadOnlyList<VsCodeWorkspace> Read(string userFolder)
    {
        var storage = System.IO.Path.Combine(userFolder, "workspaceStorage");
        if (!Directory.Exists(storage)) return [];
        var found = new Dictionary<string, VsCodeWorkspace>(StringComparer.OrdinalIgnoreCase);
        // The one used last first: it wins when two have the same name.
        foreach (var dir in new DirectoryInfo(storage).EnumerateDirectories().OrderByDescending(d => d.LastWriteTimeUtc))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(dir.FullName, "workspace.json")));
                var uri = doc.RootElement.TryGetProperty("folder", out var f) ? f.GetString() : doc.RootElement.TryGetProperty("workspace", out var w) ? w.GetString() : null;
                if (LocalPath(uri) is { } path && !found.ContainsKey(path) && Open(path) is { } workspace) found[path] = workspace;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
            {
                // Not a workspace (or half written): the others still count.
            }
        }
        return [.. found.Values];
    }

    /// <summary>"file:///c%3A/Project/Helm" → "C:\Project\Helm"; null for a remote one.</summary>
    public static string? LocalPath(string? uri) =>
        uri is not null && uri.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)
            ? ProjectFolders.Normal(Uri.UnescapeDataString(uri["file:///".Length..])) : null;

    private static VsCodeWorkspace? Open(string path)
    {
        if (Directory.Exists(path)) return new(path, [path]);
        if (!File.Exists(path) || !path.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(path), Loose);
        var root = System.IO.Path.GetDirectoryName(path)!;
        var folders = doc.RootElement.TryGetProperty("folders", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
                .Select(f => f.TryGetProperty("path", out var p) ? p.GetString() : f.TryGetProperty("uri", out var u) ? LocalPath(u.GetString()) : null)
                .OfType<string>().Select(p => ProjectFolders.Normal(System.IO.Path.GetFullPath(p, root))).ToList()
            : [];
        return new(path, folders);
    }

    /// <summary>
    /// The workspace a window title names ("● a.cs - Helm - Visual Studio Code"): the longest name that is the part before
    /// the app's name; a name may itself hold " - ".
    /// </summary>
    public static VsCodeWorkspace? Named(string windowTitle, IReadOnlyList<VsCodeWorkspace> known)
    {
        var app = windowTitle.LastIndexOf(" - ", StringComparison.Ordinal);
        if (app <= 0) return null;
        var head = windowTitle[..app].TrimStart('●', ' ');
        return known.Where(w => head.Equals(w.Title, StringComparison.OrdinalIgnoreCase) || head.EndsWith(" - " + w.Title, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(w => w.Title.Length).FirstOrDefault();
    }
}
