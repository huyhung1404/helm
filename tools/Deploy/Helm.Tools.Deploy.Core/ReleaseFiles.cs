using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Helm.Tools.Deploy;

/// <summary>What a release commit changes in the repository's files (pure: text in, text out).</summary>
public static partial class ReleaseFiles
{
    public const string PropsFile = "Directory.Build.props";
    public const string ChangelogFile = "CHANGELOG.md";

    /// <summary>The &lt;Version&gt; in Directory.Build.props.</summary>
    public static string? HelmVersion(string props) => VersionTag().Match(props) is { Success: true } m ? m.Groups[1].Value : null;

    public static string SetHelmVersion(string props, string version) => VersionTag().Replace(props, $"<Version>{version}</Version>", 1);

    /// <summary>The bullets of "## [Unreleased]" (each bullet's text, wrapped lines joined); empty when there is none.</summary>
    public static IReadOnlyList<string> Unreleased(string changelog)
    {
        var lines = changelog.Replace("\r", "").Split('\n');
        var start = Array.FindIndex(lines, l => l.StartsWith("## [Unreleased]", StringComparison.OrdinalIgnoreCase));
        if (start < 0) return [];
        var bullets = new List<string>();
        for (var i = start + 1; i < lines.Length && !lines[i].StartsWith("## ", StringComparison.Ordinal); i++)
        {
            var line = lines[i];
            if (line.StartsWith("- ", StringComparison.Ordinal)) bullets.Add(line[2..].Trim());
            else if (line.StartsWith("  ", StringComparison.Ordinal) && bullets.Count > 0 && line.Trim().Length > 0) bullets[^1] += " " + line.Trim();
        }
        return bullets;
    }

    /// <summary>"## [Unreleased]" becomes "## [version] - date"; null when there is no such section.</summary>
    public static string? CloseUnreleased(string changelog, string version, DateOnly date)
    {
        var at = changelog.IndexOf("## [Unreleased]", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        return changelog[..at] + $"## [{version}] - {date:yyyy-MM-dd}" + changelog[(at + "## [Unreleased]".Length)..];
    }

    /// <summary>tool.json with the version, and "channel": "stable" when <paramref name="stable"/> (else no channel).</summary>
    public static string SetToolVersion(string toolJson, string version, bool stable)
    {
        var node = JsonNode.Parse(toolJson)!.AsObject();
        var copy = new JsonObject();
        foreach (var (key, value) in node)
        {
            if (key == "channel") continue;
            copy[key] = value?.DeepClone();
            if (key == "version")
            {
                copy["version"] = version;
                if (stable) copy["channel"] = "stable";
            }
        }
        var newline = toolJson.Contains("\r\n") ? "\r\n" : "\n";
        return copy.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n").Replace("\n", newline) + newline;
    }

    /// <summary>"0.1.4" → "0.1.5".</summary>
    public static string NextPatch(string version)
    {
        var v = Version.Parse(Core(version));
        return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build) + 1}";
    }

    /// <summary>"0.111.0" → "0.112.0".</summary>
    public static string NextMinor(string version)
    {
        var v = Version.Parse(Core(version));
        return $"{v.Major}.{v.Minor + 1}.0";
    }

    public static int Compare(string a, string b) => Version.Parse(Core(a)).CompareTo(Version.Parse(Core(b)));

    public static bool IsVersion(string text) => Version.TryParse(Core(text), out var v) && v.Build >= 0;

    private static string Core(string version) => version.TrimStart('v').Split('-', '+')[0];

    [GeneratedRegex("<Version>([^<]*)</Version>")]
    private static partial Regex VersionTag();
}
