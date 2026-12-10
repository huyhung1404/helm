using System.Text;

namespace Helm.Core.Deploy;

/// <summary>
/// A pattern drawn on the 3×3 grid (dots 0–8, row by row), like a phone's lock screen. It is the key that opens the
/// release token (<see cref="ReleaseTokenStore"/>), so the rules here are about guessing: at least
/// <see cref="MinimumDots"/> dots, each once, and not one of the shapes people try first.
/// </summary>
public static class UnlockPattern
{
    public const int MinimumDots = 6;

    /// <summary>
    /// The dots a stroke really touches: going from one dot to another straight over an unused dot between them
    /// takes that dot too (as on Android), so "0 → 2" is "0, 1, 2" when 1 is still free.
    /// </summary>
    public static IReadOnlyList<int> Normalize(IEnumerable<int> dots)
    {
        var result = new List<int>();
        foreach (var dot in dots)
        {
            if (dot is < 0 or > 8) throw new ArgumentOutOfRangeException(nameof(dots), dot, "A dot is 0 to 8.");
            if (result.Contains(dot)) continue;
            if (result.Count > 0 && Between(result[^1], dot) is { } middle && !result.Contains(middle)) result.Add(middle);
            result.Add(dot);
        }
        return result;
    }

    /// <summary>The dot exactly halfway between two dots (a straight line over it), or null.</summary>
    public static int? Between(int a, int b)
    {
        int ar = a / 3, ac = a % 3, br = b / 3, bc = b % 3;
        if ((ar + br) % 2 != 0 || (ac + bc) % 2 != 0) return null;
        return (ar + br) / 2 * 3 + (ac + bc) / 2;
    }

    /// <summary>Why the pattern cannot be the key (Vietnamese, shown under the grid); null when it can.</summary>
    public static string? Weakness(IReadOnlyList<int> dots)
    {
        if (dots.Count < MinimumDots) return $"Nối ít nhất {MinimumDots} chấm.";
        if (dots.Distinct().Count() != dots.Count) return "Mỗi chấm chỉ nối một lần.";
        if (Weak.Contains(Text(dots))) return "Hình này dễ đoán quá, vẽ hình khác.";
        return null;
    }

    /// <summary>The bytes the key is made from ("helm-pattern-v1:" and the dots).</summary>
    public static byte[] Secret(IReadOnlyList<int> dots) => Encoding.ASCII.GetBytes("helm-pattern-v1:" + Text(dots));

    private static string Text(IEnumerable<int> dots) => string.Concat(dots.Select(d => (char)('0' + d)));

    /// <summary>
    /// Shapes tried first: every rotation and mirror of the letters, the border, the "S" and the zigzags, read in both
    /// directions. Shapes shorter than <see cref="MinimumDots"/> are refused anyway.
    /// </summary>
    private static readonly Lazy<HashSet<string>> WeakShapes = new(BuildWeak);

    private static HashSet<string> Weak => WeakShapes.Value;

    private static HashSet<string> BuildWeak()
    {
        string[] bases =
        [
            "01258763", // the border, 8 dots
            "012543678", // S through the rows
            "012345678", // the rows, same direction
            "036147258", // the columns, same direction
            "036741852", // S through the columns
            "0124678", // Z
            "0367852", // U
            "2103678", // C
            "6301258", // Π
            "6304852", // N
            "0367854", // L with a tail
            "036785", // L, long arm
        ];
        var weak = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in bases)
        {
            var dots = b.Select(c => c - '0').ToArray();
            foreach (var t in Symmetries)
            {
                var mapped = dots.Select(d => t[d]).ToArray();
                weak.Add(Text(mapped));
                weak.Add(Text(Enumerable.Reverse(mapped)));
            }
        }
        return weak;
    }

    /// <summary>The 8 symmetries of the square: dot → dot.</summary>
    private static readonly int[][] Symmetries =
    [
        [0, 1, 2, 3, 4, 5, 6, 7, 8], // same
        [6, 3, 0, 7, 4, 1, 8, 5, 2], // turn right
        [8, 7, 6, 5, 4, 3, 2, 1, 0], // half turn
        [2, 5, 8, 1, 4, 7, 0, 3, 6], // turn left
        [2, 1, 0, 5, 4, 3, 8, 7, 6], // mirror left-right
        [6, 7, 8, 3, 4, 5, 0, 1, 2], // mirror top-bottom
        [0, 3, 6, 1, 4, 7, 2, 5, 8], // mirror main diagonal
        [8, 5, 2, 7, 4, 1, 6, 3, 0], // mirror other diagonal
    ];
}
