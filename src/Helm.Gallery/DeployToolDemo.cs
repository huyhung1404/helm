using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Helm.Core.Ui;
using Helm.Tools.Deploy;

namespace Helm.Gallery;

/// <summary>The Deploy tool's page on a tab, and its floating bar where it sits on a screen (bottom right).</summary>
internal static class DeployToolDemo
{
    public static Control Page(DeployTab tab)
    {
        var model = Helm.Tools.Deploy.DeployDemo.Page(DeployDemoStage.Running);
        var view = new DeployView(model);
        view.AttachedToVisualTree += (_, _) =>
        {
            var name = tab == DeployTab.Versions ? "VersionsTab" : "HistoryTab";
            if (view.FindControl<RadioButton>(name) is { } radio) radio.IsChecked = true;
        };
        return view;
    }

    public static Control Overlay(DeployDemoStage stage, bool collapsed) => new Panel
    {
        Children =
        {
            new Backdrop(),
            new DeployOverlayView(Helm.Tools.Deploy.DeployDemo.Overlay(stage, collapsed))
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(24),
            },
        },
    };
}
