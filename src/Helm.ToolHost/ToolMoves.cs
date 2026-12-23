using Helm.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// A built-in tool that became a package under another id keeps what it had on this device: its files are moved once
/// into the package's places before it first starts (nothing is copied, so a large model or a browser profile with its
/// logins stays as it is). Synced data needs nothing: its collections were already named "&lt;new id&gt;.…".
/// </summary>
public static class ToolMoves
{
    /// <param name="From">Relative to Helm's data folder.</param>
    /// <param name="To">Relative to Helm's data folder.</param>
    public sealed record Move(string From, string To);

    /// <summary>Per package id: what to move, in order. A move is skipped when its source is gone or its target exists.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<Move>> ByTool = new Dictionary<string, IReadOnlyList<Move>>
    {
        // Novel Reader, built in as "novel-reader" until 2026-12 (docs/tool-packages.md P5).
        ["novel"] =
        [
            new("settings/novel-reader.json", "settings/novel.json"),
            new("settings/novel-reader/dictionaries", "settings/novel/files/dictionaries"),
            new("cache/novel-reader", "settings/novel/files/cache"),
            new("models/vieneu-v3-turbo", "settings/novel/files/models/vieneu-v3-turbo"),
        ],
    };

    /// <summary>Moves what <paramref name="toolId"/> left under its former id. Never throws: a move that fails is logged and tried at the next start.</summary>
    public static void Apply(HelmPaths paths, string toolId, ILogger logger)
    {
        if (!ByTool.TryGetValue(toolId, out var moves)) return;
        foreach (var move in moves)
        {
            var from = Path.Combine(paths.Root, move.From.Replace('/', Path.DirectorySeparatorChar));
            var to = Path.Combine(paths.Root, move.To.Replace('/', Path.DirectorySeparatorChar));
            var isFile = File.Exists(from);
            if (!isFile && !Directory.Exists(from)) continue;
            if (File.Exists(to) || Directory.Exists(to)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (isFile) File.Move(from, to);
                else Directory.Move(from, to);
                logger.LogInformation("Tool {Tool}: moved {From} to {To}", toolId, move.From, move.To);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Tool {Tool}: could not move {From} to {To}; tried again at the next start", toolId, move.From, move.To);
            }
        }
    }
}
