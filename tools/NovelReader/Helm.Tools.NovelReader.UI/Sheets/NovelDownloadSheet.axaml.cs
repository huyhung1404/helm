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
        DownloadState.InNovel => "In the novel",
        DownloadState.Kept => "Downloaded",
        _ => "Missing",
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
            NoteText.Text = added > 0 ? $"{added} chapters went into the novel; the downloaded copies are deleted." : "The downloaded copies are deleted; the novel had every chapter of them.";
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
            ? "Waiting to upload: Helm sends it with its next sync (the sync button at the top sends it now)."
            : "Synced: the novel is on the sync server and on your other devices.";
    }

    private async Task LoadAsync(bool keepNote = false)
    {
        if (_viewModel is null || _card is null) return;
        SummaryText.Text = "Reading the novel's chapters…";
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
                SummaryText.Text = missing > 0 ? $"{chapters.Count} chapters in the novel · {missing} missing between them" : $"{chapters.Count} chapters in the novel";
                if (!keepNote) NoteText.Text = _scraper is null
                    ? "The site's chapter list is read on the PC."
                    : "The site's list is not known on this PC yet: the missing ones are told from the chapter numbers. Continue reads the list.";
            }
            else
            {
                SummaryText.Text = missing + kept == 0
                    ? $"All {_rows.Count} chapters of the site are in the novel"
                    : $"{inNovel} of {_rows.Count} chapters in the novel · {missing} missing" + (kept > 0 ? $" · {kept} downloaded, not in yet" : "");
                if (!keepNote) NoteText.Text = $"The site's list as read {site.ReadAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture)}. "
                    + "Missing: they failed (the site refused or gave no text) or were not reached yet.";
            }
            MissingTab.Content = $"Not in yet ({missing + kept})";
            Filter();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Helm.Sdk.Data.ToolBlobUnavailableException)
        {
            SummaryText.Text = "Could not read the novel: " + ex.Message;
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
