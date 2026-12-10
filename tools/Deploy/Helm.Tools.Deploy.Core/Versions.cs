namespace Helm.Tools.Deploy;

/// <summary>A release of Helm on GitHub.</summary>
public sealed record HelmRelease(string Version, DateTimeOffset Date, bool Latest, string Summary);

/// <summary>A tool's versions in the tools index.</summary>
/// <param name="Stable">The stable channel's version (phones, PCs on stable); null when none.</param>
/// <param name="Preview">The preview channel's version when newer than stable; null otherwise.</param>
/// <param name="Unreleased">Commits in its folder since its last tag (0: nothing new).</param>
public sealed record ToolVersions(string Id, string Name, string Color, string? Stable, string? Preview, IReadOnlyList<string> Older, int Unreleased, string? NextVersion);

/// <summary>A line of the deploy log.</summary>
public sealed record HistoryEntry(DateTimeOffset At, string Title, bool Ok, string Detail, TimeSpan Took);

/// <summary>A check before a batch starts (English name, Vietnamese detail).</summary>
public sealed record PreCheck(string Name, bool Ok, string Detail, bool Blocking = true);

/// <summary>Something that can go into the next batch.</summary>
/// <param name="From">The version out now; null for a first release.</param>
/// <param name="Changes">One line per change since <paramref name="From"/> (CHANGELOG or commits).</param>
public sealed record Candidate(string Key, string Title, ItemKind Kind, string? From, string To, IReadOnlyList<string> Changes, bool Stable = false);
