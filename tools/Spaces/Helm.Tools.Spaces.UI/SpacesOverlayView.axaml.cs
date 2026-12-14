using Avalonia.Controls;
using Avalonia.Input;

namespace Helm.Tools.Spaces;

/// <summary>The floating overlay (see the XAML): the deck magnifies around the pointer, and rests when it leaves.</summary>
public partial class SpacesOverlayView : UserControl
{
    public SpacesOverlayView() : this(SpacesDemo.Overlay(OverlayMode.Idle))
    {
    }

    public SpacesOverlayView(SpacesOverlayModel model, bool followPointer = true)
    {
        DataContext = model;
        InitializeComponent();
        if (!followPointer) return;
        DeckArea.PointerMoved += (_, e) => model.PointerAt(e.GetPosition(Deck).Y);
        DeckArea.PointerExited += (_, _) => model.PointerAt(null);
    }
}
