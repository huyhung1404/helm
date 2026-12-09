namespace Helm.ToolHost;

/// <summary>
/// The files a tool's web page may load (SDK 1.3 <c>IToolWebView</c>), the same on every platform: the page's folder
/// at a private origin, and nothing that leaves it, by path or by link.
/// </summary>
public static class ToolWebFiles
{
    /// <summary>The private address the page's folder is served at.</summary>
    public const string Origin = "https://tool-page.helm/";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".htm"] = "text/html; charset=utf-8", [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8", [".mjs"] = "text/javascript; charset=utf-8", [".json"] = "application/json",
        [".svg"] = "image/svg+xml", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif", [".webp"] = "image/webp", [".ico"] = "image/x-icon", [".woff"] = "font/woff",
        [".woff2"] = "font/woff2", [".ttf"] = "font/ttf", [".txt"] = "text/plain; charset=utf-8", [".md"] = "text/plain; charset=utf-8",
        [".mp4"] = "video/mp4", [".webm"] = "video/webm",
    };

    /// <summary>The Content-Type for a file, by its extension.</summary>
    public static string ContentType(string file) => Types.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream");

    /// <summary>The address of a page of the folder ("report/plan.html" → https://tool-page.helm/report/plan.html).</summary>
    public static string UrlOf(string file) => Origin + string.Join('/', file.Replace('\\', '/').Split('/').Select(Uri.EscapeDataString));

    /// <summary>The file an address of the page's origin names, or null when it is not a plain file inside the folder.</summary>
    public static string? FileFor(string folder, string uri)
    {
        if (!uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return null;
        var path = Uri.UnescapeDataString(uri[Origin.Length..].Split('?', '#')[0]);
        if (path.Length == 0 || path.Contains('\0')) return null;
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;
        // No link anywhere between the folder and the file: Helm runs elevated, a junction could reach anything.
        for (var at = full; at.Length >= root.Length; at = Path.GetDirectoryName(at)!)
            if (new FileInfo(at).Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        return full;
    }

}
