namespace Helm.ToolHost;

/// <summary>A package version: "1.2.3" or "1.2.3-preview.4". A preview sorts before its release.</summary>
public readonly record struct ToolVersion(Version Core, string? Preview) : IComparable<ToolVersion>
{
    public static bool TryParse(string text, out ToolVersion version)
    {
        version = default;
        var dash = text.IndexOf('-');
        var core = dash < 0 ? text : text[..dash];
        var pre = dash < 0 ? null : text[(dash + 1)..];
        if (core.Count(c => c == '.') != 2 || !Version.TryParse(core, out var v) || pre is "") return false;
        if (pre is not null && !pre.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) return false;
        version = new ToolVersion(v, pre);
        return true;
    }

    public static ToolVersion Parse(string text) => TryParse(text, out var v) ? v : throw new FormatException($"Bad version “{text}”.");

    public int CompareTo(ToolVersion other)
    {
        var c = Core.CompareTo(other.Core);
        if (c != 0) return c;
        if (Preview is null) return other.Preview is null ? 0 : 1;
        if (other.Preview is null) return -1;
        return ComparePreview(Preview, other.Preview);
    }

    private static int ComparePreview(string a, string b)
    {
        var pa = a.Split('.');
        var pb = b.Split('.');
        for (var i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            var na = int.TryParse(pa[i], out var ia);
            var nb = int.TryParse(pb[i], out var ib);
            var c = na && nb ? ia.CompareTo(ib) : string.CompareOrdinal(pa[i], pb[i]);
            if (c != 0) return c;
        }
        return pa.Length.CompareTo(pb.Length);
    }

    public override string ToString() => Preview is null ? Core.ToString(3) : $"{Core.ToString(3)}-{Preview}";
}
