using System.Text.Json;

namespace Helm.Tools.Deploy;

/// <summary>Deploy's settings on this PC (not synced).</summary>
public sealed class DeploySettings
{
    /// <summary>The repository folder (a clone of Helm's repository, on main).</summary>
    public string? RepoFolder { get; set; }

    /// <summary>The overlay's place (pixels, top-left), null until moved.</summary>
    public int? OverlayX { get; set; }

    public int? OverlayY { get; set; }

    public bool OverlayCollapsed { get; set; }
}

/// <summary>The log of batches and the learned step times, as JSON in the tool's own folder.</summary>
public sealed class DeployStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly object _lock = new();

    private string HistoryFile => Path.Combine(directory, "history.json");
    private string TimesFile => Path.Combine(directory, "step-times.json");

    public IReadOnlyList<HistoryEntry> History()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(HistoryFile) ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(HistoryFile)) ?? [] : [];
            }
            catch (JsonException)
            {
                return [];
            }
        }
    }

    public void Add(HistoryEntry entry)
    {
        lock (_lock)
        {
            var all = History().Prepend(entry).Take(200).ToList();
            Write(HistoryFile, JsonSerializer.Serialize(all, Json));
        }
    }

    public StepTimes Times()
    {
        lock (_lock) return StepTimes.FromJson(File.Exists(TimesFile) ? File.ReadAllText(TimesFile) : null);
    }

    public void Save(StepTimes times)
    {
        lock (_lock) Write(TimesFile, times.ToJson());
    }

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", text);
        File.Move(file + ".tmp", file, overwrite: true);
    }
}
