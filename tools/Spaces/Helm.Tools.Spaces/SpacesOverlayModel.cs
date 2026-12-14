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
/// One running space as a plain card at the left edge of the screen: its name and, at the right end, its picture in
/// the space's colour with the count in red on the corner. Three sizes: normal; small (the whole card shrinks toward
/// the screen edge, only the picture stays readable); open (a panel under it lists the windows with news).
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    /// <summary>The card, its height at normal size, how small it gets, and how far it is tucked into the edge.</summary>
    public const double Width = 184, Height = 52, SmallScale = 0.6, Tuck = 14;

    public DeckCard(SpaceCard space, bool isTarget, int index)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        News = space.Windows.Where(w => w.HasBadge).Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").ToList();
    }

    public SpaceCard Space { get; }
    public int Index { get; }
    public string Name => Space.Name;
    public Symbol Icon => Space.Icon;
    public IBrush Color => Space.Color;

    /// <summary>The open space's card is lit with its colour; the others stay plain.</summary>
    public IBrush Wash => IsFocused ? SpaceText.Wash(Space.Space.Color, 0.34) : Brushes.Transparent;

    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public string CountText => Count > 99 ? "99+" : Count.ToString();
    public bool IsFocused => Space.IsFocused;
    public bool IsTarget { get; }

    /// <summary>The windows with news, listed in the panel under an open card.</summary>
    public IReadOnlyList<string> News { get; }
    public bool HasNews => News.Count > 0;

    /// <summary>The panel's height (set by the overlay: what the small cards give up).</summary>
    public double PanelHeight { get; set; }

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    [ObservableProperty]
    private ITransform _panelShift = TransformOperations.Identity;

    [ObservableProperty]
    private double _panelOpacity;

    [ObservableProperty]
    private double _nameOpacity = 1;

    /// <summary>At rest a card with nothing new is faded; one with news stays fully there.</summary>
    [ObservableProperty]
    private double _cardOpacity = 1;

    [ObservableProperty]
    private bool _isOut;

    /// <summary>Where the card sits (<paramref name="state"/>: −1 small, 0 normal, 1 open).</summary>
    public void Place(double y, int state, bool resting)
    {
        var scale = state < 0 ? SmallScale : 1;
        var x = state > 0 ? 0 : -Tuck + (IsFocused ? 8 : 0);
        Shift = TransformOperations.Parse($"scale({scale}) translate({x}px,{y:0.#}px)");
        PanelShift = TransformOperations.Parse($"translate(0px,{y + Height + (state > 0 ? 4 : -8):0.#}px)");
        PanelOpacity = state > 0 ? 1 : 0;
        NameOpacity = state < 0 ? 0 : 1;
        CardOpacity = resting && !HasCount ? 0.45 : 1;
        IsOut = state > 0;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one card per running space, one under the other. Its height never changes: at rest the cards are
/// the same size; the one under the pointer opens a panel with its news and the others shrink by as much.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public const double Gap = 6, Top = 12;

    private int _open = -1;

    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        var running = spaces.Where(s => !s.IsClosed).OrderByDescending(s => s.IsFocused).ToList();
        Cards = running.Select((s, i) => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled, i)).ToList();
        foreach (var c in Cards) c.PanelHeight = Math.Max(0, OpenHeight - DeckCard.Height - 4);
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

    private static double SmallHeight => DeckCard.Height * DeckCard.SmallScale;

    /// <summary>An open card and its panel take what the small ones give up: the sum never changes.</summary>
    public double OpenHeight => Cards.Count <= 1 ? DeckCard.Height : Cards.Count * DeckCard.Height - (Cards.Count - 1) * SmallHeight;

    /// <summary>The deck's room, the same in every state.</summary>
    public double DeckHeight => Top + Cards.Count * DeckCard.Height + Math.Max(0, Cards.Count - 1) * Gap + 8;
    public double DeckWidth => DeckCard.Width + 8;

    private double HeightOf(int index) => _open < 0 ? DeckCard.Height : index == _open ? OpenHeight : SmallHeight;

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
            var state = _open < 0 ? 0 : card.Index == _open ? 1 : -1;
            card.Place(y, state, _open < 0);
            y += HeightOf(card.Index) + Gap;
        }
    }
}
