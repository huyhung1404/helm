using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Helm.Tools.Deploy.Tests;

/// <summary>The Deploy tool's page: the port, the rows and what the buttons do.</summary>
public sealed class DeployPageTests
{
    private static (Window Window, DeployView View, DeployViewModel Model) Show(DeployDemoStage stage, double width = 1000)
    {
        var model = DeployDemo.Page(stage);
        var view = new DeployView(model);
        var window = new Window { Content = view, Width = width, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, model);
    }

    [AvaloniaFact]
    public void Ships_stand_where_their_release_is()
    {
        var ships = DeployDemo.Batch(DeployDemoStage.Running).Items.Select(Voyage.Of).ToList();
        Assert.Equal(("Helm", "v0.112.0", VoyageState.Sailing), (ships[0].Name, ships[0].Version, ships[0].State));
        Assert.InRange(ships[0].Way, 0.25, 0.5);
        Assert.Equal((0, VoyageState.Docked), (ships[1].Way, ships[1].State));
        Assert.Equal(("Keyboard", "0.1.4 → stable", 1, VoyageState.Live), (ships[2].Name, ships[2].Version, ships[2].Way, ships[2].State));
        var problem = DeployDemo.Batch(DeployDemoStage.Problem).Items.Select(Voyage.Of).ToList();
        Assert.Equal([VoyageState.Slow, VoyageState.Failed, VoyageState.Live], problem.Select(s => s.State));
    }

    [Fact]
    public void A_name_of_two_words_keeps_both_and_a_promotion_keeps_its_tools_colour()
    {
        var ship = Voyage.Of(new ItemProgress("claude-env", "Env Switch 0.1.0", ItemKind.Tool, ItemStage.Queued, 0, 9, null, null));
        Assert.Equal(("Env Switch", "0.1.0"), (ship.Name, ship.Version));
        Assert.Equal(Voyage.ColourOf("keyboard"), Voyage.ColourOf("keyboard:stable"));
    }

    [AvaloniaFact]
    public void Leaving_a_release_out_takes_its_ship_from_the_dock()
    {
        var (window, view, model) = Show(DeployDemoStage.Next);
        var scene = view.GetVisualDescendants().OfType<PortScene>().Single(s => s.IsEffectivelyVisible);
        Assert.Equal(4, scene.Items!.Count);
        model.Candidates[1].IsSelected = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["helm", "review", "keyboard:stable"], scene.Items!.Select(i => i.Key));
        Assert.Equal("3 tàu ở bến", model.DockTitle);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1000)]
    [InlineData(390)]
    public void The_next_batch_is_one_list_a_row_under_the_other(double width)
    {
        var (window, view, model) = Show(DeployDemoStage.Next, width);
        var rows = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("ticket"))
            .Select(b => new Rect(b.TranslatePoint(default, view)!.Value, b.Bounds.Size)).ToList();
        Assert.Equal(model.Candidates.Count, rows.Count);
        Assert.All(rows, r => Assert.Equal((rows[0].X, rows[0].Width), (r.X, r.Width)));
        Assert.All(rows.Zip(rows.Skip(1)), p => Assert.True(p.Second.Y >= p.First.Bottom));
        window.Close();
    }

    [AvaloniaFact]
    public void Promote_picks_only_that_promotion_and_opens_the_batch()
    {
        var (window, view, model) = Show(DeployDemoStage.Next);
        view.FindControl<RadioButton>("VersionsTab")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Command == model.PromoteCommand);
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["keyboard:stable"], model.Candidates.Where(c => c.IsSelected).Select(c => c.Candidate.Key));
        Assert.True(view.FindControl<RadioButton>("BatchTab")!.IsChecked);
        Assert.True(model.IsBatchTab);
        window.Close();
    }

    [AvaloniaFact]
    public void An_update_keeps_the_rows_and_moves_them_on()
    {
        var (window, view, model) = Show(DeployDemoStage.Running);
        var rows = model.Running!.Rows.ToList();
        var tracks = view.GetVisualDescendants().OfType<StageTrack>().Where(t => t.IsEffectivelyVisible).ToList();
        model.Running.Update(DeployDemo.Batch(DeployDemoStage.Finished));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(rows, model.Running.Rows);
        Assert.Equal(3, tracks.Count);
        Assert.All(tracks, t => Assert.Equal((4.0, MeterTone.Done), (t.Position, t.Tone)));
        Assert.Equal("Đã ra hết", model.Running.Phase);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(DeployDemoStage.Running, false)]
    [InlineData(DeployDemoStage.Problem, false)]
    [InlineData(DeployDemoStage.Finished, false)]
    [InlineData(DeployDemoStage.Failed, true)]
    public void Running_again_is_offered_only_once_a_batch_is_over_with_a_failure(DeployDemoStage stage, bool offered)
    {
        var (window, view, model) = Show(stage);
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RerunButton");
        Assert.Equal(offered, button.IsEffectivelyVisible);
        Assert.Same(model.RerunCommand, button.Command);
        Assert.Equal(stage is DeployDemoStage.Running or DeployDemoStage.Problem, model.CountsLine.Contains("đang chạy"));
        Assert.Equal(stage is DeployDemoStage.Finished or DeployDemoStage.Failed, model.Running!.IsOver);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(390)]
    [InlineData(1000)]
    public void Nothing_runs_out_of_the_page(double width)
    {
        foreach (var stage in new[] { DeployDemoStage.Next, DeployDemoStage.Running, DeployDemoStage.Failed, DeployDemoStage.Finished })
        {
            var (window, view, _) = Show(stage, width);
            foreach (var c in view.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBlock or Button or StageTrack))
            {
                var at = c.TranslatePoint(default, view)!.Value;
                Assert.True(at.X >= 0 && at.X + c.Bounds.Width <= width + 0.5, $"{c.GetType().Name} '{(c as TextBlock)?.Text}' ends at {at.X + c.Bounds.Width}");
            }
            window.Close();
        }
    }
}
