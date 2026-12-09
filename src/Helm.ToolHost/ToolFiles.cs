using Helm.Sdk;

namespace Helm.ToolHost;

/// <summary>A tool's own files: the package's lib/ folder (a dev build: its output folder).</summary>
internal sealed class ToolFiles(string directory) : IToolFiles
{
    public string Directory { get; } = directory;

    public string PathOf(string relative)
    {
        var path = Path.GetFullPath(Path.Combine(Directory, relative.Replace('/', Path.DirectorySeparatorChar)));
        var root = Path.GetFullPath(Directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? path
            : throw new ArgumentException($"“{relative}” is not inside the tool's files.", nameof(relative));
    }
}
