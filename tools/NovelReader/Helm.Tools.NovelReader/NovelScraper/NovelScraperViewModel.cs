using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Tools.NovelReader.Host;
using Helm.Tools.NovelReader.Scraping;
using Helm.Tools.NovelReader.Ui;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.NovelReader;

/// <summary>
/// "Scrape from web" in Novel Reader's library: drives <see cref="NovelScraperService"/> and hands what came to the
/// novel view model's preview, for a new novel or for the new chapters of one already in the library ("Continue
/// download"). "Retry failed" runs the same scrape again: the chapters that came are kept on disk, so only the failed
/// ones are fetched.
/// </summary>
public sealed partial class NovelScraperViewModel : ObservableObject, INovelWebScraper
{
    private readonly NovelScraperService _service;
    private readonly NovelReaderViewModel _novels;
    private readonly ILogger<NovelScraperViewModel> _logger;
    private CancellationTokenSource? _cts;

    /// <summary>The last scrape: its address, and the novel it continued (null for a new one).</summary>
    private (string Url, string? BookId)? _last;

    [ObservableProperty] private string _url = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _browserStatus = "";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private int _chapterDone;
    [ObservableProperty] private int _chapterTotal;

    public bool HasStatus => !string.IsNullOrEmpty(StatusText);
    public bool IsIndeterminate => IsRunning && ChapterTotal == 0;

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsRunningChanged(bool value)
    {
        AutoCommand.NotifyCanExecuteChanged();
        ContinueCommand.NotifyCanExecuteChanged();
        RetryFailedCommand.NotifyCanExecuteChanged();
        LogInCommand.NotifyCanExecuteChanged();
        SearchCommand.NotifyCanExecuteChanged();
        PickCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsIndeterminate));
        if (!value && _forgetAfterRun.Count > 0)
        {
            foreach (var source in _forgetAfterRun) _service.ForgetChapters(source);
            _forgetAfterRun.Clear();
        }
    }
    partial void OnChapterTotalChanged(int value) => OnPropertyChanged(nameof(IsIndeterminate));

    // What the shared page binds to (INovelWebScraper): the generated commands and the collection by their interface types.
    IEnumerable<SearchHit> INovelWebScraper.Results => Results;
    System.Windows.Input.ICommand INovelWebScraper.AutoCommand => AutoCommand;
    System.Windows.Input.ICommand INovelWebScraper.PickCommand => PickCommand;
    System.Windows.Input.ICommand INovelWebScraper.ReadNowCommand => ReadNowCommand;
    System.Windows.Input.ICommand INovelWebScraper.CancelCommand => CancelCommand;
    System.Windows.Input.ICommand INovelWebScraper.RetryFailedCommand => RetryFailedCommand;
    System.Windows.Input.ICommand INovelWebScraper.ContinueCommand => ContinueCommand;
    System.Windows.Input.ICommand INovelWebScraper.LogInCommand => LogInCommand;

    public NovelScraperViewModel(NovelScraperService service, NovelReaderViewModel novels, ILogger<NovelScraperViewModel> logger)
    {
        _service = service;
        _novels = novels;
        _logger = logger;
        _novels.WebNovelSaved += (_, source) => _service.ForgetChapters(source);
        _novels.WebNovelDeleted += (_, source) => ForgetDeleted(source);
    }

    /// <summary>Sources of deleted novels whose chapters go once the download running for them has stopped.</summary>
    private readonly List<string> _forgetAfterRun = [];

    /// <summary>
    /// A deleted novel's chapters kept on this device go, so it does not come back at the next start. A download still
    /// running for it would keep chapters again: it is stopped, and they go when it has.
    /// </summary>
    private void ForgetDeleted(string source)
    {
        if (IsRunning && RunningBookId is { } id && _novels.SourceUrlOf(id) is null)
        {
            _forgetAfterRun.Add(source);
            _cts?.Cancel();
            return;
        }
        _service.ForgetChapters(source);
    }

    /// <summary>
    /// Scrapes the novel whose chapter list is at <see cref="Url"/> and shows it for a look before it is added; a name
    /// rather than an address is looked for on the sites Helm knows.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Auto()
    {
        var url = Url.Trim();
        if (url.Length == 0) return Task.CompletedTask;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? RunAsync(url, null) : Search();
    }

    /// <summary>Novels found by name; picking one scrapes it.</summary>
    public System.Collections.ObjectModel.ObservableCollection<SearchHit> Results { get; } = [];

    [ObservableProperty] private bool _hasResults;

    /// <summary>Looks for the name in the box on the sites Helm knows (ixdzs8, Qidian, piaotia, xbanxia, biquge.tw).</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task Search()
    {
        var query = Url.Trim();
        if (query.Length == 0)
        {
            StatusText = "Gõ tên truyện (hoặc dán địa chỉ) rồi tìm.";
            return;
        }
        _cts = new CancellationTokenSource();
        IsRunning = true;
        ChapterTotal = 0;
        Results.Clear();
        HasResults = false;
        try
        {
            var prog = new Progress<(string Status, int Done, int Total)>(p =>
            {
                StatusText = p.Status;
                ChapterDone = p.Done;
                ChapterTotal = p.Total;
                Progress = p.Total > 0 ? (double)p.Done / p.Total : 0;
            });
            var hits = await Task.Run(() => _service.SearchAsync(query, prog, _cts.Token));
            foreach (var hit in hits) Results.Add(hit);
            HasResults = hits.Count > 0;
            StatusText = hits.Count == 0
                ? $"Không có “{query}” trên ixdzs8, Qidian, piaotia và xbanxia (bỏ qua biquge.tw khi trang đòi xác minh). Hãy dán địa chỉ của truyện."
                : $"Tìm thấy {hits.Count}: chọn một truyện để tải.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Đã hủy tìm.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Searching for {Query} failed", query);
            StatusText = "Không tìm được: " + ex.Message;
        }
        finally
        {
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>Scrapes a novel picked from the search results.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Pick(SearchHit? hit)
    {
        if (hit is null) return Task.CompletedTask;
        Url = hit.Url;
        Results.Clear();
        HasResults = false;
        return RunAsync(hit.Url, null);
    }

    /// <summary>Fetches the chapters a library novel lacks from its web source: new ones, and ones that failed before.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task Continue(BookCardViewModel? card)
    {
        if (card is null || _novels.SourceUrlOf(card.Id) is not { } url) return;
        card.IsContinuing = true;
        try
        {
            await RunAsync(url, card.Id);
        }
        finally
        {
            card.IsContinuing = false;
        }
    }

    /// <summary>The same scrape again: chapters already downloaded are kept, so only the failed ones are fetched.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task RetryFailed()
    {
        if (_novels.UpdatingBookId is { } bookId && _novels.SourceUrlOf(bookId) is { } url) return RunAsync(url, bookId);
        return _last is { } last ? RunAsync(last.Url, last.BookId) : Task.CompletedTask;
    }

    private bool CanStart() => !IsRunning;

    /// <summary>The first chapters of the novel being scraped, ready to read (<see cref="NovelScraperService.EarlyChapters"/>).</summary>
    private ScrapeResult? _early;

    /// <summary>The novel "Read now" added: the rest of the chapters go into it when the scrape ends.</summary>
    private string? _readingBookId;

    [ObservableProperty] private bool _canReadNow;

    /// <summary>
    /// Adds the novel with the chapters that came so far and opens it; the scrape goes on, and the rest of the chapters go
    /// into it when it ends (no preview).
    /// </summary>
    [RelayCommand]
    private async Task ReadNow()
    {
        if (_early is not { } first || _readingBookId is not null) return;
        CanReadNow = false;
        _readingBookId = await _novels.AddFromWebNowAsync(first);
        if (IsRunning) RunningBookId = _readingBookId;
        if (_readingBookId is not null && IsRunning)
            StatusText = "Đọc được các chương đầu rồi; phần còn lại vào truyện khi tải xong.";
    }

    /// <summary>The chapters that did not come, said after a run whose result was saved without a preview.</summary>
    private static string Failures(ScrapeResult result)
    {
        var failed = result.Count(ScrapeOutcome.Failed);
        var locked = result.Count(ScrapeOutcome.Locked);
        return (failed > 0 ? $" {failed} chương lỗi: bấm Tải tiếp ở truyện để thử lại." : "")
            + (locked > 0 ? $" {locked} chương bị khóa (trang đòi đăng nhập hoặc trả phí)." : "");
    }

    /// <summary>
    /// Opens the site in an Edge window on the scraper's own profile to log in (a novel's web source, or the address in
    /// the box): later scrapes are logged in, for paid chapters and sites that show only the first ones otherwise.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task LogIn(BookCardViewModel? card)
    {
        var url = card is null ? Url.Trim() : _novels.SourceUrlOf(card.Id) ?? "";
        // A novel's card logs in on its site's home page, where sites have their login (the novel's own page may be gone).
        if (card is not null && Uri.TryCreate(url, UriKind.Absolute, out var source)) url = source.GetLeftPart(UriPartial.Authority) + "/";
        if (url.Length == 0)
        {
            StatusText = "Dán địa chỉ trang (hoặc của truyện) trước, rồi bấm Đăng nhập.";
            return;
        }
        _cts = new CancellationTokenSource();
        IsRunning = true;
        ChapterTotal = 0;
        try
        {
            var prog = new Progress<(string Status, int Done, int Total)>(p => StatusText = p.Status);
            await Task.Run(() => _service.LogInAsync(url, prog, _cts.Token));
            StatusText = "Đã giữ đăng nhập: từ giờ tải về được những gì tài khoản đọc được.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Đã thôi chờ cửa sổ đăng nhập.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not open the login window for {Url}", url);
            StatusText = "Không mở được cửa sổ đăng nhập: " + ex.Message;
        }
        finally
        {
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task RunAsync(string url, string? bookId)
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _last = (url, bookId);
        RunningBookId = bookId;

        IsRunning = true;
        ChapterDone = 0;
        ChapterTotal = 0;
        Progress = 0;
        StatusText = "Đang tìm trình duyệt đang mở…";
        BrowserStatus = "";
        var title = _novels.IsAdding && !_novels.IsUpdating ? _novels.AddTitle : null;
        _early = null;
        _readingBookId = null;
        CanReadNow = false;
        // The first chapters of a new novel are in: it can be read while the rest download.
        var earlyProgress = new Progress<ScrapeResult>(r =>
        {
            if (!IsRunning || _readingBookId is not null) return;
            _early = r;
            CanReadNow = true;
        });
        Action<ScrapeResult>? early = bookId is null ? r => ((IProgress<ScrapeResult>)earlyProgress).Report(r) : null;

        try
        {
            var have = bookId is null ? null : await _novels.ReadChaptersAsync(bookId);
            var port = await _service.DetectBrowserPortAsync(ct);
            BrowserStatus = port.HasValue
                ? $"Dùng một thẻ mới của trình duyệt ở cổng {port}"
                : "Dùng Edge riêng của Helm (chỉ hiện cửa sổ khi trang đòi xác minh)";

            // Progress<T> made on the UI thread reports back on it.
            var prog = new Progress<(string Status, int Done, int Total)>(p =>
            {
                StatusText = p.Status;
                ChapterDone = p.Done;
                ChapterTotal = p.Total;
                Progress = p.Total > 0 ? (double)p.Done / p.Total : 0;
            });

            var result = await Task.Run(() => _service.ScrapeAsync(url, port, have, prog, ct, early), ct);
            result = result with { Cover = SmallCover(result.Cover) };
            IsRunning = false;
            CanReadNow = false;
            StatusText = Summary(result, bookId is not null);
            if (_readingBookId is { } reading)
            {
                // "Read now" stored the first chapters: the rest go into that novel, no preview.
                var added = await _novels.SaveNewChaptersAsync(reading, result);
                StatusText = $"Đã đủ chương: thêm {added} chương vào truyện đang đọc." + Failures(result);
            }
            else if (result.Count(ScrapeOutcome.Failed) is var failed and > 0 && result.Count(ScrapeOutcome.Got) > 0)
            {
                // The site stopped giving chapters (it limits how often it is asked): what came goes into the library at
                // once, marked unfinished, so nothing waits in a preview that closing Helm would lose. Continue gets the rest.
                if (bookId is null) await _novels.AddFromWebNowAsync(result, open: false, missing: failed);
                else await _novels.SaveNewChaptersAsync(bookId, result);
                StatusText = $"{Summary(result, bookId is not null, preview: false)} Đã lưu vào tủ sách ở dạng chưa xong: sau này bấm Tải tiếp ở truyện để lấy {failed} chương còn thiếu.";
            }
            else if (bookId is null)
            {
                await _novels.PrepareAddFromWebAsync(result);
                // "Retry failed" keeps a title the user already changed.
                if (title is not null && _novels.IsAdding) _novels.AddTitle = title;
            }
            else
            {
                await _novels.PrepareUpdateAsync(bookId, result);
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = "Đã hủy." + await KeepAsync(url, bookId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Novel scraping failed for {Url}", url);
            StatusText = "Không tải được: " + ex.Message + await KeepAsync(url, bookId);
        }
        finally
        {
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>
    /// A run that stopped (cancelled, the site refused, the list could not be read): the chapters it and earlier runs
    /// downloaded go into the library as an unfinished novel (or into the novel being continued or read), so they are
    /// never only in the cache. Says what was kept; empty when nothing was.
    /// </summary>
    private async Task<string> KeepAsync(string url, string? bookId)
    {
        try
        {
            if (await Task.Run(() => _service.Kept(url)) is not { } kept) return "";
            var got = kept.Count(ScrapeOutcome.Got);
            var missing = kept.Count(ScrapeOutcome.Failed);
            var id = _readingBookId ?? bookId;
            if (id is null)
            {
                id = await _novels.AddFromWebNowAsync(kept, open: false, missing: missing);
                if (id is null) return "";
            }
            else
            {
                await _novels.SaveNewChaptersAsync(id, kept);
            }
            // Not every chapter of the list came, or the list itself was not read: unfinished either way.
            _novels.MarkDownloadUnfinished(id, missing);
            return $" {got} chương đã tải nằm trong tủ sách ở dạng chưa xong: bấm Tải tiếp ở truyện để lấy phần còn lại.";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not keep the chapters downloaded from {Url}", url);
            return " Các chương đã tải vẫn được giữ: tải lại để tiếp tục.";
        }
    }

    /// <summary>
    /// At the tool's start: downloads that stopped and left chapters on this device (a run cancelled, a site that
    /// refused, Helm closed or updated mid-way, versions that kept them only for a preview) go into the library as
    /// unfinished novels, or into the unfinished novel they belong to. Nothing is downloaded. UI thread.
    /// </summary>
    public async Task RecoverKeptAsync()
    {
        if (IsRunning) return;
        IReadOnlyList<string> sources;
        try
        {
            sources = await Task.Run(_service.KeptSources);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not look for kept downloads");
            return;
        }
        _logger.LogInformation("Kept downloads on this device: {Count}", sources.Count);
        foreach (var url in sources)
        {
            try
            {
                var bookId = _novels.BookIdOfSource(url);
                if (bookId is not null && !_novels.IsDownloadUnfinished(bookId)) continue;
                if (await Task.Run(() => _service.Kept(url)) is not { } kept) continue;
                var missing = kept.Count(ScrapeOutcome.Failed);
                if (bookId is null)
                {
                    var id = await _novels.AddFromWebNowAsync(kept, open: false, missing: missing);
                    _logger.LogInformation("Kept download of {Title} put in the library ({Got} chapters, {Missing} missing)", kept.Title,
                        kept.Count(ScrapeOutcome.Got), missing);
                    if (id is null) continue;
                }
                else
                {
                    await _novels.SaveNewChaptersAsync(bookId, kept);
                    // A cache with no chapter list does not know what is missing: still unfinished.
                    if (missing == 0 && kept.Items.Any(i => i.Link.Url.Length == 0)) _novels.MarkDownloadUnfinished(bookId, 0);
                }
            }
            catch (Exception ex)
            {
                // Started from the tool's background with no one to tell: logged, tried again at the next start.
                _logger.LogWarning(ex, "Could not put the kept download of {Url} in the library", url);
            }
        }
    }

    [ObservableProperty] private string? _runningBookId;

    public Task<SiteChapters?> SiteChaptersAsync(string sourceUrl) => Task.Run(() => _service.SiteList(sourceUrl));

    public bool HasKept(string sourceUrl) => _service.HasKept(sourceUrl);

    public async Task<int> PutKeptInNovelAsync(string bookId)
    {
        if (IsRunning || _novels.SourceUrlOf(bookId) is not { } url) return 0;
        var added = 0;
        if (await Task.Run(() => _service.Kept(url)) is { } kept)
        {
            var unfinished = _novels.IsDownloadUnfinished(bookId);
            added = await _novels.SaveNewChaptersAsync(bookId, kept);
            // Kept chapters with no list say nothing of what is missing: the novel stays as unfinished as it was.
            if (unfinished && kept.Count(ScrapeOutcome.Failed) == 0 && kept.Items.Any(i => i.Link.Url.Length == 0))
                _novels.MarkDownloadUnfinished(bookId, 0);
        }
        await Task.Run(() => _service.ForgetChapters(url));
        _logger.LogInformation("Kept chapters of {Url} put in the novel ({Added} new) and their copies deleted", url, added);
        return added;
    }

    /// <summary>The site's cover made small like a picked one, or null.</summary>
    private byte[]? SmallCover(byte[]? picture)
    {
        if (picture is null) return null;
        try
        {
            return CoverPicture.Shrink(picture);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or System.IO.IOException)
        {
            _logger.LogInformation(ex, "The site's cover is not a picture Windows can read");
            return null;
        }
    }

    /// <summary>What came, and what did not.</summary>
    private static string Summary(ScrapeResult result, bool continuing, bool preview = true)
    {
        var got = result.Count(ScrapeOutcome.Got);
        var failed = result.Count(ScrapeOutcome.Failed);
        var locked = result.Count(ScrapeOutcome.Locked);
        var asked = result.Items.Count - result.Count(ScrapeOutcome.Skipped);
        if (continuing && asked == 0) return "Trang web không có chương mới.";
        var text = continuing ? $"Đã lấy {got} / {asked} chương mới." : $"Đã lấy {got} / {asked} chương.";
        if (failed > 0) text += $" {failed} chương lỗi.";
        if (locked > 0) text += $" {locked} chương bị khóa (trang đòi đăng nhập hoặc trả phí).";
        return got > 0 && preview ? text + " Xem qua bản xem trước rồi lưu." : text;
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    private bool CanCancel() => IsRunning;
}
