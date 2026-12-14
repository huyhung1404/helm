using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace Helm.Tools.Spaces.Tests;

/// <summary>The floating overlay: tucked in at rest, out under the pointer, and steady while the pointer crosses it.</summary>
public sealed class SpacesOverlayTests
{
    private static (Window Window, SpacesOverlayModel Model) Show()
    {
        var model = SpacesDemo.Overlay(OverlayMode.Idle);
        var view = new SpacesOverlayView(model) { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Content = view, Width = 600, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, model);
    }

    private static void Move(Window window, double x, double y)
    {
        window.MouseMove(new Point(x, y), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void At_rest_only_the_pictures_show_and_the_pointer_brings_the_names_out()
    {
        var (window, model) = Show();
        Assert.Equal(OverlayMode.Idle, model.Mode);
        Assert.All(model.Cards, c => Assert.Equal(0, c.NameOpacity));

        Assert.True(model.Cards[0].Space.IsWindows); // "Windows" first, always
        Move(window, 20, SpacesOverlayModel.Top + 10);
        Assert.Equal(OverlayMode.Hover, model.Mode);
        Assert.All(model.Cards, c => Assert.Equal(1, c.NameOpacity));

        // The second card (QDC Android, Claude asks something) opens with its news.
        Move(window, 20, SpacesOverlayModel.Top + DeckCard.Small + SpacesOverlayModel.Gap + 10);
        Assert.Equal(1, model.Cards[1].NewsOpacity);
        window.Close();
    }

    [AvaloniaFact]
    public void Crossing_the_gap_between_two_cards_keeps_the_cards_out()
    {
        var (window, model) = Show();
        Move(window, 20, SpacesOverlayModel.Top + 10);
        Assert.Equal(OverlayMode.Hover, model.Mode);

        // Every height from the first card to the last, gaps included, well right of the tucked width.
        for (var y = SpacesOverlayModel.Top + 2; y < model.HotHeight - 2; y += 1)
        {
            Move(window, 120, y);
            Assert.True(model.Mode == OverlayMode.Hover, $"tucked back in at y={y}");
        }
        window.Close();
    }

    [AvaloniaFact]
    public void Leaving_the_overlay_tucks_the_cards_back_in()
    {
        var (window, model) = Show();
        Move(window, 20, SpacesOverlayModel.Top + 10);
        Move(window, 450, 300);
        Assert.Equal(OverlayMode.Idle, model.Mode);
        Assert.All(model.Cards, c => Assert.Equal(0, c.NameOpacity));
        window.Close();
    }

    [AvaloniaFact]
    public void The_room_never_changes_while_cards_open()
    {
        var (window, model) = Show();
        var view = (SpacesOverlayView)window.Content!;
        var before = view.Bounds.Size;
        Move(window, 20, SpacesOverlayModel.Top + 10);
        Move(window, 120, SpacesOverlayModel.Top + 80);
        Assert.Equal(before, view.Bounds.Size);
        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_the_card_in_front_again_leaves_focus()
    {
        var model = SpacesDemo.Overlay(OverlayMode.Idle);
        string? focused = null;
        var left = false;
        model.FocusRequested += id => focused = id;
        model.LeaveRequested += () => left = true;
        model.Activate(model.Cards.First(c => c.IsFocused));
        Assert.True(left);
        model.Activate(model.Cards.First(c => !c.IsFocused));
        Assert.NotNull(focused);
    }

    [AvaloniaFact]
    public void The_close_button_asks_once_then_closes_and_windows_has_none()
    {
        var model = SpacesDemo.Overlay(OverlayMode.Idle);
        string? closed = null;
        model.CloseRequested += id => closed = id;
        Assert.False(model.Cards[0].CanClose); // "Windows"

        var qdc = model.Cards.First(c => c.CanClose);
        model.Close(qdc);
        Assert.True(qdc.IsArmed);
        Assert.Null(closed);
        model.Close(qdc);
        Assert.Equal(qdc.Space.Id, closed);
        Assert.False(qdc.IsArmed);
    }
}
