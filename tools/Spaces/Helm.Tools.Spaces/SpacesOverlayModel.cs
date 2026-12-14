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
/// colour, the count in red on the corner. Its width never changes. Three heights: normal; open (pointed at: the
/// windows with news show under the name, in the same card); small (another card is open).
/// The card is drawn in three pieces (top cap, a stretched middle, bottom cap), so only transforms move.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    public const double Width = 172, Normal = 48, Small = 34, Cap = 17, Line = 15;

    public DeckCard(SpaceCard space, bool isTarget, int index, double openHeight)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        OpenHeight = openHeight;
        // As many news lines as the open card has room for under the name.
        var room = (int)((openHeight - Normal + 4) / Line);
        News = space.Windows.Where(w => w.HasBadge).Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").Take(Math.Max(0, room)).ToList();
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
    private ITransform _headerShift = TransformOperations.Identity;

    [ObservableProperty]
    private double _newsOpacity;

    /// <summary>At rest a card with nothing new is faded; one with news stays fully there.</summary>
    [ObservableProperty]
    private double _cardOpacity = 1;

    /// <summary>Where the card sits and how tall it is (<paramref name="state"/>: −1 small, 0 normal, 1 open).</summary>
    public void Place(double y, double height, int state, bool resting)
    {
        Shift = TransformOperations.Parse($"translateY({y:0.#}px)");
        MiddleStretch = TransformOperations.Parse($"scaleY({(height - 2 * Cap) / MiddleMax:0.####})");
        BottomShift = TransformOperations.Parse($"translateY({height - Cap:0.#}px)");
        // The name and picture: in the middle of the card, or at its top when news shows under them.
        var header = state > 0 && HasNews ? (Normal - Small) / 2 : (height - Small) / 2;
        HeaderShift = TransformOperations.Parse($"translateY({header:0.#}px)");
        NewsOpacity = state > 0 && HasNews ? 1 : 0;
        CardOpacity = resting && !HasCount ? 0.45 : 1;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one card per running space, one under the other, all the same width. Its height never changes:
/// the card under the pointer gets taller and the others shorter by as much.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public const double Gap = 6, Top = 12;

    private int _open = -1;

    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        var running = spaces.Where(s => !s.IsClosed).OrderByDescending(s => s.IsFocused).ToList();
        OpenHeight = running.Count <= 1 ? DeckCard.Normal : running.Count * DeckCard.Normal - (running.Count - 1) * DeckCard.Small;
        Cards = running.Select((s, i) => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled, i, OpenHeight)).ToList();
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

    /// <summary>An open card takes what the small ones give up: the sum never changes.</summary>
    public double OpenHeight { get; }

    /// <summary>The deck's room, the same in every state.</summary>
    public double DeckHeight => Top + Cards.Count * DeckCard.Normal + Math.Max(0, Cards.Count - 1) * Gap + 8;
    public double DeckWidth => DeckCard.Width + 12;

    private double HeightOf(int index) => _open < 0 ? DeckCard.Normal : index == _open ? OpenHeight : DeckCard.Small;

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
            card.Place(y, h, _open < 0 ? 0 : card.Index == _open ? 1 : -1, _open < 0);
            y += h + Gap;
        }
    }
}
