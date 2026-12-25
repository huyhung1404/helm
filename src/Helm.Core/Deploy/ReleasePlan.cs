using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Helm.Core.Deploy;

public enum ReleaseItemKind
{
    /// <summary>Helm itself: the tag v&lt;x.y.z&gt; runs release.yml, which waits for approval at its start.</summary>
    Helm,

    /// <summary>A tool version: the tag tool/&lt;id&gt;/v&lt;x.y.z&gt; runs tool-release.yml, which waits after its build.</summary>
    ToolPublish,

    /// <summary>A tool's preview version made stable: tool-promote.yml started by hand on main.</summary>
    ToolPromote,
}

/// <summary>
/// One line of a batch: exactly what may be approved for it. Helm approves only a run of <see cref="Workflow"/> at
/// <see cref="CommitSha"/> (for a tag, pushed as <see cref="Tag"/>), whose workflow file is <see cref="WorkflowText"/>.
/// </summary>
/// <param name="Key">Unique in the batch: "helm", "flow" (a tool's id), "flow:stable".</param>
/// <param name="Title">What Hùng reads: "Helm v0.111.0", "Flow 0.2.0 · preview".</param>
/// <param name="Workflow">"release.yml", "tool-release.yml" or "tool-promote.yml".</param>
/// <param name="Tag">The tag the run builds; null for a promotion (it runs on main).</param>
/// <param name="CommitSha">The full commit the run must be on.</param>
/// <param name="WorkflowText">The workflow file at that commit, as the caller read it from git; Helm shows what changed since its last approval.</param>
/// <param name="Inputs">For a promotion: its inputs (id, version).</param>
/// <param name="RerunOf">A run of an earlier batch to go on with (its failed jobs run again), instead of a new run.</param>
public sealed record ReleaseItem(string Key, ReleaseItemKind Kind, string Title, string Workflow, string? Tag, string CommitSha,
    string WorkflowText, IReadOnlyDictionary<string, string>? Inputs = null, long? RerunOf = null)
{
    public const string HelmWorkflow = "release.yml";
    public const string ToolWorkflow = "tool-release.yml";
    public const string PromoteWorkflow = "tool-promote.yml";

    public string WorkflowPath => ".github/workflows/" + Workflow;

    /// <summary>What the kind requires; null when the item is well formed.</summary>
    public string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Key) || string.IsNullOrWhiteSpace(Title)) return "Thiếu tên.";
        if (CommitSha.Length != 40 || !CommitSha.All(Uri.IsHexDigit)) return $"{Title}: commit không hợp lệ.";
        return Kind switch
        {
            ReleaseItemKind.Helm when Workflow != HelmWorkflow || Tag is null || !Tag.StartsWith('v') => $"{Title}: cần tag v… và {HelmWorkflow}.",
            ReleaseItemKind.ToolPublish when Workflow != ToolWorkflow || Tag is null || !Tag.StartsWith("tool/", StringComparison.Ordinal) => $"{Title}: cần tag tool/… và {ToolWorkflow}.",
            ReleaseItemKind.ToolPromote when Workflow != PromoteWorkflow || Tag is not null || Inputs is null => $"{Title}: cần {PromoteWorkflow} và id, version.",
            _ => null,
        };
    }

    /// <summary>SHA-256 of the workflow text (line ends ignored).</summary>
    public string WorkflowHash => WorkflowHashes.Of(WorkflowText);
}

/// <summary>A batch ("lô"): approved with one drawn pattern.</summary>
/// <param name="Repository">"owner/name".</param>
public sealed record ReleasePlan(string Repository, IReadOnlyList<ReleaseItem> Items)
{
    public string? Problem()
    {
        if (Items.Count == 0) return "Lô trống.";
        if (Items.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != Items.Count) return "Hai mục trùng nhau trong lô.";
        return Items.Select(i => i.Problem()).FirstOrDefault(p => p is not null);
    }
}

public static class WorkflowHashes
{
    public static string Of(string text) => Of(Encoding.UTF8.GetBytes(text));

    public static string Of(byte[] bytes)
    {
        // Git may hand the file over with CRLF on Windows and LF from raw.githubusercontent.com: compare without CR.
        var lf = bytes.Where(b => b != (byte)'\r').ToArray();
        return Convert.ToHexString(SHA256.HashData(lf)).ToLowerInvariant();
    }
}

/// <summary>
/// The workflow files as Helm last approved them (path → text), so the next batch can show what changed before Hùng
/// draws. Local, not synced.
/// </summary>
public sealed class WorkflowApprovals(string file)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _lock = new();

    /// <summary>The text last approved for the workflow; null when Helm never approved it.</summary>
    public string? Last(string workflowPath)
    {
        lock (_lock) return Load().GetValueOrDefault(workflowPath);
    }

    public void Record(string workflowPath, string text)
    {
        lock (_lock)
        {
            var all = Load();
            all[workflowPath] = text.Replace("\r", "");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(all, Json));
            File.Move(file + ".tmp", file, overwrite: true);
        }
    }

    private Dictionary<string, string> Load()
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [] : [];
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return [];
        }
    }
}

/// <summary>How a workflow differs from its last approval, line by line (for the prompt).</summary>
public static class WorkflowDiff
{
    /// <summary>Lines prefixed "+ ", "- " or "  " (a plain LCS diff; workflow files are small).</summary>
    public static IReadOnlyList<string> Lines(string? before, string after)
    {
        var a = (before ?? "").Replace("\r", "").Split('\n');
        var b = after.Replace("\r", "").Split('\n');
        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
            for (var j = b.Length - 1; j >= 0; j--)
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var result = new List<string>();
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y]) { result.Add("  " + a[x]); x++; y++; }
            else if (lcs[x + 1, y] >= lcs[x, y + 1]) result.Add("- " + a[x++]);
            else result.Add("+ " + b[y++]);
        }
        while (x < a.Length) result.Add("- " + a[x++]);
        while (y < b.Length) result.Add("+ " + b[y++]);
        return result;
    }

    /// <summary>Only the changed lines with <paramref name="context"/> lines around them; "…" between parts.</summary>
    public static IReadOnlyList<string> Changes(string? before, string after, int context = 2)
    {
        var all = Lines(before, after);
        var keep = new bool[all.Count];
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].StartsWith("  ", StringComparison.Ordinal)) continue;
            for (var k = Math.Max(0, i - context); k <= Math.Min(all.Count - 1, i + context); k++) keep[k] = true;
        }
        var result = new List<string>();
        for (var i = 0; i < all.Count; i++)
        {
            if (keep[i]) result.Add(all[i]);
            else if (result.Count > 0 && result[^1] != "…") result.Add("…");
        }
        if (result.Count > 0 && result[^1] == "…") result.RemoveAt(result.Count - 1);
        return result;
    }
}
