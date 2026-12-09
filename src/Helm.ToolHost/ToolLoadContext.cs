using System.Reflection;
using System.Runtime.Loader;

namespace Helm.ToolHost;

/// <summary>
/// One tool's own load context: an assembly Helm already has (the SDK set: Helm.Sdk, Helm.Ui, Avalonia…) resolves to
/// Helm's copy, so the tool and Helm share their types; anything else comes from the tool's folder. Files are read
/// into memory, never locked (a dev build can overwrite them). Collectible for dev mode, which loads a tool again.
/// </summary>
public sealed class ToolLoadContext(string name, string directory, bool collectible = false) : AssemblyLoadContext(name, collectible)
{
    /// <summary>The folder the tool's files are in (a package's lib/, or a dev build's output).</summary>
    public string Directory => directory;

    public Assembly LoadTool(string path) => LoadFromStream(new MemoryStream(File.ReadAllBytes(path)), PdbOf(path));

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Helm's copy when it has one (also a framework assembly not loaded yet).
        try
        {
            return Default.LoadFromAssemblyName(assemblyName);
        }
        catch (FileNotFoundException)
        {
        }
        var own = Path.Combine(directory, assemblyName.Name + ".dll");
        return File.Exists(own) ? LoadTool(own) : null;
    }

    private static MemoryStream? PdbOf(string dll)
    {
        var pdb = Path.ChangeExtension(dll, ".pdb");
        return File.Exists(pdb) ? new MemoryStream(File.ReadAllBytes(pdb)) : null;
    }
}
