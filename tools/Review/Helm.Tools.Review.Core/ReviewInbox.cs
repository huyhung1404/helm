using System.Text;

namespace Helm.Tools.Review;

/// <summary>
/// Whether Helm may read or move a file a report names. Helm on a PC usually runs elevated: a path an agent wrote must
/// not let it read what the user could not (docs/review-tool.md, "Pictures: a path is enough").
/// </summary>
public interface IReviewFileAccess
{
    bool CanRead(string path);

    bool CanDelete(string path);
}

/// <summary>Helm runs with the user's own rights (not elevated, a phone, tests): the file system decides.</summary>
public sealed class PlainFileAccess : IReviewFileAccess
{
    public bool CanRead(string path) => File.Exists(path);

    public bool CanDelete(string path) => File.Exists(path);
}

/// <summary>What an import made: the item, or why the folder was refused; and what could not be brought in.</summary>
public sealed record ReviewImport(ReviewItem? Item, IReadOnlyList<string> Problems)
{
    public bool Refused => Item is null;
}

/// <summary>
/// The inbox (docs/review-tool.md, "The inbox"): &lt;inbox&gt;/&lt;project&gt;/&lt;item&gt;/ with report.md, maybe
/// questions.md, other files, and .ready written last. An import checks the folder (no links, limits), brings in the
/// pictures the report names by path (moved out of temporary folders, copied otherwise), moves the whole folder into
/// the item's own folder and leaves nothing in the inbox. The answer goes back as &lt;item&gt;.answer.md beside it.
/// </summary>
/// <param name="isTemporary">Which named pictures are moved rather than copied (default <see cref="IsTemporary"/>).</param>
public sealed class ReviewInbox(string root, ReviewDisk disk, IReviewFileAccess access, Func<DateTimeOffset> now, Func<string, bool>? isTemporary = null)
{
    private readonly Func<string, bool> _isTemporary = isTemporary ?? IsTemporary;

    public const int MaxFiles = 50;
    public const long MaxBytes = 200L * 1024 * 1024;

    /// <summary>The inbox folder agents write to.</summary>
    public string Root { get; } = root;

    /// <summary>A refused folder says why in this file (and loses its .ready, so it is not tried again).</summary>
    public const string Refused = ".refused";

    /// <summary>Item folders that are finished (they have .ready): directly in the inbox, or in a project folder.</summary>
    public IReadOnlyList<string> ReadyFolders()
    {
        if (!Directory.Exists(Root) || IsLink(Root)) return [];
        var ready = new List<string>();
        foreach (var first in Directory.EnumerateDirectories(Root))
        {
            if (IsLink(first)) continue;
            if (File.Exists(Path.Combine(first, ReviewFolder.Ready))) ready.Add(first);
            else
                ready.AddRange(Directory.EnumerateDirectories(first)
                    .Where(d => !IsLink(d) && File.Exists(Path.Combine(d, ReviewFolder.Ready))));
        }
        return ready;
    }

    /// <summary>The "&lt;project&gt;/&lt;folder&gt;" of an item folder in the inbox, and its project (null: "Khác").</summary>
    public (string Source, string? Project) SourceOf(string folder)
    {
        var full = Path.GetFullPath(folder);
        var parent = Path.GetDirectoryName(full)!;
        var name = Path.GetFileName(full);
        return SamePath(parent, Root) ? (name, null) : ($"{Path.GetFileName(parent)}/{name}", Path.GetFileName(parent));
    }

    /// <summary>
    /// Imports one finished folder. <paramref name="existing"/> finds the item an earlier round of the same folder made
    /// (it gets the new round). The folder is gone from the inbox afterwards, unless refused.
    /// </summary>
    public ReviewImport Import(string folder, Func<string, ReviewItem?> existing)
    {
        var full = Path.GetFullPath(folder);
        if (!full.StartsWith(Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return new ReviewImport(null, ["The folder is not in the inbox."]);
        var problems = new List<string>();

        // 1. Nothing in it may be a link (a junction would point the elevated Helm anywhere), and it must be small enough.
        if (Check(full) is { } refusal)
        {
            Refuse(full, refusal);
            return new ReviewImport(null, [refusal]);
        }

        // 2. The report and the questions.
        var report = ReadText(Path.Combine(full, ReviewFolder.Report));
        var questions = File.Exists(Path.Combine(full, ReviewFolder.Questions)) ? ReadText(Path.Combine(full, ReviewFolder.Questions)) : null;

        // 3. The pictures it names by path.
        Bring(full, report, problems);

        // 4. Into the item's own folder (a new round of the same folder: the same item).
        var (source, project) = SourceOf(full);
        var old = existing(source);
        var id = old?.Id ?? NewId();
        var target = disk.FolderOf(id);
        Directory.CreateDirectory(target);
        MoveContents(full, target);
        Directory.Delete(full, recursive: true);
        File.Delete(Path.Combine(target, ReviewFolder.Ready));

        var files = new DirectoryInfo(target).EnumerateFiles()
            .Where(f => f.Name is not ReviewFolder.Report and not ReviewFolder.Questions and not ReviewDisk.ItemFile)
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ReviewFile(f.Name, f.Length))
            .ToList();
        var item = ReviewFolder.Read(id, project, now(), report, questions, files) with { Source = source, Notes = problems, Inbox = Root };
        if (old is not null && string.IsNullOrWhiteSpace(item.Body)) item = item with { Body = old.Body };
        return new ReviewImport(item, problems);
    }

    /// <summary>Writes Hùng's answer beside the item's inbox folder: &lt;inbox&gt;/&lt;project&gt;/&lt;folder&gt;.answer.md.</summary>
    public string? WriteAnswer(ReviewItem item)
    {
        if (item.Source is null || item.Answer is null || AnswerFile(item) is not { } file) return null;
        var text = new StringBuilder();
        // LF line ends on every platform: the agent reads the file as text.
        const string NewLine = "\n";
        text.Append("# Trả lời: ").Append(item.Title).Append(NewLine).Append(NewLine);
        foreach (var reply in item.Answer.Replies)
            text.Append("## ").Append(reply.Question).Append(NewLine).Append(reply).Append(NewLine).Append(NewLine);
        if (item.Answer.Note is { } note)
            text.Append("## ").Append(ReviewAnswer.NoteLabel).Append(NewLine).Append(note).Append(NewLine);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text.ToString().TrimEnd() + "\n");
        return file;
    }

    /// <summary>Removes the answer file (the item was closed or deleted).</summary>
    public void DeleteAnswer(ReviewItem item)
    {
        if (AnswerFile(item) is { } file && File.Exists(file)) File.Delete(file);
    }

    public string? AnswerFile(ReviewItem item)
    {
        if (item.Source is null) return null;
        var file = Path.GetFullPath(Path.Combine(Root, item.Source + ".answer.md"));
        return file.StartsWith(Path.GetFullPath(Root), StringComparison.OrdinalIgnoreCase) ? file : null;
    }

    /// <summary>The temporary folders a named picture is moved out of (the rest is copied).</summary>
    public static bool IsTemporary(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) return true;
        return full.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part.Equals("Temp", StringComparison.OrdinalIgnoreCase) || part.Equals("tmp", StringComparison.OrdinalIgnoreCase)
                || part.Equals("McpShots", StringComparison.OrdinalIgnoreCase));
    }

    private string NewId() => now().ToUniversalTime().ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];

    private static string? Check(string folder)
    {
        var count = 0;
        long bytes = 0;
        var pending = new Stack<string>([folder]);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            if (IsLink(dir)) return $"Thư mục có link ({Path.GetFileName(dir)}): Helm không nhận.";
            foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) return $"Có link ({entry.Name}): Helm không nhận.";
                if (entry is DirectoryInfo sub) pending.Push(sub.FullName);
                else if (entry is FileInfo file && file.Name != ReviewFolder.Ready)
                {
                    count++;
                    bytes += file.Length;
                }
            }
        }
        if (count > MaxFiles) return $"Quá {MaxFiles} file ({count}).";
        if (bytes > MaxBytes) return $"Quá {MaxBytes / 1024 / 1024} MB.";
        return null;
    }

    /// <summary>
    /// Brings in the files the report names: pictures (by path or by name beside one already found; moved out of a
    /// temporary folder, copied otherwise) and documents named by their full path (always copied: the agent may still be
    /// working with its own file, a todo list or a log).
    /// </summary>
    private void Bring(string folder, string report, List<string> problems)
    {
        var seenFolders = new List<string>();
        var count = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count();
        var named = ReviewMarkdown.PicturePaths(report).Select(p => (Path: p, Picture: true))
            .Concat(ReviewMarkdown.DocumentPaths(report).Select(p => (Path: p, Picture: false)));
        foreach (var (path, picture) in named)
            Bring(folder, path, picture, seenFolders, ref count, problems);
    }

    private void Bring(string folder, string named, bool picture, List<string> seenFolders, ref int count, List<string> problems)
    {
        var name = ReviewMarkdown.FileName(named);
        // The item's own files keep their names: a fetched "report.md" would replace the report.
        if (name is ReviewFolder.Report or ReviewFolder.Questions or ReviewDisk.ItemFile) name = "file-" + name;
        if (name.Length == 0 || File.Exists(Path.Combine(folder, name))) return;
        {
            string? from = null;
            if (Path.IsPathFullyQualified(named)) from = Path.GetFullPath(named);
            else if (picture && !named.Contains('/') && !named.Contains('\\'))
                from = seenFolders.Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
            if (from is null || !File.Exists(from))
            {
                problems.Add(picture ? $"Không thấy ảnh {named}." : $"Không thấy file {named}.");
                return;
            }
            if (picture) seenFolders.Add(Path.GetDirectoryName(from)!);
            if (new FileInfo(from).Attributes.HasFlag(FileAttributes.ReparsePoint) || !access.CanRead(from))
            {
                problems.Add($"Không được đọc {named}.");
                return;
            }
            if (++count > MaxFiles || new FileInfo(from).Length > MaxBytes)
            {
                problems.Add($"Bỏ {named}: quá giới hạn.");
                return;
            }
            File.Copy(from, Path.Combine(folder, name));
            if (picture && _isTemporary(from) && access.CanDelete(from))
            {
                try
                {
                    File.Delete(from);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"Đã chép {name} nhưng không xoá được bản ở thư mục tạm.");
                }
            }
        }
    }

    private static void MoveContents(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static void Refuse(string folder, string reason)
    {
        try
        {
            File.WriteAllText(Path.Combine(folder, Refused), reason + "\n");
            File.Delete(Path.Combine(folder, ReviewFolder.Ready));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is tried again at the next scan; nothing else to do.
        }
    }

    private static string ReadText(string file)
    {
        if (!File.Exists(file)) return "";
        // A report is text: 2 MB is plenty, and more would only slow the page down.
        using var reader = new StreamReader(file, Encoding.UTF8);
        var buffer = new char[2 * 1024 * 1024];
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        return new string(buffer, 0, read);
    }

    private static bool IsLink(string path) => new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
}
