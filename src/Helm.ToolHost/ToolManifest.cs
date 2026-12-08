using System.Text.Json;
using System.Text.Json.Serialization;
using Helm.Sdk;

namespace Helm.ToolHost;

/// <summary>manifest.json of a tool package: what it is, what it needs, and the SHA-256 of every file it carries.</summary>
public sealed record ToolManifest
{
    public required string Id { get; init; }
    public required string Version { get; init; }

    /// <summary>The lowest Helm.Sdk version the tool needs ("1.0").</summary>
    public required string Sdk { get; init; }

    /// <summary>"windows" or "android".</summary>
    public required string Platform { get; init; }

    /// <summary>The entry assembly's path inside the package ("lib/Helm.Tools.Flow.Windows.dll").</summary>
    public required string Entry { get; init; }

    public string Channel { get; init; } = "stable";
    public string? Commit { get; init; }
    public DateTimeOffset? BuiltAt { get; init; }

    /// <summary>Path inside the package (forward slashes) → "sha256:&lt;lowercase hex&gt;".</summary>
    public required Dictionary<string, string> Files { get; init; }

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static ToolManifest Parse(byte[] utf8)
    {
        var manifest = JsonSerializer.Deserialize<ToolManifest>(utf8, Json) ?? throw new ToolPackageException("The manifest is empty.");
        manifest.Validate();
        return manifest;
    }

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public Version SdkVersion => System.Version.TryParse(Sdk, out var v) ? v : throw new ToolPackageException($"Bad sdk version “{Sdk}”.");

    private void Validate()
    {
        if (!ToolInfo.IsValidId(Id)) throw new ToolPackageException($"Bad tool id “{Id}”.");
        if (!ToolVersion.TryParse(Version, out _)) throw new ToolPackageException($"Bad version “{Version}”.");
        _ = SdkVersion;
        if (Platform is not ("windows" or "android")) throw new ToolPackageException($"Unknown platform “{Platform}”.");
        if (Files.Count == 0) throw new ToolPackageException("The package lists no files.");
        foreach (var (path, hash) in Files)
        {
            if (!IsSafePath(path)) throw new ToolPackageException($"Bad file path “{path}”.");
            if (!hash.StartsWith("sha256:", StringComparison.Ordinal) || hash.Length != 7 + 64) throw new ToolPackageException($"Bad hash for “{path}”.");
        }
        if (!Files.ContainsKey(Entry)) throw new ToolPackageException($"The entry “{Entry}” is not in the package.");
    }

    /// <summary>"lib/x.dll": relative, forward slashes, no "..", only under lib/.</summary>
    internal static bool IsSafePath(string path) =>
        path.StartsWith("lib/", StringComparison.Ordinal) && path.Length > 4
        && !path.Contains('\\') && !path.Contains(':')
        && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..");
}

public sealed class ToolPackageException(string message, Exception? inner = null) : Exception(message, inner);
