using System.Text.Json;

namespace Helm.Tools.Review;

/// <summary>
/// The items on this device: one folder each under &lt;root&gt;/items/&lt;id&gt;/, with item.json (the item) beside its
/// files (report.md, questions.md, pictures, pages). Not synced: saved items sync through their own records (P1.5).
/// </summary>
public sealed class ReviewDisk(string root) : IReviewItemSink
{
    public const string ItemFile = "item.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The storage folder ("Mở thư mục").</summary>
    public string Root { get; } = root;

    public string ItemsDirectory => Path.Combine(Root, "items");

    public string FolderOf(string id) => Path.Combine(ItemsDirectory, id);

    /// <summary>Every item found on disk; a folder whose item.json cannot be read is left alone (and said).</summary>
    public IReadOnlyList<ReviewItem> Load(Action<string>? problem = null)
    {
        if (!Directory.Exists(ItemsDirectory)) return [];
        var items = new List<ReviewItem>();
        foreach (var folder in Directory.EnumerateDirectories(ItemsDirectory))
        {
            var file = Path.Combine(folder, ItemFile);
            if (!File.Exists(file)) continue;
            try
            {
                if (JsonSerializer.Deserialize<ReviewItem>(File.ReadAllText(file), Json) is { } item && item.Id == Path.GetFileName(folder))
                    items.Add(item);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                problem?.Invoke($"{Path.GetFileName(folder)}: {ex.Message}");
            }
        }
        return items;
    }

    public void Save(ReviewItem item)
    {
        var folder = FolderOf(item.Id);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, ItemFile);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(item, Json));
        File.Move(temp, file, overwrite: true);
    }

    public void Delete(ReviewItem item)
    {
        var folder = FolderOf(item.Id);
        // The folder holds only what the import moved in (no links: it refuses them), so a recursive delete stays in it.
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    /// <summary>Bytes of every file of the item's folder (pages' assets included).</summary>
    public long SizeOf(string id)
    {
        var folder = FolderOf(id);
        return Directory.Exists(folder)
            ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
            : 0;
    }
}
