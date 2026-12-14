using Avalonia.Controls;
using Avalonia.Input;

namespace Helm.Tools.Spaces;

/// <summary>The floating overlay (see the XAML): the deck magnifies around the pointer, and rests when it leaves.</summary>
public partial class SpacesOverlayView : UserControl
{
    private PointerPressedEventArgs? _press;
    private bool _dragged;

    private void Close_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: DeckCard card } && DataContext is SpacesOverlayModel model) model.Close(card);
    }

    /// <summary>The overlay is being dragged: its window moves with the pointer (up and down the screen edge).</summary>
    public event EventHandler<PointerPressedEventArgs>? DragRequested;

    public SpacesOverlayView() : this(SpacesDemo.Overlay(OverlayMode.Idle))
    {
    }

    public SpacesOverlayView(SpacesOverlayModel model, bool followPointer = true)
    {
        DataContext = model;
        InitializeComponent();
        // A click (not a drag) on a card focuses its space.
        Deck.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || _dragged) return;
            for (var c = e.Source as Control; c is not null; c = c.Parent as Control)
            {
                if (c is Button) return; // the ✕ has its own click
                if (c is Canvas { Tag: DeckCard card }) { model.Activate(card); return; }
            }
        }, handledEventsToo: true);
        Deck.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _dragged = false;
            _press = e;
        }, handledEventsToo: true);
        Deck.AddHandler(PointerMovedEvent, (_, e) =>
        {
            // Pressed and moved a few pixels: the overlay is being moved, not clicked.
            if (_press is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (Math.Abs(e.GetPosition(this).Y - _press.GetPosition(this).Y) < 4) return;
            _dragged = true;
            var press = _press;
            _press = null;
            DragRequested?.Invoke(this, press);
        }, handledEventsToo: true);
        if (!followPointer) return;
        DeckArea.PointerMoved += (_, e) => model.PointerAt(e.GetPosition(Deck).Y);
        DeckArea.PointerExited += (_, _) => model.PointerAt(null);
    }
}
