using Avalonia.Media;
using Avalonia.Media.Transformation;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentIcons.Common;

namespace Helm.Tools.Spaces;

/// <summary>What the overlay shows.</summary>
public enum OverlayMode
{
    /// <summary>At rest: the cards tucked into the left edge, overlapping, only name, picture and count out; faded.</summary>
    Idle,

    /// <summary>The pointer is on one card: it grows out with its news, the others tuck in to their picture.</summary>
    Hover,

    /// <summary>A window is being dragged: the card under the pointer grows out, "New space" joins the end.</summary>
    Dropping,
}

/// <summary>
/// One running space as a plain card against the left edge of the screen: its name and its picture in the space's
/// colour, the count in red on the corner. At rest it is tucked into the edge: only the picture shows. When the
/// pointer comes onto the overlay every card slides out (the names show), and the one pointed at gets taller: its
/// windows with news show under the name, in the same card.
/// The card is drawn in three pieces (top cap, a stretched middle, bottom cap), so only transforms move.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    public const double Width = 200, Small = 44, Cap = 22, Line = 16, Tucked = 58, MaxLines = 3;

    public DeckCard(SpaceCard space, bool isTarget, int index)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        News = space.Windows.Where(w => w.HasBadge).Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").Take((int)MaxLines).ToList();
        // Open, the card is only as tall as what it has to say.
        OpenHeight = News.Count == 0 ? Small : Small + 2 + News.Count * Line + 8;
    }

    public SpaceCard Space { get; }
    public int Index { get; }
    public string Name => Space.Name;
    public Symbol Icon => Space.Icon;
    public IBrush Color => Space.Color;
    public IImage? Avatar => Space.Avatar;
    public bool HasAvatar => Space.HasAvatar;
    public bool NoAvatar => Space.NoAvatar;
    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public string CountText => Count > 99 ? "99+" : Count.ToString();
    public bool IsFocused => Space.IsFocused;
    public bool IsTarget { get; }

    /// <summary>Outlined: the open space, or the card a window is being dropped on.</summary>
    public bool IsLit => IsFocused || IsTarget;

    /// <summary>The windows with news, under the name of an open card.</summary>
    public IReadOnlyList<string> News { get; }
    public bool HasNews => News.Count > 0;

    /// <summary>The tallest the card gets, and its middle piece at that height.</summary>
    public double OpenHeight { get; }
    public double MiddleMax => Math.Max(1, OpenHeight - 2 * Cap);

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    [ObservableProperty]
    private ITransform _middleStretch = TransformOperations.Identity;

    [ObservableProperty]
    private ITransform _bottomShift = TransformOperations.Identity;

    [ObservableProperty]
    private double _newsOpacity;

    /// <summary>"Close all" was pressed once: the next press closes every window of the space.</summary>
    [ObservableProperty]
    private bool _isArmed;

    /// <summary>The built-in "Windows" space has no close button.</summary>
    public bool CanClose => !Space.IsWindows && Space.Windows.Any(w => w.IsOpen);

    /// <summary>The name shows only when the cards are out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNameShown))]
    private double _nameOpacity;

    public bool IsNameShown => NameOpacity > 0;

    /// <summary>At rest a card with nothing new is faded; one with news stays fully there.</summary>
    [ObservableProperty]
    private double _cardOpacity = 1;

    /// <summary>Where the card sits and how tall it is (<paramref name="open"/>: pointed at; <paramref name="resting"/>: tucked in).</summary>
    public void Place(double y, double height, bool open, bool resting)
    {
        Shift = TransformOperations.Parse($"translate({(resting ? Tucked - Width : 0)}px,{y:0.#}px)");
        MiddleStretch = TransformOperations.Parse($"scaleY({(height - 2 * Cap) / MiddleMax:0.####})");
        BottomShift = TransformOperations.Parse($"translateY({height - Cap:0.#}px)");
        NewsOpacity = open && HasNews ? 1 : 0;
        NameOpacity = resting ? 0 : 1;
        CardOpacity = resting && !HasCount ? 0.45 : 1;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one card per running space, one under the other. At rest only the pictures show; the pointer on
/// the overlay slides every card out, and the card under it gets taller.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public const double Gap = 6, Top = 12;

    private int _open = -1;

    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        _mode = mode;
        _dragged = dragged;
        _cards = Build(spaces, mode == OverlayMode.Dropping ? pulled : null);
        if (pulled is not null && _cards.FirstOrDefault(c => c.Space.Id == pulled) is { } p) _open = p.Index;
        Arrange();
    }

    /// <summary>The running spaces, the focused one first.</summary>
    [ObservableProperty]
    private IReadOnlyList<DeckCard> _cards;

    /// <summary>The window being dragged onto the overlay (its title).</summary>
    [ObservableProperty]
    private string? _dragged;

    public string DropLine => Cards.FirstOrDefault(c => c.IsTarget) is { } t ? $"Thả để chuyển sang {t.Name}" : "Thả lên một space để chuyển cửa sổ sang đó";

    /// <summary>A card was clicked: focus its space.</summary>
    public event Action<string>? FocusRequested;

    private static List<DeckCard> Build(IReadOnlyList<SpaceCard> spaces, string? target) =>
        // "Windows" always (the default), then the spaces with open windows, in their own order (they never jump).
        spaces.Where(s => s.IsWindows || !s.IsClosed)
            .Select((s, i) => new DeckCard(s, s.Id == target, i)).ToList();

    /// <summary>The spaces changed (a focus, news, an edit): new cards, the open one kept open.</summary>
    public void Update(IReadOnlyList<SpaceCard> spaces)
    {
        var open = _open >= 0 && _open < Cards.Count ? Cards[_open].Space.Id : null;
        var target = Cards.FirstOrDefault(c => c.IsTarget)?.Space.Id;
        Cards = Build(spaces, target);
        _open = open is null ? -1 : Cards.FirstOrDefault(c => c.Space.Id == open)?.Index ?? -1;
        OnPropertyChanged(nameof(DeckHeight));
        OnPropertyChanged(nameof(DropLine));
        Arrange();
    }

    /// <summary>A card was clicked: its space comes forward, or, when it is the one in front, focus is left.</summary>
    public void Activate(DeckCard card)
    {
        if (card.IsFocused) LeaveRequested?.Invoke();
        else FocusRequested?.Invoke(card.Space.Id);
    }

    /// <summary>The focused space's card was clicked again: back to plain Windows.</summary>
    public event Action? LeaveRequested;

    /// <summary>A space's windows should all close (for good; they open again next time).</summary>
    public event Action<string>? CloseRequested;

    /// <summary>The ✕ on a card: the first press asks ("Đóng?"), the second closes every window of the space.</summary>
    public void Close(DeckCard card)
    {
        if (!card.CanClose) return;
        if (!card.IsArmed)
        {
            foreach (var c in Cards) c.IsArmed = c == card;
            return;
        }
        card.IsArmed = false;
        CloseRequested?.Invoke(card.Space.Id);
    }

    /// <summary>A window is being dragged (null: the drag ended): the overlay opens and lights the card under the pointer.</summary>
    public void Dragging(string? title, double? y)
    {
        Dragged = title;
        Mode = title is null ? OverlayMode.Idle : OverlayMode.Dropping;
        var target = title is not null && y is { } p ? CardAt(p) : -1;
        var targetId = target >= 0 ? Cards[target].Space.Id : null;
        if (Cards.Any(c => c.IsTarget) || targetId is not null)
        {
            Cards = Build(Cards.Select(c => c.Space).ToList(), targetId);
            OnPropertyChanged(nameof(DropLine));
        }
        _open = target;
        Arrange();
    }

    /// <summary>The space a window dropped at this height goes to (null: none).</summary>
    public string? SpaceAt(double y) => CardAt(y) is var i and >= 0 ? Cards[i].Space.Id : null;

    private int CardAt(double y)
    {
        var top = Top;
        for (var i = 0; i < Cards.Count; i++)
        {
            var h = HeightOf(i);
            if (y >= top - Gap / 2 && y < top + h + Gap / 2) return i;
            top += h + Gap;
        }
        return -1;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDropping))]
    private OverlayMode _mode;

    public bool IsDropping => Mode == OverlayMode.Dropping;

    partial void OnCardsChanged(IReadOnlyList<DeckCard> value) => OnPropertyChanged(nameof(DeckHeight));

    /// <summary>The deck's room: every card small and the tallest one open (the window never resizes).</summary>
    public double DeckHeight => Cards.Count == 0 ? 0
        : Top + Cards.Count * DeckCard.Small + (Cards.Count - 1) * Gap + Cards.Max(c => c.OpenHeight - DeckCard.Small) + 8;
    public double DeckWidth => DeckCard.Width + 12;

    /// <summary>
    /// The area that counts as "on the overlay": the column of cards as drawn now, gaps between them included, so the
    /// pointer crossing a gap never tucks the cards back in.
    /// </summary>
    [ObservableProperty]
    private double _hotWidth = DeckCard.Tucked;

    [ObservableProperty]
    private double _hotHeight;

    private double HeightOf(int index) => index == _open ? Cards[index].OpenHeight : DeckCard.Small;

    /// <summary>The pointer's height over the deck (null: it left). It opens the card it is over, as drawn now.</summary>
    public void PointerAt(double? y)
    {
        if (Mode == OverlayMode.Dropping) return;
        var open = -1;
        if (y is { } p)
        {
            var top = Top;
            for (var i = 0; i < Cards.Count; i++)
            {
                var h = HeightOf(i);
                if (p < top + h + Gap / 2) { open = i; break; }
                top += h + Gap;
            }
            if (open < 0) open = Cards.Count - 1;
        }
        if (open < 0) foreach (var c in Cards) c.IsArmed = false;
        if (open == _open) return;
        _open = open;
        Mode = open < 0 ? OverlayMode.Idle : OverlayMode.Hover;
        Arrange();
    }

    private void Arrange()
    {
        var y = Top;
        foreach (var card in Cards)
        {
            var h = HeightOf(card.Index);
            card.Place(y, h, card.Index == _open, _open < 0 && Mode != OverlayMode.Dropping);
            y += h + Gap;
        }
        HotWidth = _open < 0 && Mode != OverlayMode.Dropping ? DeckCard.Tucked : DeckCard.Width;
        HotHeight = y;
    }
}
