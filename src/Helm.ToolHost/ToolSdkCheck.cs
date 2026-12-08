using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Helm.ToolHost;

/// <summary>
/// What a package may contain and reference (docs/tool-packages.md §3): its own assemblies, the SDK set Helm carries,
/// and .NET. A tool that references Helm's insides (Helm.Core, a module) would break with any Helm release.
/// </summary>
public static class ToolSdkCheck
{
    /// <summary>Assemblies Helm carries (the SDK set and Helm's own): never copied into a package.</summary>
    private static readonly string[] HostPrefixes =
    [
        "Avalonia", "Helm.Sdk", "Helm.Ui", "Helm.Core", "Helm.Shell", "Helm.ToolHost", "CommunityToolkit.", "FluentIcons.",
        "Microsoft.", "SkiaSharp", "HarfBuzzSharp", "MicroCom.", "System.", "Tmds.", "Konscious.", "SQLitePCLRaw.",
        "Mono.", "Java.", "Xamarin.", "_Microsoft.", "netstandard", "mscorlib", "WindowsBase",
    ];

    /// <summary>Helm's assemblies a tool may reference: the SDK and the shared controls.</summary>
    private static readonly string[] AllowedHelm = ["Helm.Sdk", "Helm.Ui"];

    /// <summary>A file Helm carries itself, so a package leaves it out.</summary>
    public static bool IsHostAssembly(string fileName) => HostPrefixes.Any(h => fileName.StartsWith(h, StringComparison.OrdinalIgnoreCase));

    /// <summary>The package's own assemblies in a build folder.</summary>
    public static IReadOnlyList<string> OwnAssemblies(string directory) =>
        Directory.GetFiles(directory, "*.dll").Where(f => !IsHostAssembly(Path.GetFileName(f))).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// The problems of a build folder: references to Helm's insides; empty when it is fine. The package's own
    /// assemblies may use each other, whatever their names (Helm.Tools.Flow uses Helm.Tools.Flow.Core).
    /// </summary>
    public static IReadOnlyList<string> Problems(string directory)
    {
        var problems = new List<string>();
        var own = OwnAssemblies(directory);
        var ownNames = own.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in own)
        {
            foreach (var reference in References(file))
            {
                if (reference.StartsWith("Helm.", StringComparison.Ordinal) && !AllowedHelm.Contains(reference, StringComparer.Ordinal)
                    && !ownNames.Contains(reference))
                    problems.Add($"{Path.GetFileName(file)} uses {reference}: a tool may use only Helm.Sdk and Helm.Ui of Helm's assemblies.");
            }
        }
        return problems;
    }

    private static IEnumerable<string> References(string file)
    {
        using var stream = File.OpenRead(file);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata) yield break;
        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.AssemblyReferences)
            yield return reader.GetString(reader.GetAssemblyReference(handle).Name);
    }
}
