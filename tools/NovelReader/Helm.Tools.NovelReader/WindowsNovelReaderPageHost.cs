using Avalonia;
using Avalonia.Platform.Storage;
using Helm.Tools.NovelReader.Grammar;
using Helm.Tools.NovelReader.Ui;
using Avalonia.Controls;

namespace Helm.Tools.NovelReader;

/// <summary>
/// What the shared <see cref="NovelReaderView"/> needs from Windows: the file pickers, making a cover small
/// (<see cref="CoverPicture"/>) and scraping the web (<see cref="NovelScraperViewModel"/>).
/// </summary>
internal sealed class WindowsNovelReaderPageHost(WordClassDictionary wordClasses, NovelScraperViewModel scraper) : INovelReaderPageHost
{
    private static readonly FilePickerFileType TextFiles = new("Text files") { Patterns = ["*.txt"] };

    /// <summary>The view this host serves (set right after the view is made): the pickers' owner.</summary>
    public Visual? View { get; set; }

    public INovelWebScraper? Scraper => scraper;

    public WordClassDictionary? WordClasses => wordClasses;

    public bool CanUseTextFiles => true;

    public bool CanOpenFolders => true;

    public bool CanAddSystemVoices => true;

    public async Task<string?> PickNovelAsync()
    {
        var files = await Pickers.PickFilesAsync("Add a novel", [TextFiles, FilePickerFileTypes.All], anchor: View);
        return files.FirstOrDefault();
    }

    public async Task<byte[]?> PickCoverAsync(string bookTitle)
    {
        var pictures = new FilePickerFileType("Pictures") { Patterns = CoverPicture.Extensions.Select(x => "*" + x).ToList() };
        var files = await Pickers.PickFilesAsync("Cover picture for " + bookTitle, [pictures], anchor: View);
        return files.Count > 0 ? Shrink(files[0]) : null;
    }

    public Task<byte[]?> CoverFromFileAsync(string path) => Task.FromResult(CoverPicture.IsPicture(path) ? Shrink(path) : null);

    public Task<IReadOnlyList<string>> PickDictionariesAsync() =>
        Pickers.PickFilesAsync("Import dictionary files", [new FilePickerFileType("QuickTranslator dictionaries") { Patterns = ["*.txt"] }],
            many: true, anchor: View);

    public async Task<string?> PickTextFileAsync(string title)
    {
        var files = await Pickers.PickFilesAsync(title, [new FilePickerFileType("Text") { Patterns = ["*.txt"] }], anchor: View);
        return files.FirstOrDefault();
    }

    public Task<string?> PickSaveFileAsync(string title, string fileName, string extension)
    {
        var label = extension.TrimStart('.') switch { "md" => "Markdown", "txt" => "Text", var other => other.ToUpperInvariant() };
        return Pickers.PickSaveAsync(title, fileName, [new FilePickerFileType(label) { Patterns = ["*" + extension] }], View);
    }

    /// <summary>
    /// A small JPEG of the picture. A picture that cannot be read is an <see cref="InvalidOperationException"/>: the page
    /// shows its message ("Could not set the cover: …").
    /// </summary>
    private static byte[] Shrink(string path)
    {
        try
        {
            return CoverPicture.Shrink(path);
        }
        catch (Exception ex) when (ex is NotSupportedException or UnauthorizedAccessException or ArgumentException or IOException)
        {
            throw new InvalidOperationException("That picture could not be read (" + ex.Message + ").", ex);
        }
    }
}

/// <summary>The open and save pickers of the page's window (else Helm's).</summary>
internal static class Pickers
{
    private static IStorageProvider? Storage(Visual? anchor) =>
        (anchor is not null ? TopLevel.GetTopLevel(anchor) : null)?.StorageProvider ?? HelmWindow.Main?.StorageProvider;

    /// <summary>Asks for files to open; the local paths chosen (none when cancelled).</summary>
    public static async Task<IReadOnlyList<string>> PickFilesAsync(string title, IReadOnlyList<FilePickerFileType>? types = null, bool many = false, Visual? anchor = null)
    {
        if (Storage(anchor) is not { } storage) return [];
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = many, FileTypeFilter = types }).ConfigureAwait(true);
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    /// <summary>Asks where to save; the local path chosen, or null when cancelled.</summary>
    public static async Task<string?> PickSaveAsync(string title, string suggestedName, IReadOnlyList<FilePickerFileType>? types = null, Visual? anchor = null)
    {
        if (Storage(anchor) is not { } storage) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestedName, FileTypeChoices = types })
            .ConfigureAwait(true);
        return file?.TryGetLocalPath();
    }
}
