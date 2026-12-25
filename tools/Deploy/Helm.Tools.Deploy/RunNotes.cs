using System.Text.RegularExpressions;

namespace Helm.Tools.Deploy;

/// <summary>What went wrong in a run, in the words the page shows.</summary>
/// <param name="Failures">Each "Namespace.Class.Test: message", a build error, or the failed step.</param>
/// <param name="Flaky">The tests that failed, then passed when run again.</param>
public sealed partial record RunNotes(IReadOnlyList<string> Failures, IReadOnlyList<string> Flaky)
{
    private const int Shown = 4;
    private const int Longest = 180;

    /// <summary>The failed item's note: one failure on its line, more as a short list; null when there is none.</summary>
    public string? Why => Failures.Count switch
    {
        0 => null,
        1 => "Hỏng: " + Short(Failures[0]),
        var n => $"Hỏng {n} chỗ:\n" + string.Join('\n', Failures.Take(Shown).Select(f => "•\u00A0" + Short(f))) + (n > Shown ? $"\n… và {n - Shown} chỗ nữa" : ""),
    };

    /// <summary>The finished item's note about tests to mend; null when every test passed at once.</summary>
    public string? Unsteady => Flaky.Count == 0 ? null
        : "Test chập chờn, chạy lại mới qua: " + string.Join(", ", Flaky.Take(Shown).Select(Short)) + (Flaky.Count > Shown ? $" và {Flaky.Count - Shown} test nữa" : "");

    /// <summary>"Class.Test: message" from "Name.Space.Class.Test: message"; long ones are cut.</summary>
    public static string Short(string text)
    {
        text = Namespace().Replace(text, "");
        return text.Length > Longest ? text[..Longest].TrimEnd() + "…" : text;
    }

    [GeneratedRegex(@"^(?:[A-Za-z_]\w*\.)+(?=[A-Za-z_]\w*\.[A-Za-z_]\w*(?:\(|:\s|\z))", RegexOptions.CultureInvariant)]
    private static partial Regex Namespace();
}
