using System.Text.Json;
using System.Text.Json.Serialization;

namespace Helm.ToolHost.Updates;

/// <summary>One released package of a tool, as the index lists it.</summary>
/// <param name="Sha256">The zip's hash ("sha256:hex"), checked before it is installed.</param>
public sealed record ToolIndexEntry(string Version, string Url, string Sha256, string Sdk, string? Commit = null, DateTimeOffset? BuiltAt = null);

/// <summary>
/// The tools CI released (docs/tool-packages.md §2): for each tool and platform, the newest version on each channel.
/// Kept as tool-index.json on the branch "tool-packages", with tool-index.json.sig, signed with the release key. Helm
/// trusts it only when the signature checks out, and never takes an index older than one it saw.
/// </summary>
public sealed class ToolIndex
{
    public const string Preview = "preview";
    public const string Stable = "stable";

    public int Schema { get; init; } = 1;

    /// <summary>When CI wrote it; an index older than the last one seen is refused (a replayed old index).</summary>
    public DateTimeOffset Updated { get; init; }

    /// <summary>Tool id → platform → channel → entry.</summary>
    public Dictionary<string, Dictionary<string, Dictionary<string, ToolIndexEntry>>> Tools { get; init; } = new(StringComparer.Ordinal);

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <exception cref="ToolPackageException">Not an index this Helm reads.</exception>
    public static ToolIndex Parse(byte[] json)
    {
        ToolIndex? index;
        try
        {
            index = JsonSerializer.Deserialize<ToolIndex>(json, Json);
        }
        catch (JsonException ex)
        {
            throw new ToolPackageException($"The tool index does not read: {ex.Message}");
        }
        if (index is null || index.Schema != 1) throw new ToolPackageException("The tool index has an unknown format.");
        return index;
    }

    /// <summary>Reads an index after checking its signature against <paramref name="trustedKeys"/>.</summary>
    /// <exception cref="ToolPackageException">The signature does not check out, or the index does not read.</exception>
    public static ToolIndex Verify(byte[] json, string signature, IReadOnlyList<string> trustedKeys)
    {
        if (!ToolSignature.Verify(json, signature.Trim(), trustedKeys)) throw new ToolPackageException("The tool index is not signed by a trusted key.");
        return Parse(json);
    }

    /// <summary>
    /// The index as signed: always LF line ends, whatever machine writes it (.NET 8 indents with the OS's line end, and
    /// a CRLF index signed on Windows stopped matching once git stored it as LF). CR and LF inside JSON strings are
    /// escaped, so every raw CR LF here is a line end.
    /// </summary>
    public byte[] ToUtf8()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        if (bytes.AsSpan().IndexOf((byte)'\r') < 0) return bytes;
        var lf = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
            if (!(bytes[i] == (byte)'\r' && i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')) lf.Add(bytes[i]);
        return lf.ToArray();
    }

    /// <summary>The entry of a tool on a platform and channel; null when there is none.</summary>
    public ToolIndexEntry? Find(string id, string platform, string channel) =>
        Tools.TryGetValue(id, out var platforms) && platforms.TryGetValue(platform, out var channels) && channels.TryGetValue(channel, out var entry)
            ? entry
            : null;

    /// <summary>
    /// What a device on <paramref name="channel"/> should have: stable gets the stable entry; preview gets the newer of
    /// the preview and stable entries.
    /// </summary>
    public ToolIndexEntry? For(string id, string platform, string channel)
    {
        var stable = Find(id, platform, Stable);
        if (channel != Preview) return stable;
        var preview = Find(id, platform, Preview);
        if (preview is null) return stable;
        if (stable is null) return preview;
        return ToolVersion.Parse(preview.Version).CompareTo(ToolVersion.Parse(stable.Version)) >= 0 ? preview : stable;
    }

    /// <summary>A copy with <paramref name="entry"/> as the tool's <paramref name="channel"/> entry on <paramref name="platform"/>.</summary>
    public ToolIndex With(string id, string platform, string channel, ToolIndexEntry entry, DateTimeOffset now)
    {
        var copy = Copy(now);
        if (!copy.Tools.TryGetValue(id, out var platforms)) copy.Tools[id] = platforms = new(StringComparer.Ordinal);
        if (!platforms.TryGetValue(platform, out var channels)) platforms[platform] = channels = new(StringComparer.Ordinal);
        channels[channel] = entry;
        return copy;
    }

    /// <summary>A copy where every platform's preview entry of the tool at <paramref name="version"/> is also stable.</summary>
    /// <exception cref="ToolPackageException">No preview entry of that version.</exception>
    public ToolIndex Promote(string id, string version, DateTimeOffset now)
    {
        var copy = Copy(now);
        var promoted = 0;
        if (copy.Tools.TryGetValue(id, out var platforms))
        {
            foreach (var channels in platforms.Values)
            {
                if (channels.TryGetValue(Preview, out var entry) && entry.Version == version)
                {
                    channels[Stable] = entry;
                    promoted++;
                }
            }
        }
        if (promoted == 0) throw new ToolPackageException($"{id} {version} is not the preview version of any platform.");
        return copy;
    }

    /// <summary>A copy without the tool: no device installs it any more (those that have it keep it until removed there).</summary>
    public ToolIndex Without(string id, DateTimeOffset now)
    {
        var copy = Copy(now);
        copy.Tools.Remove(id);
        return copy;
    }

    private ToolIndex Copy(DateTimeOffset now) => new()
    {
        Schema = Schema,
        Updated = now,
        Tools = Tools.ToDictionary(
            t => t.Key,
            t => t.Value.ToDictionary(p => p.Key, p => new Dictionary<string, ToolIndexEntry>(p.Value, StringComparer.Ordinal), StringComparer.Ordinal),
            StringComparer.Ordinal),
    };
}
