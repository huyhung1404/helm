using Avalonia.Media;
using Avalonia.Media.Transformation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Helm.Tools.Spaces;

/// <summary>What the overlay shows.</summary>
public enum OverlayMode
{
    /// <summary>At rest: every card tucked into the left edge of the screen, only its tab (name, count) out, faded.</summary>
    Idle,

    /// <summary>The pointer is on one card: that card slides out like a drawer and shows more.</summary>
    Hover,

    /// <summary>A window is being dragged: the card under the pointer slides out, "New space" joins the end.</summary>
    Dropping,
}

/// <summary>
/// One running space as a drawer card at the left edge of the screen. The tab (name, count in red) is its right end and
/// is all that shows while tucked in; pulled out, the body on its left shows the state and the windows with news.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    /// <summary>The card, its tab, and how far the focused space's tab stands out of the others.</summary>
    public const double Width = 380, TabWidth = 180, FocusedOut = 12;

    public DeckCard(SpaceCard space, bool isTarget)
    {
        Space = space;
        IsTarget = isTarget;
        Tuck();
    }

    public SpaceCard Space { get; }
    public string Name => Space.Name;
    public string Initial => Space.Initial;
    public IBrush Color => Space.Color;
    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public bool IsFocused => Space.IsFocused;
    public bool IsTarget { get; }
    public string HotkeyText => Space.HotkeyText;

    public string StateLine => Space.IsFocused
        ? $"Đang tập trung · {Space.Windows.Count(w => w.IsOpen)} cửa sổ"
        : $"Ẩn · {Space.Windows.Count(w => w.IsOpen)} cửa sổ · {Space.HotkeyText}";

    /// <summary>The windows with news, in one line ("Claude: VS Code · 3: iKame Studio").</summary>
    public string NewsLine => Space.Windows.Where(w => w.HasBadge).Select(w => w.Note ?? $"{w.BadgeText} · {w.Title}").FirstOrDefault()
        ?? "Không có gì mới";

    public string? MoreNews => Space.Windows.Count(w => w.HasBadge) is var n and > 1 ? $"+{n - 1} cửa sổ khác có tin" : null;
    public bool HasMoreNews => MoreNews is not null;

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    [ObservableProperty]
    private bool _isOut;

    /// <summary>Pulled out: the whole card shows.</summary>
    public void PullOut()
    {
        IsOut = true;
        Shift = TransformOperations.Parse("translateX(0px)");
    }

    /// <summary>Tucked in: only the tab shows (the focused space's a little further out).</summary>
    public void Tuck()
    {
        IsOut = false;
        var x = -(Width - TabWidth) + (IsFocused ? FocusedOut : 0);
        Shift = TransformOperations.Parse($"translateX({x}px)");
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one drawer card per running space, the focused one lit and standing out.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        Cards = spaces.Where(s => !s.IsClosed)
            .OrderByDescending(s => s.IsFocused)
            .Select(s => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled))
            .ToList();
        Closed = spaces.Count(s => s.IsClosed);
        Dragged = dragged;
        _mode = mode;
        DropLine = pulled is null || mode != OverlayMode.Dropping ? "Thả lên một space để chuyển cửa sổ sang đó"
            : $"Thả để chuyển sang {Cards.First(c => c.IsTarget).Name}";
        if (pulled is not null) Cards.FirstOrDefault(c => c.Space.Space.Id == pulled)?.PullOut();
    }

    public IReadOnlyList<DeckCard> Cards { get; }
    public int Closed { get; }
    public string? Dragged { get; }
    public string DropLine { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDropping), nameof(DeckOpacity))]
    private OverlayMode _mode;

    public bool IsDropping => Mode == OverlayMode.Dropping;

    /// <summary>Faded at rest so it never pulls the eye; fully there under the pointer or while dropping.</summary>
    public double DeckOpacity => Mode == OverlayMode.Idle ? 0.5 : 1;

    public string RunningText => Cards.Count.ToString();

    /// <summary>The pointer came onto a card (null: it left the overlay).</summary>
    public void PointAt(DeckCard? card)
    {
        if (Mode == OverlayMode.Dropping) return;
        foreach (var c in Cards)
        {
            if (c == card) c.PullOut();
            else c.Tuck();
        }
        Mode = card is null ? OverlayMode.Idle : OverlayMode.Hover;
    }
}
