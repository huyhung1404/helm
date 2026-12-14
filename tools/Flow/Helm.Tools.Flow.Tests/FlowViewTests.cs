using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Helm.Tools.Flow.Tests;

/// <summary>The page on Avalonia's headless platform: what shows, adding by hand, and how fast a big flow opens and scrolls.</summary>
public sealed class FlowViewTests(ITestOutputHelper output)
{
    private static (Window Window, FlowView View, FlowViewModel Model) Show(FlowDemoStage stage, double width = 1280, double height = 860)
    {
        var model = FlowDemo.Model(stage);
        var view = new FlowView(model);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Settle();
        return (window, view, model);
    }

    private static void Settle()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static bool Says(Control root, string text) =>
        root.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);

    [AvaloniaFact]
    public void A_flow_opens_on_Now_beside_its_waterfall()
    {
        var (window, view, model) = Show(FlowDemoStage.Story);

        Assert.Equal("Tìm ghi chú theo ý nghĩa", model.Title);
        Assert.True(Find<ScrollViewer>(view, "NowPart").IsEffectivelyVisible);
        Assert.True(Find<Border>(view, "WaterfallPart").IsEffectivelyVisible);
        Assert.True(Says(view, "2 MỤC MỚI TỪ LẦN XEM TRƯỚC"));
        Assert.True(Says(view, "NHÁNH ĐANG CHẠY"));
        // Main first, then the most recently written branch: the reopened one.
        Assert.Equal(["Nhánh chính", "Đồng bộ chỉ mục", "Model nhỏ chạy trên máy"], model.NowBranches.Select(b => b.Name));
        var canvas = Find<WaterfallCanvas>(view, "Waterfall");
        Assert.Equal(model.Flow!.Nodes.Count, canvas.Layout.Rows.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void On_a_phone_Now_and_the_waterfall_take_turns()
    {
        var (window, view, _) = Show(FlowDemoStage.Story, width: 390);

        Assert.Contains("narrow", view.Classes);
        Assert.True(Find<ScrollViewer>(view, "NowPart").IsEffectivelyVisible);
        Assert.False(Find<Border>(view, "WaterfallPart").IsVisible);
        Find<RadioButton>(view, "WaterfallTab").IsChecked = true;
        Settle();
        Assert.False(Find<ScrollViewer>(view, "NowPart").IsVisible);
        Assert.True(Find<Border>(view, "WaterfallPart").IsEffectivelyVisible);
        Assert.True(Find<WaterfallCanvas>(view, "Waterfall").Compact);
        window.Close();
    }

    [AvaloniaFact]
    public void Adding_by_hand_goes_to_the_end_of_the_chosen_branch()
    {
        var (window, _, model) = Show(FlowDemoStage.Story);
        var side = model.LiveBranches.First(b => b.Name == "Model nhỏ chạy trên máy");

        model.PickKindCommand.Execute(model.Kinds.First(k => k.Kind == FlowKind.Idea));
        model.NewBranch = side;
        model.NewText = "Quantise the model to 8 bits";
        model.AddCommand.Execute(null);
        Settle();

        var added = model.Flow!.Nodes[^1];
        Assert.Equal("Quantise the model to 8 bits", added.Title);
        Assert.Equal(FlowKind.Idea, added.Kind);
        Assert.Equal(side.Branch.Id, added.Branch);
        Assert.Equal("", model.NewText);
        window.Close();
    }

    [AvaloniaFact]
    public void The_skeleton_and_filters_change_what_the_waterfall_shows()
    {
        var (window, _, model) = Show(FlowDemoStage.Story);
        var all = model.Layout.Rows.Count;

        model.IsSkeleton = true;
        Assert.InRange(model.Layout.Rows.Count, 2, all - 1);
        model.IsSkeleton = false;
        model.SetFilter(FlowFilter.Decisions);
        Assert.All(model.Layout.Rows.Skip(1), r => Assert.Equal(FlowKind.Decision, r.Node.Kind));
        model.SetFilter(FlowFilter.Decisions);
        Assert.Equal(all, model.Layout.Rows.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void One_show_choice_stands_for_the_level_and_the_filters()
    {
        var (window, _, model) = Show(FlowDemoStage.Story);
        var all = model.Layout.Rows.Count;

        model.SetShow("skeleton");
        Assert.Equal(("skeleton", "Bộ khung"), (model.ShowKey, model.ShowLabel));
        Assert.InRange(model.Layout.Rows.Count, 2, all - 1);
        model.SetShow("dropped");
        Assert.Equal((FlowFilter.Dropped, FlowLevel.Full), (model.Filter, model.Level));
        model.SetShow("all");
        Assert.Equal(all, model.Layout.Rows.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void Sample_data_fills_a_first_run_with_flows_in_progress_and_done()
    {
        var store = new FlowStore(new MemoryFlowLog());
        var log = new MemoryFlowLog();
        var seeded = new FlowStore(log);
        var model = new FlowViewModel(seeded, new MemoryFlowSeen(), a => a(), () => FlowDemo.SeedInto(log));
        Assert.True(model.HasNoFlows);
        Assert.True(model.CanSeed);
        Assert.False(new FlowViewModel(store, new MemoryFlowSeen(), a => a()).CanSeed);

        model.SeedCommand.Execute(null);

        Assert.Equal(4, model.Flows.Count);
        Assert.True(model.Flows[^1].IsDone);
        Assert.All(seeded.Book.Flows.SelectMany(f => f.Nodes), n => Assert.True(n.At <= DateTimeOffset.Now));
        Assert.False(model.IsDone);
    }

    [AvaloniaFact]
    public void Search_finds_without_accents_and_steps_through_matches()
    {
        var (window, _, model) = Show(FlowDemoStage.Story);

        model.Query = "ocr";
        Assert.Equal(3, model.Hits.Count);
        Assert.Equal("1/3", model.SearchLine);
        model.NextHitCommand.Execute(null);
        Assert.Equal("2/3", model.SearchLine);
        Assert.Equal(model.Hits[1].Id, model.FocusNode);
        model.Query = "chi muc"; // Vietnamese typed without its marks still finds "chỉ mục"
        Assert.NotEmpty(model.Hits);
        Assert.All(model.Hits, n => Assert.Contains("chỉ mục", $"{n.Title} {n.Body}"));
        window.Close();
    }

    [AvaloniaFact]
    public void A_first_flow_written_elsewhere_opens_by_itself()
    {
        var (window, _, model) = Show(FlowDemoStage.FirstRun);
        Assert.True(model.HasNoFlows);

        // Claude starts one over MCP while the page is open.
        model.Store.CreateFlow("Pick a backup plan", by: FlowAuthor.Claude);
        Settle();

        Assert.True(model.HasFlow);
        Assert.Equal("Pick a backup plan", model.Title);
        window.Close();
    }

    [AvaloniaFact]
    public void A_thousand_nodes_open_and_scroll_without_building_a_control_per_node()
    {
        var model = FlowDemo.Model(FlowDemoStage.Big);
        // From the page being made to its first frame on screen (the flow itself is already in the store).
        var watch = Stopwatch.StartNew();
        var view = new FlowView(model);
        var window = new Window { Width = 1280, Height = 860, Content = view };
        window.Show();
        Settle();
        window.CaptureRenderedFrame();
        var open = watch.Elapsed;

        Assert.True(model.Flow!.Nodes.Count >= 1000);
        // One drawn control for the whole waterfall, not one per node.
        var scroller = Find<ScrollViewer>(view, "WaterfallScroller");
        Assert.True(scroller.GetVisualDescendants().Count() < 40);

        // Scroll the whole way, a screen at a time, drawing every frame.
        var frames = new List<double>();
        var step = Math.Max(200, scroller.Viewport.Height);
        for (var y = 0.0; y < scroller.Extent.Height; y += step)
        {
            var frame = Stopwatch.StartNew();
            scroller.Offset = new Vector(0, y);
            Settle();
            window.CaptureRenderedFrame();
            frames.Add(frame.Elapsed.TotalMilliseconds);
        }
        frames.Sort();
        var median = frames[frames.Count / 2];
        var worst = frames[^1];
        output.WriteLine($"1,000 nodes: open {open.TotalMilliseconds:0} ms; {frames.Count} frames scrolling, median {median:0.0} ms, worst {worst:0.0} ms");

        // Headless rendering on a CI runner is slow, and slower still while the other test projects run beside it (the
        // first open also loads and compiles the view): these bounds catch a control per node (tens of times slower),
        // not a busy machine. The count of drawn controls above is the real check.
        Assert.True(open < TimeSpan.FromSeconds(10), $"open took {open.TotalMilliseconds:0} ms");
        Assert.True(median < 150, $"median frame {median:0.0} ms");
        window.Close();
    }
}
