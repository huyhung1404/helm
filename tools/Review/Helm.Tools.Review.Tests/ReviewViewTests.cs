using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;

namespace Helm.Tools.Review.Tests;

public sealed class ReviewViewTests
{
    private static (Window Window, ReviewView View, ReviewViewModel Model) Show(ReviewDemoStage stage, double width = 1280)
    {
        var model = ReviewDemo.Model(stage);
        var view = new ReviewView(model);
        var window = new Window { Width = width, Height = 860, Content = view };
        window.Show();
        return (window, view, model);
    }

    [AvaloniaFact]
    public void Opens_the_waiting_item_with_its_tabs()
    {
        var (window, view, model) = Show(ReviewDemoStage.Report);
        Assert.Equal("fix", model.Current?.Id);
        var item = view.ItemView!;
        Assert.Equal(["Báo cáo", "Ảnh (4)"], item.FindControl<StackPanel>("TabBar")!.Children.OfType<RadioButton>().Select(r => (string)r.Content!));
        item.SelectTab("pictures");
        Assert.Equal("pictures", model.Current!.Tab);
        window.Close();
    }

    [AvaloniaFact]
    public void Answering_sends_every_question_together()
    {
        var (window, _, model) = Show(ReviewDemoStage.Report);
        var item = model.Current!;
        Assert.Equal(3, item.Questions.Count);
        Assert.Equal("Claude hỏi · 3", item.AskButton);
        Assert.False(item.SendCommand.CanExecute(null));

        // Every question with choices ends with "Khác"; its box shows only once it is picked, and needs words.
        var first = item.Questions[0];
        Assert.Equal(QuestionModel.OtherText, first.Choices[^1].Text);
        Assert.False(first.ShowNote);
        first.PickCommand.Execute(first.Choices[^1]);
        Assert.True(first.ShowNote);
        Assert.False(first.IsReady);
        first.Note = "chỉ commit, chưa build";
        item.Questions[1].PickCommand.Execute(item.Questions[1].Choices[1]);
        Assert.Equal("Còn 1 câu chưa trả lời", item.SendHint);
        Assert.False(item.SendCommand.CanExecute(null));
        // A question without choices is answered in words.
        Assert.True(item.Questions[2].ShowNote);
        item.Questions[2].Note = "em viết cheat gọi shipper";
        item.SendCommand.Execute(null);

        var answered = model.Current!;
        Assert.True(answered.IsAnswered);
        Assert.Equal("Đã trả lời", answered.AskButton);
        Assert.Equal(["chỉ commit, chưa build", "Trả về 0", "em viết cheat gọi shipper"], answered.Questions.Select(q => q.Answered));
        // The message Hùng pastes into the Claude session: one line per question.
        var prompt = model.PromptFor(answered.Id)!.Split('\n');
        Assert.StartsWith($"Review \"{answered.Item.Title}\"", prompt[0]);
        Assert.Equal(4, prompt.Length);
        Assert.EndsWith(": chỉ commit, chưa build", prompt[1]);
        Assert.EndsWith(": em viết cheat gọi shipper", prompt[3]);
        window.Close();
    }

    [AvaloniaFact]
    public void Shift_picks_a_range_and_ctrl_one_more_then_all_are_saved_or_closed_at_once()
    {
        var (window, _, model) = Show(ReviewDemoStage.Report);
        model.SelectProject("Helm");
        Assert.Equal(["plan"], model.Temp.Select(c => c.Id));
        Assert.Equal(["wallet"], model.Saved.Select(c => c.Id));

        // Shift from the open item (plan) to wallet: both.
        model.Check("wallet", range: true);
        Assert.Equal(["plan", "wallet"], model.CheckedIds);
        Assert.Equal(1, model.CheckedTemp);
        Assert.True(model.Temp[0].IsChecked && model.Temp[0].IsLit);
        // Ctrl on one picked: out again.
        model.Check("wallet", range: false);
        Assert.Equal(["plan"], model.CheckedIds);

        model.SaveCheckedCommand.Execute(null);
        Assert.False(model.HasChecked);
        Assert.Empty(model.Temp);
        Assert.Equal(["plan", "wallet"], model.Saved.Select(c => c.Id).Order());

        model.SelectProject("QDC_Android");
        model.Check("fix", range: false);
        model.Check("log", range: false);
        model.CloseChecked();
        Assert.DoesNotContain(model.Projects, p => p.Name == "QDC_Android");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sending_says_it_copied_only_when_no_session_waits(bool awaited)
    {
        var (window, view, model) = Show(ReviewDemoStage.Report);
        model.IsAwaited = _ => awaited;
        var notices = new List<string>();
        model.NoticeRequested += notices.Add;
        var item = model.Current!;
        foreach (var question in item.Questions)
        {
            if (question.HasChoices) question.PickCommand.Execute(question.Choices[0]);
            else question.Note = "ok";
        }
        view.ItemView!.OpenQuestions();
        window.UpdateLayout();
        var sheet = view.ItemView.GetVisualDescendants().OfType<AskSheetView>().Single();
        item.SendCommand.Execute(null);
        Assert.Equal(awaited ? 0 : 1, notices.Count);
        Assert.Equal(awaited, sheet.Copied is null);
        window.Close();
    }

    [AvaloniaFact]
    public void Sending_from_the_questions_copies_the_message_for_the_session()
    {
        var (window, view, model) = Show(ReviewDemoStage.Report);
        var item = model.Current!;
        foreach (var question in item.Questions)
        {
            if (question.HasChoices) question.PickCommand.Execute(question.Choices[0]);
            else question.Note = "ok";
        }
        view.ItemView!.OpenQuestions();
        window.UpdateLayout();
        var sheet = view.ItemView.GetVisualDescendants().OfType<AskSheetView>().Single();
        var send = sheet.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Gửi cho Claude");
        send.Command!.Execute(send.CommandParameter);
        Assert.True(model.Current!.IsAnswered);
        Assert.NotNull(sheet.Copied);
        Assert.Equal(model.PromptFor(item.Id), sheet.Copied);
        window.Close();
    }

    [AvaloniaFact]
    public void Enter_in_a_box_sends_and_shift_enter_does_not()
    {
        var (window, view, model) = Show(ReviewDemoStage.Report);
        var item = model.Current!;
        foreach (var question in item.Questions)
        {
            if (question.HasChoices) question.PickCommand.Execute(question.Choices[0]);
            else question.Note = "ok";
        }
        view.ItemView!.OpenQuestions();
        window.UpdateLayout();
        var sheet = view.ItemView.GetVisualDescendants().OfType<AskSheetView>().Single();
        var extra = sheet.GetVisualDescendants().OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == "Ghi chú thêm cho Claude");
        extra.Focus();
        item.ExtraNote = "nhớ chụp lại";

        window.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
        Assert.False(model.Current!.IsAnswered);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.True(model.Current!.IsAnswered);
        Assert.Equal("nhớ chụp lại", model.Current.AnsweredNote);
        window.Close();
    }

    [AvaloniaFact]
    public void Closing_a_temporary_item_asks_unless_told_not_to()
    {
        var (window, _, model) = Show(ReviewDemoStage.Report);
        var asked = false;
        var item = model.Current!;
        item.CloseAsked += () => asked = true;
        item.CloseCommand.Execute(null);
        Assert.True(asked);

        model.Delete("fix");
        model.AskBeforeClose = false;
        model.Open("log");
        model.Current!.CloseCommand.Execute(null);
        Assert.DoesNotContain(model.Temp, c => c.Id == "log");
        Assert.Null(model.Current);
        window.Close();
    }

    [AvaloniaFact]
    public void A_phone_shows_the_list_or_the_item()
    {
        var (window, view, _) = Show(ReviewDemoStage.Report, width: 390);
        Assert.Contains("narrow", view.Classes);
        Assert.False(view.FindControl<Grid>("ListPart")!.IsVisible);
        Assert.True(view.FindControl<ContentControl>("DetailPart")!.IsVisible);
        window.Close();
    }
}

public sealed class ReviewProjectTests
{
    [AvaloniaFact]
    public void Each_project_has_a_tab_and_lists_only_its_items()
    {
        var model = ReviewDemo.Model(ReviewDemoStage.Report);
        Assert.Equal(["QDC_Android · 1", "Helm · 1"], model.Projects.Select(p => p.Label));
        Assert.Equal("QDC_Android", model.Project);
        Assert.Equal(["fix", "log"], model.Temp.Select(c => c.Id));
        Assert.Empty(model.Saved);

        model.SelectProject("Helm");
        Assert.Equal(["plan"], model.Temp.Select(c => c.Id));
        Assert.Equal(["wallet"], model.Saved.Select(c => c.Id));
        Assert.Equal("plan", model.Current?.Id);

        // Opening an item of another project brings its tab.
        model.Open("log");
        Assert.Equal("QDC_Android", model.Project);
    }
}

public sealed class ReviewWindowTests
{
    [AvaloniaTheory]
    [InlineData(1500, true)]
    [InlineData(1000, false)]
    public void Waiting_questions_open_on_the_right_when_the_window_is_wide(double width, bool side)
    {
        var model = ReviewDemo.Model(ReviewDemoStage.Report);
        var view = new ReviewWindowView(model, model.Model("fix")!);
        var window = new Window { Width = width, Height = 860, Content = view };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var item = view.ItemView!;
        Assert.Equal(side, item.QuestionsOpen);
        Assert.Equal(side, item.QuestionsOnSide);
        // A look at it by eye: REVIEW_SHOT=<folder> saves the frame.
        if (Environment.GetEnvironmentVariable("REVIEW_SHOT") is { Length: > 0 } folder)
        {
            window.CaptureRenderedFrame()?.Save(Path.Combine(folder, $"review-window-{width}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            // …and with the questions scrolled to their end (the note box, Gửi).
            foreach (var scroll in item.GetVisualDescendants().OfType<AskSheetView>().SelectMany(s => s.GetVisualAncestors().OfType<ScrollViewer>().Take(1)))
                scroll.ScrollToEnd();
            window.UpdateLayout();
            window.CaptureRenderedFrame()?.Save(Path.Combine(folder, $"review-window-{width}-end.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        window.Close();
    }

    [AvaloniaFact]
    public void A_new_item_opens_where_chosen_and_its_window_follows_it()
    {
        var model = ReviewDemo.Model(ReviewDemoStage.Report);
        ItemModel? popped = null;
        model.WindowRequested += i => popped = i;

        model.Arrived("plan");
        Assert.Null(popped);
        Assert.Equal("plan", model.Current?.Id);

        model.OpenIn = ReviewOpenIn.Window;
        model.Arrived("fix");
        Assert.Equal("fix", popped?.Id);

        var view = new ReviewWindowView(model, popped!);
        var window = new Window { Width = 1000, Height = 800, Content = view };
        window.Show();
        var closed = false;
        view.CloseRequested += () => closed = true;

        // Answered elsewhere: the window shows it.
        var questions = popped!.Questions;
        foreach (var q in questions)
        {
            if (q.HasChoices) q.PickCommand.Execute(q.Choices[0]);
            else q.Note = "ok";
        }
        popped.SendCommand.Execute(null);
        Assert.True(view.ItemView!.Item.IsAnswered);

        model.Delete("fix");
        Assert.True(closed);
        window.Close();
    }
}

public sealed class ReviewReadingTests
{
    [AvaloniaFact]
    public void Questions_dock_under_the_report_and_text_size_follows_the_setting()
    {
        var model = ReviewDemo.Model(ReviewDemoStage.Report);
        var view = new ReviewView(model);
        var window = new Window { Width = 1280, Height = 860, Content = view };
        window.Show();

        var item = view.ItemView!;
        item.OpenQuestions();
        Assert.True(item.QuestionsOpen);
        // Docked, not a sheet: the report is still on the page beside it.
        Assert.NotNull(item.FindControl<ContentControl>("TabContent")!.Content);
        Assert.False(item.FindControl<Button>("AskButton")!.IsVisible);

        model.TextSize = 19;
        Assert.Equal(19, view.ItemView!.Item.Page.TextSize);
        window.Close();
    }
}
