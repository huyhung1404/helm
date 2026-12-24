using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv.Tests;

public sealed class ClaudeEnvViewTests : IDisposable
{
    private Window? _open;

    /// <summary>Also after a failed test: a window left open would go on moving into the next one.</summary>
    public void Dispose() => _open?.Close();

    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("HELM_CLAUDE_ENV_SHOTS");

    private (Window Window, ClaudeEnvView View, ClaudeEnvViewModel Model) Open(double width = 1000)
    {
        var model = new ClaudeEnvViewModel(new DemoClaudeEnvBackend());
        var view = new ClaudeEnvView(model);
        var window = new Window { Width = width, Height = 800, Content = view };
        _open = window;
        window.Show();
        Frames(12);
        return (window, view, model);
    }

    private static void Frames(int count, int wait = 2)
    {
        for (var i = 0; i < count; i++)
        {
            Thread.Sleep(wait);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Frames until <paramref name="done"/>, 15 s at most.</summary>
    private static void Until(Func<bool> done)
    {
        for (var until = DateTime.UtcNow.AddSeconds(15); !done() && DateTime.UtcNow < until;) Frames(1);
        Assert.True(done());
    }

    private static void Shot(Window window, string name)
    {
        if (ShotFolder is null) return;
        Directory.CreateDirectory(ShotFolder);
        window.CaptureRenderedFrame()?.Save(Path.Combine(ShotFolder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    private static T Find<T>(Visual root, Func<T, bool>? where = null) where T : Visual =>
        TopLevel.GetTopLevel(root)!.GetVisualDescendants().OfType<T>().First(where ?? (_ => true));

    private static Point On(Window window, Visual visual, Point at) => visual.TranslatePoint(at, window)!.Value;

    [AvaloniaFact]
    public void A_ship_dragged_to_a_planet_asks_to_switch_there_and_then_flies()
    {
        var (window, view, model) = Open();
        var map = Find<OrbitMap>(view);
        Frames(20);
        var project = model.Projects[0];
        var from = On(window, map, map.WhereIs(project.Folder!)!.Value);
        var to = On(window, map, map.WhereIsPlanet("home")!.Value);

        window.MouseMove(from);
        Frames(12);
        from = On(window, map, map.WhereIs(project.Folder!)!.Value);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        Frames(3);
        Shot(window, "1-dragging");
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        Frames(14);

        var sheet = Find<SwitchView>(view);
        var choice = (SwitchModel)sheet.DataContext!;
        Assert.Equal("home", choice.Chosen.Id);
        Assert.Equal("work", model.Backend.State.Projects[0].ProfileId);
        Shot(window, "2-sheet");

        var run = choice.RunAsync();
        Frames(1);
        Assert.Equal(WarpStage.Flying, choice.Stage);
        Frames(12);
        Shot(window, "3-warp");
        Until(() => run.IsCompleted);
        Assert.Equal(WarpStage.Landed, choice.Stage);
        Assert.Equal("home", model.Backend.State.Projects[0].ProfileId);
        Frames(8);
        Shot(window, "4-landed");
        window.Close();
    }

    [AvaloniaFact]
    public void The_scrollbar_of_a_long_group_does_not_cover_its_rows()
    {
        var (window, view, model) = Open();
        var demo = (DemoClaudeEnvBackend)model.Backend;
        var many = Enumerable.Range(1, 18).Select(i => new MemberState($@"C:\Project\Big\wt-{i}", $"wt-{i}", null, 0, false)).ToList();
        demo.State = demo.State with { Projects = [demo.State.Projects[0] with { ProfileId = null, Members = many }] };
        model.Refresh();
        view.OpenSwitch(model.Projects[0]);
        Frames(20);
        var box = Find<ComboBox>(view, b => b.Name == "ScopeBox");
        box.IsDropDownOpen = true;
        Frames(40, 8);
        Shot(window, "6-long-list");
        var rows = box.GetRealizedContainers().OfType<ComboBoxItem>().ToList();
        var bar = rows[0].FindAncestorOfType<ScrollViewer>()!.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
            .First(b => b.Orientation == Avalonia.Layout.Orientation.Vertical);
        Assert.True(bar.IsVisible);
        var card = rows[0].GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
        var root = (Visual)TopLevel.GetTopLevel(bar)!;
        var (right, left) = (card.TranslatePoint(new Point(card.Bounds.Width, 0), root)!.Value.X, bar.TranslatePoint(default, root)!.Value.X);
        Assert.True(right <= left, $"rows end at {right}, the bar starts at {left}");
        window.Close();
    }

    [AvaloniaFact]
    public void Projects_ticked_in_the_group_sheet_become_one_card()
    {
        var (window, view, model) = Open();
        view.OpenGroup();
        Frames(20);
        var sheet = Find<GroupView>(view);
        // The sheet wears the tool's own sky, not Helm's plain card.
        var sky = sheet.GetVisualAncestors().OfType<Panel>().First(p => p.Name == "Dressed").GetVisualDescendants().OfType<SkyView>().Single();
        // Cut to the card's round corners, which come from the theme after the sheet is dressed.
        Assert.Equal(25, sky.GetVisualAncestors().OfType<Border>().First().CornerRadius.TopLeft);
        sheet.SaveAsync().Wait(TestContext.Current.CancellationToken);
        Assert.True(Find<TextBlock>(sheet, t => t.Name == "Problem").IsVisible);

        Find<TextBox>(sheet, t => t.Name == "NameBox").Text = "Game";
        foreach (var name in new[] { "FishJam", "BeeSmooth" })
            Find<CheckBox>(sheet, c => c.DataContext is ProjectPick p && p.Name == name).IsChecked = true;
        sheet.SaveAsync().Wait(TestContext.Current.CancellationToken);
        Frames(20);
        var row = model.Projects[0];
        Assert.Equal(("Game", "FishJam, BeeSmooth", true), (row.Name, row.Line.Replace("BeeSmooth, FishJam", "FishJam, BeeSmooth"), row.IsMade));
        Assert.Single(model.Projects, p => p.IsMade);
        Assert.StartsWith("7 dự án", model.CountsLine);

        var choice = new SwitchModel(model.Backend, row, "home");
        Assert.Equal("Cả nhóm · 2 dự án", choice.Scopes[0].Text);
        window.Close();
    }

    [AvaloniaFact]
    public void A_project_that_changed_flies_over_the_map()
    {
        var (window, view, model) = Open();
        var map = Find<OrbitMap>(view);
        Frames(20);
        var before = map.WhereIs(model.Projects[0].Folder!)!.Value;
        _ = model.Backend.SwitchAsync(model.Projects[0].Folder, "home", RestartMode.None, _ => { }, CancellationToken.None);
        double Left() => Math.Abs(map.WhereIs(model.Projects[0].Folder!)!.Value.X - map.WhereIsPlanet("home")!.Value.X);
        Until(() => Left() < 330);
        Shot(window, "5-flight");
        Until(() => Left() < 130);
        Assert.True(Math.Abs(before.X - map.WhereIsPlanet("home")!.Value.X) > 130);
        window.Close();
    }

    [AvaloniaFact]
    public void A_tap_on_a_planet_shows_its_projects_only_and_a_second_tap_all()
    {
        var (window, view, model) = Open();
        var map = Find<OrbitMap>(view);
        Frames(10);
        var at = On(window, map, map.WhereIsPlanet("home")!.Value - new Point(0, 25));
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Assert.Equal(["BeeSmooth"], model.Projects.Select(p => p.Name));
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Assert.Equal(7, model.Projects.Count);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(390)]
    [InlineData(1000)]
    public void The_map_fits_its_page(double width)
    {
        var (window, view, model) = Open(width);
        var map = Find<OrbitMap>(view);
        Assert.All(model.Planets, p => Assert.InRange(map.WhereIsPlanet(p.Id)!.Value.X, 40, map.Bounds.Width - 40));
        Assert.Equal(width < 720 ? 2 : 1, model.Planets.Select(p => (int)(map.WhereIsPlanet(p.Id)!.Value.Y / 292)).Distinct().Count());
        window.Close();
        Frames(3);
        Assert.Equal(0, MotionClock.Running);
    }

    [AvaloniaFact]
    public void The_page_comes_to_rest_when_nobody_touches_it()
    {
        var (window, view, _) = Open();
        Find<OrbitMap>(view).RestSoon();
        Until(() => MotionClock.Running == 0);
        window.Close();
    }
}
