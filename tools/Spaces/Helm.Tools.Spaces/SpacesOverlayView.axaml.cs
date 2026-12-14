using Avalonia.Controls;
using Avalonia.Input;

namespace Helm.Tools.Spaces;

/// <summary>The floating overlay (see the XAML): the pointer on a card pulls it out, leaving the overlay tucks it back.</summary>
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
        Deck.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (FindCard(e.Source as Control) is { } card) model.PointAt(card);
        }, handledEventsToo: true);
        Root.PointerExited += (_, _) => model.PointAt(null);
    }

    private static DeckCard? FindCard(Control? c)
    {
        for (; c is not null; c = c.Parent as Control)
            if (c is Border { Tag: DeckCard card }) return card;
        return null;
    }
}
