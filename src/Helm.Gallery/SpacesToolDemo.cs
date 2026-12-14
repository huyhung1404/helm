using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Helm.Core.Ui;
using Helm.Tools.Spaces;

namespace Helm.Gallery;

/// <summary>The Spaces tool's page, its editor sheet, and its floating overlay where it sits on a screen (top left).</summary>
internal static class SpacesToolDemo
{
    public static Control Page(SpacesDemoStage stage) => new SpacesView(SpacesDemo.Page(stage));

    public static Control Editor()
    {
        var model = SpacesDemo.Page(SpacesDemoStage.Focused);
        var view = new SpacesView(model);
        view.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => view.OpenEditor(model.Spaces[0]), DispatcherPriority.Background);
        return view;
    }

    public static Control Settings()
    {
        var view = new SpacesView(SpacesDemo.Page(SpacesDemoStage.Focused));
        view.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(view.OpenSettings, DispatcherPriority.Background);
        return view;
    }

    public static Control SharedPicker()
    {
        var view = new SpacesView(SpacesDemo.Page(SpacesDemoStage.Focused));
        view.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(view.OpenSharedPicker, DispatcherPriority.Background);
        return view;
    }

    public static Control Overlay(OverlayMode mode) => new Panel
    {
        Children =
        {
            new Backdrop(),
            new SpacesOverlayView(SpacesDemo.Overlay(mode), followPointer: mode == OverlayMode.Idle)
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 60, 0, 0),
            },
        },
    };
}
