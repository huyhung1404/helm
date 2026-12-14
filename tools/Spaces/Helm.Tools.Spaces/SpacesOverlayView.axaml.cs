using Avalonia.Controls;

namespace Helm.Tools.Spaces;

/// <summary>The floating overlay (see the XAML).</summary>
public partial class SpacesOverlayView : UserControl
{
    public SpacesOverlayView() : this(SpacesDemo.Overlay(OverlayMode.Compact))
    {
    }

    public SpacesOverlayView(SpacesOverlayModel model)
    {
        DataContext = model;
        InitializeComponent();
    }
}
