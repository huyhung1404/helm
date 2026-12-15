using System.Text.Json;
using System.Text.RegularExpressions;

namespace Helm.Tools.Spaces;

/// <summary>
/// How a window is opened again on this PC: VS Code from the folder or workspace file it had open (VS Code's own list of
/// recent windows), Unity from the project in its command line (or Unity Hub's list of projects), Explorer from its path.
/// </summary>
internal static partial class Relaunch
{
    public static LaunchCommand? For(WindowRule rule, WindowInfo? window)
    {
        var exe = window is null ? "" : Native.ExePathOf(window.ProcessId);
        switch (rule.Kind)
        {
            case AppKind.Browser:
                return exe.Length > 0 ? new LaunchCommand(exe, "") : null;
            case AppKind.Explorer:
                return Directory.Exists(rule.Match) ? new LaunchCommand("explorer.exe", Quote(rule.Match)) : null;
            case AppKind.VsCode:
            {
                if (exe.Length == 0) exe = InstalledVsCode() ?? "";
                return exe.Length > 0 && VsCodePath(Path.GetFileNameWithoutExtension(exe), rule.Match) is { } path
                    ? new LaunchCommand(exe, Quote(path)) : null;
            }
            case AppKind.Unity:
            {
                var project = (window is null ? null : ProjectFromCommandLine(CommandLineOf(window.ProcessId))) ?? UnityHubProject(rule.Match);
                if (exe.Length == 0 && project is not null) exe = UnityEditorFor(project) ?? "";
                return exe.Length > 0 && project is not null ? new LaunchCommand(exe, "-projectPath " + Quote(project)) : null;
            }
            default:
                return null;
        }
    }

    /// <summary>VS Code where its installers put it (per user, then for everyone).</summary>
    private static string? InstalledVsCode() =>
        new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe"),
        }.FirstOrDefault(File.Exists);

    /// <summary>The Unity editor a project was last opened with (ProjectSettings/ProjectVersion.txt), where Unity Hub installs it.</summary>
    private static string? UnityEditorFor(string project)
    {
        try
        {
            var file = Path.Combine(project, "ProjectSettings", "ProjectVersion.txt");
            if (!File.Exists(file)) return null;
            var version = File.ReadLines(file).Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("m_EditorVersion:", StringComparison.Ordinal))?["m_EditorVersion:".Length..].Trim();
            if (string.IsNullOrEmpty(version)) return null;
            var editor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor", version, "Editor", "Unity.exe");
            return File.Exists(editor) ? editor : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The folders a VS Code window works in: its folder, or the folders a .code-workspace lists.</summary>
    public static IReadOnlyList<string> FoldersOf(LaunchCommand command)
    {
        var path = command.Arguments.Trim().Trim('"');
        if (!path.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase)) return path.Length > 0 ? [path] : [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var baseDir = Path.GetDirectoryName(path)!;
            return doc.RootElement.TryGetProperty("folders", out var folders) && folders.ValueKind == JsonValueKind.Array
                ? folders.EnumerateArray()
                    .Select(f => f.TryGetProperty("path", out var p) ? p.GetString() : null)
                    .OfType<string>()
                    .Select(p => Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(baseDir, p)))
                    .ToList()
                : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>Edge's exe (where Windows registers it), for a browser window saved on another PC.</summary>
    public static string? DefaultBrowser()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe");
        if (key?.GetValue(null) is string path && File.Exists(path)) return path;
        var guess = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe");
        return File.Exists(guess) ? guess : null;
    }

    private static string Quote(string path) => "\"" + path + "\"";

    /// <summary>
    /// The folder or .code-workspace a VS Code title names ("Helm", "QDC_Android (Workspace)"), from the URIs in VS Code's
    /// storage.json (open and recent windows).
    /// </summary>
    public static string? VsCodePath(string product, string titleKey)
    {
        var app = product.Equals("Cursor", StringComparison.OrdinalIgnoreCase) ? "Cursor"
            : product.Contains("Insiders", StringComparison.OrdinalIgnoreCase) ? "Code - Insiders" : "Code";
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), app, "User", "globalStorage", "storage.json");
        if (!File.Exists(file)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return MatchUri(Uris(doc.RootElement), titleKey);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The local path among <paramref name="uris"/> that the title key names, preferring one that exists.</summary>
    public static string? MatchUri(IEnumerable<string> uris, string titleKey)
    {
        const string workspace = " (Workspace)";
        var isWorkspace = titleKey.EndsWith(workspace, StringComparison.Ordinal);
        var name = isWorkspace ? titleKey[..^workspace.Length] : titleKey;
        var paths = uris.Where(u => u.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            // VS Code writes the drive's colon as %3A ("file:///c%3A/Project"): decode it first, or the drive is lost.
            .Select(u => Uri.TryCreate(Uri.UnescapeDataString(u), UriKind.Absolute, out var uri) ? uri.LocalPath.TrimEnd('\\', '/') : null)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(p => isWorkspace
                ? p.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileNameWithoutExtension(p), name, StringComparison.OrdinalIgnoreCase)
                : !p.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return paths.FirstOrDefault(p => File.Exists(p) || Directory.Exists(p)) ?? paths.FirstOrDefault();
    }

    private static IEnumerable<string> Uris(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String:
                yield return e.GetString()!;
                break;
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    yield return p.Name; // some lists are keyed by URI
                    foreach (var u in Uris(p.Value)) yield return u;
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                    foreach (var u in Uris(item)) yield return u;
                break;
        }
    }

    /// <summary>"-projectPath C:\Project\X" (quoted or not) from a Unity command line.</summary>
    public static string? ProjectFromCommandLine(string? commandLine)
    {
        if (commandLine is null) return null;
        var m = ProjectArg().Match(commandLine);
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }

    [GeneratedRegex("""-projectpath\s+(?:"([^"]+)"|(\S+))""", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectArg();

    /// <summary>A process's command line (WMI; null when Windows does not tell).</summary>
    private static string? CommandLineOf(int pid)
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!;
            dynamic service = locator.ConnectServer(".", "root\\cimv2");
            foreach (dynamic p in service.ExecQuery($"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {pid}"))
                return (string?)p.CommandLine;
        }
        catch
        {
            // No WMI (a locked-down PC): Unity Hub's list instead.
        }
        return null;
    }

    /// <summary>A Unity project by its folder name, from Unity Hub's list of projects.</summary>
    private static string? UnityHubProject(string name)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UnityHub", "projects-v1.json");
        if (!File.Exists(file)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return Uris(doc.RootElement).Where(s => s.Contains('\\') || s.Contains('/'))
                .FirstOrDefault(s => string.Equals(Path.GetFileName(s.TrimEnd('\\', '/')), name, StringComparison.OrdinalIgnoreCase) && Directory.Exists(s));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
