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
    public const double Width = 172, Small = 34, Cap = 17, Line = 15, Tucked = 46, MaxLines = 3;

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

    /// <summary>The name shows only when the cards are out.</summary>
    [ObservableProperty]
    private double _nameOpacity;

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
        var running = spaces.Where(s => !s.IsClosed).OrderByDescending(s => s.IsFocused).ToList();
        Cards = running.Select((s, i) => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled, i)).ToList();
        Dragged = dragged;
        _mode = mode;
        DropLine = pulled is null || mode != OverlayMode.Dropping ? "Thả lên một space để chuyển cửa sổ sang đó"
            : $"Thả để chuyển sang {Cards.First(c => c.IsTarget).Name}";
        if (pulled is not null && Cards.FirstOrDefault(c => c.Space.Space.Id == pulled) is { } p) _open = p.Index;
        Arrange();
    }

    public IReadOnlyList<DeckCard> Cards { get; }
    public string? Dragged { get; }
    public string DropLine { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDropping))]
    private OverlayMode _mode;

    public bool IsDropping => Mode == OverlayMode.Dropping;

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
