using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Helm.Tools.NovelReader.Scraping;

namespace Helm.Tools.NovelReader.Ui;

/// <summary>One chapter of the list, as the sheet shows it.</summary>
public sealed class DownloadRowItem(DownloadRow row)
{
    public string Number { get; } = row.Number.ToString(CultureInfo.InvariantCulture);

    public string Title { get; } = row.Title;

    public DownloadState State { get; } = row.State;

    public bool IsKept => State == DownloadState.Kept;

    public bool IsMissing => State == DownloadState.Missing;

    public string StateText => State switch
    {
        DownloadState.InNovel => "Đã vào truyện",
        DownloadState.Kept => "Đã tải",
        _ => "Còn thiếu",
    };
}

/// <summary>
/// A web novel's download chapter by chapter (tap the web line of its card): the site's list as this PC last read it,
/// each chapter in the novel, downloaded and waiting to go in, or missing; the download running now, live; Log in and
/// Continue. Read again when a download of this novel ends.
/// </summary>
public partial class NovelDownloadSheet : UserControl
{
    private readonly NovelReaderViewModel? _viewModel;
    private readonly BookCardViewModel? _card;
    private readonly INovelWebScraper? _scraper;
    private IReadOnlyList<DownloadRowItem> _rows = [];

    /// <summary>For the XAML loader and the previewer only.</summary>
    public NovelDownloadSheet() => InitializeComponent();

    public NovelDownloadSheet(NovelReaderViewModel viewModel, BookCardViewModel card, INovelReaderPageHost host, Action close)
    {
        _viewModel = viewModel;
        _card = card;
        _scraper = host.Scraper;
        InitializeComponent();
        CloseButton.Click += (_, _) => close();
        TitleText.Text = card.Title;
        SourceText.Text = viewModel.SourceUrlOf(card.Id) ?? "";
        LogInButton.IsVisible = _scraper is not null;
        ContinueButton.IsVisible = _scraper is not null;
        LogInButton.Click += (_, _) => _scraper?.LogInCommand.Execute(card);
        ContinueButton.Click += (_, _) =>
        {
            if (_scraper?.ContinueCommand.CanExecute(card) == true) _scraper.ContinueCommand.Execute(card);
        };
        if (_scraper is { } scraper)
        {
            AttachedToVisualTree += (_, _) => scraper.PropertyChanged += OnScraperChanged;
            DetachedFromVisualTree += (_, _) => scraper.PropertyChanged -= OnScraperChanged;
        }
        KeepButton.Click += async (_, _) =>
        {
            if (_scraper is null || _card is null) return;
            KeepButton.IsEnabled = false;
            var added = await _scraper.PutKeptInNovelAsync(_card.Id);
            KeepButton.IsEnabled = true;
            NoteText.Text = added > 0 ? $"Đã đưa {added} chương vào truyện và xóa bản tải." : "Đã xóa bản tải; truyện vốn có đủ các chương đó.";
            await LoadAsync(keepNote: true);
        };
        card.PropertyChanged += OnCardChanged;
        DetachedFromVisualTree += (_, _) => card.PropertyChanged -= OnCardChanged;
        ShowLive();
        _ = LoadAsync();
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BookCardViewModel.Status)) Dispatcher.UIThread.Post(ShowSync);
    }

    /// <summary>Up on the sync server (so on every device), or files still waiting to go up.</summary>
    private void ShowSync()
    {
        if (_viewModel is null || _card is null) return;
        var pending = _viewModel.IsUploadPending(_card.Id);
        SyncIcon.Symbol = pending ? FluentIcons.Common.Symbol.CloudArrowUp : FluentIcons.Common.Symbol.CloudCheckmark;
        SyncText.Text = pending
            ? "Chờ tải lên: Helm gửi ở lần đồng bộ tới (nút đồng bộ ở trên cùng để gửi ngay)."
            : "Đã đồng bộ: truyện có trên máy chủ và các máy khác.";
    }

    private async Task LoadAsync(bool keepNote = false)
    {
        if (_viewModel is null || _card is null) return;
        SummaryText.Text = "Đang đọc các chương của truyện…";
        ShowSync();
        var source = _viewModel.SourceUrlOf(_card.Id);
        KeepButton.IsVisible = source is not null && _scraper?.HasKept(source) == true;
        try
        {
            var chapters = await _viewModel.ReadChaptersAsync(_card.Id);
            var site = source is not null && _scraper is not null ? await _scraper.SiteChaptersAsync(source) : null;
            _rows = [.. DownloadReport.Rows(chapters, site).Select(r => new DownloadRowItem(r))];
            var inNovel = _rows.Count(r => r.State == DownloadState.InNovel);
            var missing = _rows.Count(r => r.IsMissing);
            var kept = _rows.Count(r => r.IsKept);
            if (site is null)
            {
                SummaryText.Text = missing > 0 ? $"Truyện có {chapters.Count} chương · thiếu {missing} chương ở giữa" : $"Truyện có {chapters.Count} chương";
                if (!keepNote) NoteText.Text = _scraper is null
                    ? "Mục lục của trang được đọc trên PC."
                    : "PC này chưa đọc mục lục của trang: chương thiếu được suy từ số chương. Bấm Tiếp tục để đọc mục lục.";
            }
            else
            {
                SummaryText.Text = missing + kept == 0
                    ? $"Truyện đã có đủ {_rows.Count} chương của trang"
                    : $"Truyện có {inNovel} / {_rows.Count} chương · thiếu {missing}" + (kept > 0 ? $" · {kept} đã tải, chưa đưa vào" : "");
                if (!keepNote) NoteText.Text = $"Mục lục của trang đọc lúc {site.ReadAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture)}. "
                    + "Còn thiếu: tải lỗi (trang từ chối hoặc không có chữ) hoặc chưa tới lượt.";
            }
            MissingTab.Content = $"Chưa có ({missing + kept})";
            Filter();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Helm.Sdk.Data.ToolBlobUnavailableException)
        {
            SummaryText.Text = "Không đọc được truyện: " + ex.Message;
        }
    }

    private void Filter_Changed(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { IsChecked: true }) Filter();
    }

    private void Filter()
    {
        if (ChapterList is null) return;
        ChapterList.ItemsSource = MissingTab.IsChecked == true ? _rows.Where(r => r.State != DownloadState.InNovel).ToList()
            : InNovelTab.IsChecked == true ? _rows.Where(r => r.State == DownloadState.InNovel).ToList()
            : _rows;
    }

    private void OnScraperChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(INovelWebScraper.IsRunning) or nameof(INovelWebScraper.StatusText) or nameof(INovelWebScraper.Progress)
            or nameof(INovelWebScraper.RunningBookId))
            Dispatcher.UIThread.Post(() =>
            {
                var wasLive = LivePanel.IsVisible;
                ShowLive();
                // This novel's download ended: what came is in the novel now.
                if (wasLive && !LivePanel.IsVisible) _ = LoadAsync();
            });
    }

    /// <summary>The download running for this novel: its status and progress.</summary>
    private void ShowLive()
    {
        var live = _scraper is { IsRunning: true } s && s.RunningBookId == _card?.Id;
        LivePanel.IsVisible = live;
        ContinueButton.IsEnabled = _scraper is { IsRunning: false };
        if (!live || _scraper is null) return;
        LiveText.Text = _scraper.StatusText;
        LiveBar.IsIndeterminate = _scraper.IsIndeterminate;
        LiveBar.Value = _scraper.Progress;
    }
}
