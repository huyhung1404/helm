using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;
using Helm.Gallery;

namespace Helm.Ui.Tests;

/// <summary>
/// A scrollbar never lies on what it scrolls. Helm's slim bar floats over the content's right edge, so every scrolling
/// list has to keep a lane free for it (<c>Padding="0,0,14,0"</c>); forgetting it has come back again and again, so every
/// page of the Gallery, its sheets included, is checked here at phone and PC width.
/// </summary>
public sealed class ScrollBarRoomTests
{
    public static TheoryData<string> Groups => [.. GalleryPage.All.Select(p => p.Group).Distinct()];

    [AvaloniaTheory]
    [MemberData(nameof(Groups))]
    public async Task No_scrollbar_lies_on_the_content(string group)
    {
        CloseSheets();
        var found = new List<string>();
        foreach (var page in GalleryPage.All.Where(p => p.Group == group))
            foreach (var width in (double[])[390, 1040])
            {
                var view = page.Create(new FakeModule("tool", "Tool"));
                var window = new Window { Width = width, Height = 800, Content = page.Framed ? new PageFrame(page.Title, view) : view };
                window.Show();
                for (var i = 0; i < 12; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }
                found.AddRange(Overlaps(window).Select(o => $"{page.Label} at {width}: {o}"));
                CloseSheets();
                window.Close();
            }
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found.Distinct()));
    }

    /// <summary>A few times, not until none is left: a question that must be answered stays open.</summary>
    private static void CloseSheets()
    {
        for (var i = 0; i < 5 && Sheet.CloseTopmost(); i++) { }
    }

    private static IEnumerable<string> Overlaps(Window window)
    {
        foreach (var bar in window.GetVisualDescendants().OfType<ScrollBar>().Where(b => b.Orientation == Avalonia.Layout.Orientation.Vertical && b.IsEffectivelyVisible && b.Maximum > 1))
        {
            if (bar.FindAncestorOfType<ScrollViewer>() is not { } viewer || Place(bar, window) is not { } lane) continue;
            // The bar draws 6 of its 10 pixels.
            lane = lane.Deflate(new Thickness(2.5, 0));
            var first = viewer.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault()?.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => c.IsEffectivelyVisible && Paints(c) && c.FindAncestorOfType<ScrollBar>() is null && Seen(c, viewer, window) is { } at && at.Intersects(lane));
            if (first is not null) yield return $"the bar of {Name(viewer)} lies on {Name(first)}";
        }
    }

    private static string Name(Control c)
    {
        var named = c.GetVisualAncestors().OfType<Control>().FirstOrDefault(a => !string.IsNullOrEmpty(a.Name) && !a.Name.StartsWith("PART_", StringComparison.Ordinal));
        return $"{c.GetType().Name} {c.Name} [{string.Join('.', c.Classes)}]{(c is TextBlock t ? $" “{t.Text}”" : "")} in {named?.GetType().Name} {named?.Name}, {c.FindAncestorOfType<UserControl>()?.GetType().Name}";
    }

    private static bool Paints(Control c) => c switch
    {
        TextBlock t => !string.IsNullOrWhiteSpace(t.Text),
        Border b => Shows(b.Background) || b.BorderThickness != default && Shows(b.BorderBrush),
        ContentPresenter p => Shows(p.Background) || p.BorderThickness != default && Shows(p.BorderBrush),
        _ => false,
    };

    private static bool Shows(IBrush? brush) => brush is not null && brush.Opacity > 0 && brush is not ISolidColorBrush { Color.A: 0 };

    private static Rect? Place(Visual v, Visual root) =>
        v.TransformToVisual(root) is { } to ? new Rect(v.Bounds.Size).TransformToAABB(to) : null;

    /// <summary>Where a control shows inside the scroller: cut to what clips it.</summary>
    private static Rect? Seen(Control c, Visual scroller, Visual root)
    {
        if (Place(c, root) is not { } at) return null;
        // A text block is as wide as its column; its words may not be.
        if (c is TextBlock { TextLayout: { } text }) at = at.WithWidth(Math.Min(at.Width, text.WidthIncludingTrailingWhitespace));
        foreach (var clip in c.GetVisualAncestors().TakeWhile(a => a != scroller).Where(a => a.ClipToBounds))
            if (Place(clip, root) is { } cut) at = at.Intersect(cut);
        return at.Width > 0 && at.Height > 0 ? at : null;
    }
}
