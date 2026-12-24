using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;
using Helm.Gallery;
using Helm.Tools.NovelReader.Demo;
using Helm.Tools.NovelReader;
using Helm.Tools.NovelReader.Conversion;
using Helm.Tools.NovelReader.Ui;
using Helm.Tools.NovelReader.Ui.Ink;

namespace Helm.Ui.Tests;

/// <summary>The shared Novel Reader page (Helm.Tools.NovelReader.UI) with its real view model over the Gallery's library.</summary>
public sealed class NovelReaderViewTests
{

    /// <summary>
    /// Closes the sheets an earlier test left open. Done here, not in a Dispose: the headless runner sets up a fresh
    /// application to dispose a test class, and that set-up sometimes fails on the render loop's thread (CI, 14/12).
    /// </summary>
    public NovelReaderViewTests()
    {
        while (Sheet.CloseTopmost()) { }
    }

    private async Task<(Window Window, NovelReaderView View, NovelReaderViewModel Vm)> Show(NovelStage stage, double width = 1200)
    {
        var window = new Window { Width = width, Height = 860 };
        var (view, vm) = await NovelDemo.CreateAsync(stage, window);
        await view.Activation;
        await Settle();
        return (window, view, vm);
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 30; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    /// <summary>What is on screen, the page and the sheets over it.</summary>
    private static List<T> Shown<T>(Window window) where T : Control =>
        window.GetVisualDescendants().Concat(OverlayLayer.GetOverlayLayer(window)?.GetVisualDescendants() ?? [])
            .OfType<T>().Where(c => c.IsEffectivelyVisible).Distinct().ToList();

    private static bool Says(Window window, string text) => Shown<TextBlock>(window).Any(t => t.Text == text);

    [AvaloniaFact]
    public async Task The_novel_read_last_opens_converted_with_its_names_in_colour()
    {
        var (window, _, vm) = await Show(NovelStage.Reading);

        Assert.True(vm.IsBookOpen);
        Assert.Equal("Sơn môn dạ vũ", vm.BookTitle);
        var text = Shown<SegmentText>(window).Select(t => t.Line?.Text ?? "").ToList();
        Assert.Contains(text, t => t.StartsWith("Lâm Uyển đứng ở sơn môn", StringComparison.Ordinal));
        // Where reading stopped is marked.
        Assert.True(Says(window, "Đọc tiếp từ đây"));
    }

    [AvaloniaFact]
    public async Task First_run_shows_the_steps_and_asks_for_the_dictionaries_first_when_there_are_none()
    {
        var (window, _, _) = await Show(NovelStage.NoDictionaries);
        Assert.True(Says(window, "BẮT ĐẦU TỪ ĐÂY"));
        Assert.True(Says(window, "Lấy từ điển"));
        Assert.True(Says(window, "Tải từ điển"));
        // The library's own card does not ask a second time.
        Assert.False(Says(window, "TRƯỚC HẾT LÀ TỪ ĐIỂN"));
        window.Close();

        (window, _, _) = await Show(NovelStage.FirstRun);
        Assert.True(Says(window, "Thêm truyện đầu tiên"));
    }

    [AvaloniaFact]
    public async Task The_library_shows_a_card_per_novel_and_Edit_opens_its_sheet()
    {
        var (window, view, vm) = await Show(NovelStage.Library);
        Assert.False(vm.IsBookOpen);
        Assert.Equal(4, vm.Books.Count);
        Assert.True(Says(window, "Tủ sách"));

        var card = vm.Books.First(b => b.HasSource);
        view.OpenBook(card);
        await Settle();
        Assert.True(card.IsRenaming);
        Assert.True(Says(window, "Nguồn web"));
        Sheet.CloseTopmost();
        await Settle();
        // Closed without Save: the drafts are dropped.
        Assert.False(card.IsRenaming);
        Assert.False(card.IsEditingSource);
    }

    [AvaloniaFact]
    public async Task The_novel_read_last_stands_on_top_and_Continue_opens_it()
    {
        var (window, view, vm) = await Show(NovelStage.Library);
        var card = vm.ContinueCard!;
        Assert.Equal("Kiếm lai", card.Title);
        Assert.Equal("Chương 1 / 1", card.Place);
        Assert.Equal("50 %", card.ReadPercent);
        Assert.True(Says(window, "ĐỌC TIẾP"));

        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ContinueButton");
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle();
        Assert.True(vm.IsBookOpen);
        Assert.Equal("Kiếm lai", vm.BookTitle);
    }

    /// <summary>The page as a picture, taller than a screen, when HELM_NOVEL_SHOTS names a folder.</summary>
    private static async Task Shoot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("HELM_NOVEL_SHOTS") is not { Length: > 0 } folder) return;
        window.Height = 1240;
        await Settle();
        Directory.CreateDirectory(folder);
        window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public async Task Adding_a_novel_shows_its_book_and_the_painted_head_ends_above_the_text()
    {
        var (window, view, vm) = await Show(NovelStage.Adding);
        var cover = view.GetVisualDescendants().OfType<BookCover>().Single(c => c.Name == "AddCover");
        Assert.True(cover.IsEffectivelyVisible);
        var painting = cover.BookId;
        vm.AddTitle = "Another title";
        await Settle();
        Assert.Equal(("Another title", painting), (cover.Title, cover.BookId));
        await Shoot(window, "adding");
        window.Close();

        (window, view, _) = await Show(NovelStage.Reading);
        double Edge(string name, bool bottom)
        {
            var part = view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            return part.TranslatePoint(new Point(0, bottom ? part.Bounds.Height : 0), view)!.Value.Y;
        }
        Assert.True(Edge("ReaderBand", bottom: true) <= Edge("Text", bottom: false));
        Assert.True(Edge("ChapterButton", bottom: true) < Edge("ReaderBand", bottom: true));
        // The text keeps Helm's own colours.
        var text = view.GetVisualDescendants().OfType<NovelTextView>().Single();
        Assert.True(text.TryFindResource("HelmEyebrow", text.ActualThemeVariant, out var plain));
        var head = view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "ReaderHead");
        Assert.True(head.TryFindResource("HelmEyebrow", head.ActualThemeVariant, out var gold));
        Assert.NotEqual(((Avalonia.Media.ISolidColorBrush)plain!).Color, ((Avalonia.Media.ISolidColorBrush)gold!).Color);
        await Shoot(window, "reading");
    }

    [AvaloniaFact]
    public async Task Every_novel_stands_on_the_shelf_two_by_two_on_a_phone()
    {
        var (window, view, vm) = await Show(NovelStage.Library);
        var shelf = view.GetVisualDescendants().OfType<ShelfPanel>().Single();
        Assert.Equal(4, shelf.Children.Count);
        Assert.True(shelf.Columns >= 4);
        Assert.Single(shelf.Boards);
        await Shoot(window, "library");
        // The covers end on the board.
        var cover = shelf.GetVisualDescendants().OfType<BookCover>().First();
        Assert.Equal(shelf.Boards[0], cover.TranslatePoint(new Avalonia.Point(0, cover.Bounds.Height), shelf)!.Value.Y, 0.6);
        // Three new chapters found on the web: on the book of the one novel that has a page there.
        // What can be done with a book lies on its cover.
        var edit = shelf.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("plate") && b.IsEffectivelyVisible);
        var at = edit.TranslatePoint(new Point(edit.Bounds.Width, edit.Bounds.Height), cover)!.Value;
        Assert.True(new Rect(cover.Bounds.Size).Contains(at));
        Assert.Equal(["3 mới"], vm.Books.Where(b => b.HasNewChapters).Select(b => b.NewChaptersLabel));
        Assert.True(Says(window, "3 mới"));
        window.Close();

        (_, view, _) = await Show(NovelStage.LibraryPhone, width: 390);
        shelf = view.GetVisualDescendants().OfType<ShelfPanel>().Single();
        Assert.Equal(2, shelf.Columns);
        Assert.Equal(2, shelf.Boards.Count);
        await Shoot(TopLevel.GetTopLevel(view) as Window ?? window, "library-phone");
        Assert.True(view.GetVisualDescendants().OfType<InkScene>().Single(s => s.IsEffectivelyVisible).Stacked);
    }

    [AvaloniaFact]
    public async Task The_end_of_a_chapter_leads_on_to_the_next_one()
    {
        var (window, view, vm) = await Show(NovelStage.Reading);
        Assert.Equal("Chương 2 hắc y nhân", vm.NextChapterTitle);
        var next = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "NextChapterButton");
        Assert.True(next.IsEffectivelyVisible);
        next.Command!.Execute(null);
        await Settle();
        Assert.Equal(1, vm.ChapterIndex);
        Assert.Equal("Chương 3 rừng trúc", vm.NextChapterTitle);
        Assert.False(Says(window, "Tạm hết."));
    }

    [AvaloniaFact]
    public async Task Names_sit_beside_the_text_on_a_wide_screen_and_in_a_sheet_on_a_phone()
    {
        var (window, view, vm) = await Show(NovelStage.Reading);
        view.OpenNames();
        await Settle();
        Assert.True(vm.ShowNamesPanel);
        var panel = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SidePanel");
        Assert.True(panel.IsVisible);
        Assert.Contains(panel.GetVisualDescendants(), v => v is NovelNamesView);
        view.OpenNames();
        await Settle();
        Assert.False(panel.IsVisible);
        window.Close();

        (window, view, vm) = await Show(NovelStage.Reading, width: 390);
        Assert.Contains("narrow", view.Classes);
        view.OpenNames();
        await Settle();
        panel = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SidePanel");
        Assert.False(panel.IsVisible);
        Assert.Contains(OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants(), v => v is NovelNamesView);
        Sheet.CloseTopmost();
        await Settle();
        Assert.False(vm.ShowNamesPanel);
    }

    [AvaloniaFact]
    public async Task A_tapped_word_opens_its_sheet_and_closing_the_sheet_closes_the_word()
    {
        var (_, view, vm) = await Show(NovelStage.Reading);
        var paragraph = vm.Paragraphs.First(p => p.Line?.Segments.Any(s => s.Kind == SegmentKind.Name) == true);
        vm.OpenWord(paragraph, paragraph.Line!.Segments.First(s => s.Kind == SegmentKind.Name));
        await Settle();
        Assert.True(view.WordSheet?.IsOpen);

        view.WordSheet!.Close();
        await Settle();
        Assert.False(vm.Editor.IsOpen);

        // Closed by the view model (Read from here): the sheet goes too.
        vm.OpenWord(paragraph, paragraph.Line!.Segments.First(s => s.Kind == SegmentKind.Name));
        await Settle();
        vm.Editor.CloseCommand.Execute(null);
        await Settle();
        Assert.Null(view.WordSheet);
    }

    [AvaloniaFact]
    public async Task A_held_sentence_shows_in_a_sheet_with_its_word_for_Vocabulary()
    {
        var (window, view, _) = await Show(NovelStage.Sentence);
        await Settle();
        Assert.True(view.SentenceSheet?.IsOpen);
        Assert.True(Says(window, "CÂU NÀY"));
        Assert.True(Says(window, "THÊM TỪ TRONG CÂU"));
        Assert.False(Says(window, "DỊCH TỰ NHIÊN"));
        Assert.Single(Shown<ToggleButton>(window), b => b.Classes.Contains("chip"));
    }

    [AvaloniaFact]
    public async Task Sheets_questions_and_the_side_panel_wear_the_tools_own_colours()
    {
        var (window, view, _) = await Show(NovelStage.Settings);
        Border Card() => OverlayLayer.GetOverlayLayer(window)!.GetVisualDescendants().OfType<Border>().Last(b => b.Classes.Contains("sheet"));
        static Avalonia.Media.Color Of(Avalonia.Media.IBrush? brush) => ((Avalonia.Media.ISolidColorBrush)brush!).Color;
        var paper = Of(Card().Background);
        // The picture is cut to the card's round corners (they come from the theme, after the sheet is dressed).
        var picture = Card().GetVisualDescendants().OfType<InkFrame>().Single().GetVisualAncestors().OfType<Border>().First();
        Assert.True(picture.ClipToBounds);
        Assert.Equal((26.0, 25.0), (Card().CornerRadius.TopLeft, picture.CornerRadius.TopLeft));
        // A switch that is on follows the sheet, not the page behind it.
        var toggle = Card().GetVisualDescendants().OfType<ToggleSwitch>().First();
        toggle.IsChecked = true;
        await Settle();
        Assert.True(Card().TryFindResource("HelmEyebrow", Card().ActualThemeVariant, out var accent));
        var track = toggle.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SwitchKnobBounds");
        Assert.Equal(Of((Avalonia.Media.IBrush)accent!), Of(track.Background));
        Sheet.CloseTopmost();

        var answer = new GlassDialogs(() => view).ConfirmAsync("Plain", "", "OK");
        await Settle();
        Assert.NotEqual(paper, Of(Card().Background));
        InkSheet.DressLast(view);
        await Settle();
        Assert.Equal(paper, Of(Card().Background));
        Sheet.CloseTopmost();
        Assert.False(await answer);
        window.Close();

        (window, view, _) = await Show(NovelStage.Names);
        var side = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SidePanel");
        Assert.Equal(paper, Of(side.Background));
        Assert.Contains(side.GetVisualDescendants(), v => v is InkScene);
    }

    [AvaloniaFact]
    public async Task Keys_play_change_the_speed_and_the_text_size_but_not_while_typing()
    {
        var (_, view, vm) = await Show(NovelStage.Reading);
        var speed = vm.SpeechRate;
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.OemCloseBrackets });
        Assert.Equal(speed + 0.1, vm.SpeechRate, 3);
        var size = vm.FontSize;
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.OemPlus, KeyModifiers = KeyModifiers.Control });
        Assert.Equal(size + 1, vm.FontSize);
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space });
        await Settle();
        Assert.True(vm.IsSpeaking);
    }

    [AvaloniaFact]
    public async Task The_settings_sheet_has_only_what_the_platform_has_and_no_on_off_switch()
    {
        var (window, _, _) = await Show(NovelStage.Settings);
        // The tool is turned on and off in General → Tools, as every package.
        Assert.False(Says(window, "Novel Reader is on"));
        Assert.True(Says(window, "Số chương tải cùng lúc"));
        Assert.False(Says(window, "Khi tắt màn hình"));
        Assert.False(Says(window, "Novel Lens"));
        Sheet.CloseTopmost();
        window.Close();

        (window, _, _) = await Show(NovelStage.SettingsPhone, width: 390);
        Assert.True(Says(window, "Khi tắt màn hình"));
        Assert.True(Says(window, "Novel Lens"));
        Assert.False(Says(window, "Số chương tải cùng lúc"));
        Assert.False(Says(window, "Làm nổi đoạn dưới con trỏ"));
    }
}
