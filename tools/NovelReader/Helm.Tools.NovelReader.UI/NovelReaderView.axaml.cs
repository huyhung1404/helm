using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Helm.Tools.NovelReader.Host;
using Helm.Core.Ui;
using Helm.Tools.NovelReader.Reports;

namespace Helm.Tools.NovelReader.Ui;

/// <summary>
/// Novel Reader itself, the same view on Windows, Android, macOS and iOS (see the notes in the XAML): the library, and an
/// open novel with its text and player. The sheets live in NovelReaderView.Sheets.cs. Keys while a novel is open (not
/// while typing): Space plays or pauses, Alt+←/→ a sentence, Alt+↑/↓ a paragraph, ← → the chapter, [ ] the speed,
/// Ctrl+= / Ctrl+− / Ctrl+0 the text size. Reading aloud lives in the view model and goes on when the page is gone.
/// </summary>
public partial class NovelReaderView : UserControl
{
    private const double Narrow = 720;

    private readonly NovelReaderViewModel? _viewModel;
    private readonly INovelReaderPageHost? _host;
    private readonly IClipboardService? _clipboard;
    private bool _narrow;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public NovelReaderView() => InitializeComponent();

    public NovelReaderView(NovelReaderViewModel viewModel, INovelReaderPageHost host, IClipboardService clipboard)
    {
        _viewModel = viewModel;
        _host = host;
        _clipboard = clipboard;
        DataContext = viewModel;
        // Every question (delete a novel, remove found names, remove the voice) in the same glass sheet on every platform.
        var glass = new GlassDialogs(() => this);
        viewModel.UseDialogs(new Dialogs((title, message, confirm) =>
        {
            var answer = glass.ConfirmAsync(title, message, confirm);
            if (!answer.IsCompleted) Ink.InkSheet.DressLast(this);
            return answer;
        }));
        SegmentText.WordClasses = host.WordClasses;
        InitializeComponent();
        // The library and the head of an open novel wear the tool's colours; the text and the player keep Helm's.
        foreach (var part in (Control[])[LibraryPage, ReaderBand, ReaderHead, ReaderChapter]) Ink.InkSheet.Tint(part);
        Library.Setup(viewModel, host);
        Library.EditRequested += (_, card) => OpenBook(card);
        Library.DownloadRequested += (_, card) => OpenDownload(card);
        Text.SentenceHeld += (_, paragraph) => _heldParagraph = paragraph;
        Text.ParagraphMenu += (_, paragraph) => OpenParagraphMenu(paragraph);
        LibraryScroller.ScrollChanged += (_, _) => Library.Scrolled(LibraryScroller.Offset.Y);
        Player.OptionsRequested += (_, _) => OpenOptions();
        Text.ShowsPlayHere = host.HasPointer;
    }

    /// <summary>The last time the page came on screen: the library loaded and the novel read last opened.</summary>
    public Task Activation { get; private set; } = Task.CompletedTask;

    /// <summary>True below 720 px: the phone's layout.</summary>
    public bool IsNarrow => _narrow;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        var changed = narrow != _narrow;
        _narrow = narrow;
        Classes.Set("narrow", narrow);
        LibraryPage.Margin = narrow ? new Thickness(16, 18, 16, 28) : new Thickness(40, 28, 40, 40);
        Reader.Margin = narrow ? new Thickness(12, 12, 12, 10) : new Thickness(40, 20, 40, 18);
        MenuRow.IsVisible = _host?.OpenMenu is not null;
        Library.SetNarrow(narrow);
        Player.SetNarrow(narrow);
        Text.ShowsPlayHere = !narrow && _host?.HasPointer != false;
        // A phone keeps four buttons beside the title: the settings are one tap further, in the reading options.
        ReaderGear.IsVisible = !narrow;
        BookTitleText.FontSize = narrow ? 17 : 24;
        ReaderCover.Width = narrow ? 32 : 46;
        ReaderCover.Margin = narrow ? new Thickness(8, 0) : new Thickness(14, 0);
        ReaderHead.Margin = narrow ? new Thickness(10, 10, 10, 0) : new Thickness(16, 14, 16, 0);
        ReaderChapter.Margin = narrow ? new Thickness(10, 10, 10, 9) : new Thickness(16, 12, 16, 12);
        if (changed) UpdateSidePanel();
    }

    // The view model outlives the page: listen only while shown.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_viewModel is null) return;
        _viewModel.PropertyChanged += OnViewModelChanged;
        _viewModel.Editor.PropertyChanged += OnEditorChanged;
        _viewModel.HeldSentence.PropertyChanged += OnHeldChanged;
        _viewModel.Books.CollectionChanged += OnBooksChanged;
        if (_viewModel.Reports is { } reports)
        {
            reports.PropertyChanged += OnReportsChanged;
            reports.Editor.PropertyChanged += OnReportEditorChanged;
        }
        UpdateChapterTitle();
        UpdateLibraryLine();
        UpdateSidePanel();
        LoadWordClasses();
        Shown();
        Dispatcher.UIThread.Post(FollowViewModel, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.Editor.PropertyChanged -= OnEditorChanged;
            _viewModel.HeldSentence.PropertyChanged -= OnHeldChanged;
            _viewModel.Books.CollectionChanged -= OnBooksChanged;
            if (_viewModel.Reports is { } reports)
            {
                reports.PropertyChanged -= OnReportsChanged;
                reports.Editor.PropertyChanged -= OnReportEditorChanged;
            }
            // Reading aloud goes on; only the place reading is at is saved.
            _viewModel.Deactivate();
        }
        CloseAllSheets();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// On screen again (opened, or back at the app on it): the library, the novel read last, and where reading is. The
    /// platform calls it when the window or the app comes back.
    /// </summary>
    public void Shown()
    {
        if (_viewModel is null) return;
        try
        {
            _host?.Opened();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Novel Reader page check failed: {ex}");
        }
        Activation = ActivateAsync();
    }

    private async Task ActivateAsync()
    {
        if (_viewModel is null) return;
        try
        {
            await _viewModel.ActivateAsync();
            Text.ShowPlace();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Not awaited by anyone: never let it take Helm down.
            _viewModel.Message = "Không mở được Novel Reader: " + ex.Message;
        }
    }

    /// <summary>
    /// The phone's Back: a sheet closes first, then an open novel goes back to the library (unless it is being read
    /// aloud: then Back leaves Novel Reader and it keeps reading). False: the platform goes back itself.
    /// </summary>
    public bool HandleBack()
    {
        if (Sheet.CloseTopmost()) return true;
        if (_viewModel is { IsBookOpen: true, IsSpeaking: false })
        {
            _viewModel.ShowLibraryCommand.Execute(null);
            return true;
        }
        return false;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NovelReaderViewModel.ChapterIndex):
                UpdateChapterTitle();
                break;
            case nameof(NovelReaderViewModel.IsBookOpen):
                if (_viewModel?.IsBookOpen == false) CloseReaderSheets();
                UpdateSidePanel();
                UpdateLibraryLine();
                // Once it is visible: a hidden painting asks for no frames.
                Dispatcher.UIThread.Post(_viewModel?.IsBookOpen == false ? Library.WakeScene : ReaderScene.Wake, DispatcherPriority.Loaded);
                break;
            case nameof(NovelReaderViewModel.ShowNamesPanel):
                UpdateSidePanel();
                break;
            case nameof(NovelReaderViewModel.HoverHighlight) or nameof(NovelReaderViewModel.GrammarColors):
                LoadWordClasses();
                break;
            case nameof(NovelReaderViewModel.FontSize) or nameof(NovelReaderViewModel.LineSpacing) or nameof(NovelReaderViewModel.Mode)
                or nameof(NovelReaderViewModel.ShowChinese):
                Text.Rewrapped();
                break;
            case nameof(NovelReaderViewModel.NeedsDictionaries):
                UpdateLibraryLine();
                break;
        }
    }

    private void OnReportsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TranslationReportsViewModel.IsPanelOpen)) UpdateSidePanel();
    }

    private void OnBooksChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateLibraryLine();

    private void UpdateChapterTitle()
    {
        if (_viewModel is null) return;
        var index = _viewModel.ChapterIndex;
        ChapterTitle.Text = index >= 0 && index < _viewModel.Chapters.Count ? _viewModel.Chapters[index].Title : "";
    }

    /// <summary>The library's eyebrow: the tool, how many novels, and what reading aloud is doing.</summary>
    private void UpdateLibraryLine()
    {
        if (_viewModel is null) return;
        var count = _viewModel.Books.Count;
        var parts = new List<string> { "Novel Reader" };
        if (count > 0) parts.Add(count.ToString(CultureInfo.InvariantCulture) + " truyện");
        if (_viewModel.NeedsDictionaries) parts.Add("chưa có từ điển");
        LibraryLine.Text = string.Join(" · ", parts).ToUpper(CultureInfo.CurrentCulture);
    }

    /// <summary>The word classes load in the background while the grammar colours are on (once; about 0.15 s).</summary>
    private void LoadWordClasses()
    {
        if (_viewModel is { HoverHighlight: true, GrammarColors: true } && _host?.WordClasses is { IsReady: false } classes) _ = classes.LoadAsync();
    }

    private void Menu_Click(object? sender, RoutedEventArgs e) => _host?.OpenMenu?.Invoke(this);

    private void Settings_Click(object? sender, RoutedEventArgs e) => OpenSettings();

    // ---- Keys ---------------------------------------------------------------------------------------------------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _viewModel is not { IsBookOpen: true } vm) return;
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox or ComboBox or ComboBoxItem or Slider) return;
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var none = e.KeyModifiers == KeyModifiers.None;
        switch (e.Key)
        {
            case Key.Space when none:
                vm.PlayPauseCommand.Execute(null);
                break;
            case Key.Left when alt:
                vm.PreviousSentenceCommand.Execute(null);
                break;
            case Key.Right when alt:
                vm.NextSentenceCommand.Execute(null);
                break;
            case Key.Up when alt:
                vm.PreviousParagraphCommand.Execute(null);
                break;
            case Key.Down when alt:
                vm.NextParagraphCommand.Execute(null);
                break;
            case Key.Left when none:
                vm.PreviousChapterCommand.Execute(null);
                break;
            case Key.Right when none:
                vm.NextChapterCommand.Execute(null);
                break;
            case Key.OemPlus or Key.Add when ctrl:
                vm.ZoomInCommand.Execute(null);
                break;
            case Key.OemMinus or Key.Subtract when ctrl:
                vm.ZoomOutCommand.Execute(null);
                break;
            case Key.D0 or Key.NumPad0 when ctrl:
                vm.ResetZoomCommand.Execute(null);
                break;
            case Key.OemOpenBrackets when none:
                vm.SlowerCommand.Execute(null);
                break;
            case Key.OemCloseBrackets when none:
                vm.FasterCommand.Execute(null);
                break;
            case Key.PageUp or Key.PageDown or Key.Up or Key.Down or Key.Home or Key.End when !alt:
                // Scrolling keys: the reader looks elsewhere, the text stops following the voice.
                vm.StopFollowing();
                return;
            default:
                return;
        }
        e.Handled = true;
    }
}

/// <summary>The glass sheet's question as Novel Reader asks it.</summary>
internal sealed class Dialogs(Func<string, string, string, Task<bool>> confirm) : Helm.Tools.NovelReader.Host.IDialogService
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText) => confirm(title, message, confirmText);
}
