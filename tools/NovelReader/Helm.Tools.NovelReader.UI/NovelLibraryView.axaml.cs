using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Helm.Tools.NovelReader.Ui.Ink;

namespace Helm.Tools.NovelReader.Ui;

/// <summary>
/// The library part of <see cref="NovelReaderView"/> (see the XAML): adding a novel, its preview, the cards. A .txt file
/// dropped on the library is added; a picture dropped on a card becomes its cover (through the host).
/// </summary>
public partial class NovelLibraryView : UserControl
{
    private NovelReaderViewModel? _viewModel;
    private INovelReaderPageHost? _host;
    private bool _narrow;

    public NovelLibraryView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <summary>"Edit" on a card: the novel's sheet (title, cover, web source, delete).</summary>
    public event EventHandler<BookCardViewModel>? EditRequested;

    /// <summary>Scraping from the web, on the PC; null on the phone.</summary>
    public INovelWebScraper? Scraper { get; private set; }

    /// <summary>The tip of a card's download button: the PC downloads, the phone asks the PC.</summary>
    public string NewChaptersTip { get; private set; } = "Lấy chương mới (nhờ PC)";

    /// <summary>This device downloads from the web itself (a PC): a web novel's card can log in to its site.</summary>
    public bool CanScrape => Scraper is not null;

    public void Setup(NovelReaderViewModel viewModel, INovelReaderPageHost host)
    {
        _viewModel = viewModel;
        _host = host;
        Scraper = host.Scraper;
        NewChaptersTip = Scraper is null
            ? "Lấy chương mới: PC tải rồi đồng bộ về đây"
            : "Tải tiếp: chương mới (và chương lỗi) từ web, xem trước rồi mới lưu";
        WebCard.DataContext = Scraper;
        WebCard.IsVisible = Scraper is not null;
        ToolTip.SetTip(AddFileButton, host.Scraper is null
            ? "File .txt tiếng Trung, bảng mã nào cũng được. Lưu riêng tư và tự đồng bộ sang các máy khác."
            : "File .txt tiếng Trung, bảng mã nào cũng được (hoặc kéo thả vào đây). Lưu riêng tư và tự đồng bộ sang các máy khác.");
        viewModel.PropertyChanged += OnViewModelChanged;
        viewModel.Books.CollectionChanged += (_, _) => Update();
        Update();
        Arrange();
    }

    /// <summary>The page is scrolled this far: the painting's layers move at their own speeds.</summary>
    public void Scrolled(double y) => Scene.Scroll = y;

    /// <summary>The library is on screen again: the painting moves for a while.</summary>
    public void WakeScene()
    {
        Scene.Wake();
        FirstScene.Wake();
    }

    private void Continue_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel?.ContinueCard is { } card) _viewModel.OpenBookCommand.Execute(card);
    }

    /// <summary>A phone: the painting over the words, the chapters of a preview as a picker over the text.</summary>
    public void SetNarrow(bool narrow)
    {
        _narrow = narrow;
        FirstRunSteps.Columns = narrow ? 1 : 3;
        PreviewList.IsVisible = !narrow;
        PreviewPicker.IsVisible = narrow;
        Grid.SetColumnSpan(PreviewPicker, narrow ? 2 : 1);
        Grid.SetColumn(PreviewText, narrow ? 0 : 1);
        Grid.SetRow(PreviewText, narrow ? 1 : 0);
        Grid.SetColumnSpan(PreviewText, narrow ? 2 : 1);
        PreviewText.Height = narrow ? 460 : 540;
        // The painting stands over the words on a phone, behind them on a wide screen.
        Scene.Stacked = AddScene.Stacked = narrow;
        // Adding: beside the cover on a wide screen; on a phone only what was found is, the fields take the full width.
        AddGrid.Margin = narrow ? new Thickness(16, 112, 16, 18) : new Thickness(26, 24);
        AddGrid.ColumnSpacing = narrow ? 14 : 24;
        AddCover.Width = narrow ? 84 : 150;
        Grid.SetRowSpan(AddCover, narrow ? 1 : 2);
        AddHead.VerticalAlignment = narrow ? Avalonia.Layout.VerticalAlignment.Bottom : Avalonia.Layout.VerticalAlignment.Top;
        Grid.SetColumn(AddForm, narrow ? 0 : 1);
        Grid.SetColumnSpan(AddForm, narrow ? 2 : 1);
        AddForm.MaxWidth = AddHead.MaxWidth = narrow ? double.PositiveInfinity : 340;
        AddForm.HorizontalAlignment = narrow ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Left;
        AddForm.MinWidth = narrow ? 0 : 340;
        ContinueGrid.Margin = narrow ? new Thickness(16, 126, 16, 18) : new Thickness(26, 24);
        ContinueCover.Width = narrow ? 92 : 132;
        ContinueCover.VerticalAlignment = narrow ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Center;
        ContinueWords.Margin = new Thickness(narrow ? 16 : 24, 0, 0, 0);
        ContinueTitle.FontSize = narrow ? 21 : 28;
        ContinueButton.HorizontalAlignment = narrow ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Left;
        ContinueButton.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        Heading.Margin = new Thickness(0, narrow ? 20 : 26, 0, 0);
        // Adding a file: an icon on a phone, with its words on a wide screen.
        AddFileButton.Padding = narrow ? new Thickness(0) : new Thickness(14, 0);
        AddFileButton.Width = narrow ? 40 : double.NaN;
        Arrange();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange();
    }

    private void Arrange()
    {
        if (BookList.ItemsPanelRoot is ShelfPanel shelf) Boards.Follow(shelf);
        // The preview's buttons fill their row: Retry only when chapters failed.
        var retry = _viewModel?.HasPreviewFailures == true && Scraper is not null;
        RetryButton.IsVisible = retry;
        PreviewButtons.ColumnDefinitions = ColumnDefinitions.Parse(retry ? "*,*,*" : "*,*");
        Grid.SetColumn(CancelAddButton, retry ? 2 : 1);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NovelReaderViewModel.HasBooks) or nameof(NovelReaderViewModel.IsAdding) or nameof(NovelReaderViewModel.NeedsDictionaries)
                or nameof(NovelReaderViewModel.ContinueCard):
                Update();
                break;
            case nameof(NovelReaderViewModel.HasPreviewFailures):
                Arrange();
                break;
            // Another chapter in the preview starts at its top.
            case nameof(NovelReaderViewModel.SelectedPreviewChapter):
                PreviewScroll.Offset = default;
                break;
        }
    }

    private void Update()
    {
        if (_viewModel is not { } vm) return;
        FirstRun.IsVisible = vm.HasNoBooks && !vm.IsAdding;
        Heading.IsVisible = vm.HasBooks && !vm.IsAdding;
        Summary.Text = vm.Books.Count == 1
            ? "1 truyện. Tự đồng bộ sang các máy khác, kèm chỗ đang đọc và tên riêng đã sửa."
            : string.Create(CultureInfo.InvariantCulture, $"{vm.Books.Count} truyện. Tự đồng bộ sang các máy khác, kèm chỗ đang đọc và tên riêng đã sửa.");
        Continue.IsVisible = Heading.IsVisible;
        if (vm.IsAdding)
        {
            // More chapters for a novel: its own cover. A new one: the site's picture, or a painting that stays the same
            // while the title is typed.
            var known = vm.UpdatingBookId is { } id ? vm.Books.FirstOrDefault(b => b.Id == id) : null;
            AddCover.BookId = vm.UpdatingBookId ?? vm.AddSummary;
            AddCover.Picture = known?.Cover ?? vm.AddingCover;
            Dispatcher.UIThread.Post(AddScene.Wake, DispatcherPriority.Loaded);
        }
        ContinueLabel.Text = vm.ContinueCard?.IsStarted == true ? "Đọc tiếp" : "Bắt đầu đọc";
        // First run: the painting's card has the one button. Without dictionaries the first step is getting them (a novel
        // would show in Chinese).
        var dictionariesFirst = vm.NeedsDictionaries;
        FirstStepTitle.Text = dictionariesFirst ? "Lấy từ điển" : "Thêm truyện";
        FirstStepText.Text = dictionariesFirst
            ? "Bộ từ điển QuickTranslator, khoảng 30 MB, tải một lần. Tự đồng bộ sang các máy khác."
            : Scraper is null
                ? "File .txt tiếng Trung, bảng mã nào cũng được. Tự đồng bộ sang các máy khác."
                : "File .txt tiếng Trung, hoặc tải từ web theo địa chỉ hay tên truyện.";
        FirstStepButton.Text = dictionariesFirst ? "Tải từ điển" : "Thêm truyện đầu tiên";
    }

    private async void AddFile_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || _host is null) return;
        try
        {
            if (await _host.PickNovelAsync() is { } path) await _viewModel.PrepareAddAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _viewModel.Message = "Không đọc được file: " + ex.Message;
        }
    }

    /// <summary>The first run's one button: the dictionaries first, then a novel.</summary>
    private void FirstStep_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is { NeedsDictionaries: true } vm)
        {
            vm.DownloadDictionariesCommand.Execute(null);
            return;
        }
        AddFile_Click(sender, e);
    }

    private void Retry_Click(object? sender, RoutedEventArgs e) => Scraper?.RetryFailedCommand.Execute(null);

    private void Edit_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is BookCardViewModel card) EditRequested?.Invoke(this, card);
    }

    /// <summary>A web novel's card text: its download chapter by chapter; another novel's opens it.</summary>
    public event EventHandler<BookCardViewModel>? DownloadRequested;

    private void CardText_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not BookCardViewModel card || _viewModel is null) return;
        if (card.HasSource) DownloadRequested?.Invoke(this, card);
        else _viewModel.OpenBookCommand.Execute(card);
    }

    /// <summary>Opens the novel's site in the scraper's Edge to log in (the login stays for every later download).</summary>
    private void LogIn_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is BookCardViewModel card && Scraper is { } scraper && scraper.LogInCommand.CanExecute(card))
            scraper.LogInCommand.Execute(card);
    }

    /// <summary>The PC downloads the new chapters from the web; the phone asks the PC to (it has no browser for it).</summary>
    private void NewChapters_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not BookCardViewModel card || _viewModel is null) return;
        if (Scraper is { } scraper) scraper.ContinueCommand.Execute(card);
        else _viewModel.RequestUpdateCommand.Execute(card);
    }

    // ---- Dropping a novel on the library, a picture on a card ---------------------------------------------------------

    private bool CanDrop => IsEffectivelyEnabled && _viewModel is not null;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = CanDrop && e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (!CanDrop || _viewModel is null || _host is null || e.DataTransfer.TryGetFiles() is not { Length: > 0 } files) return;
        e.Handled = true;
        if (files[0].TryGetLocalPath() is not { } path) return;
        try
        {
            var card = (e.Source as Control)?.DataContext as BookCardViewModel;
            if (path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                await _viewModel.PrepareAddAsync(path);
                return;
            }
            if (card is not null && await _host.CoverFromFileAsync(path) is { } picture) await _viewModel.SetCoverAsync(card, picture);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _viewModel.Message = "Không dùng được thứ vừa thả: " + ex.Message;
        }
    }

    /// <summary>The scroll back to the top of the preview's text happens after it is laid out.</summary>
    internal void ResetPreviewScroll() => Dispatcher.UIThread.Post(() => PreviewScroll.Offset = default, DispatcherPriority.Loaded);
}
