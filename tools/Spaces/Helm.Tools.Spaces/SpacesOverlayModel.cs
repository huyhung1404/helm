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
/// One running space as a card at the left edge of the screen. Its content sits at the right end (the part that is
/// out): name and picture with the count in red on its corner; grown out, its news shows on the left of the name.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    /// <summary>The card; how much shows at rest, tucked in (the picture only), and the focused space's extra.</summary>
    public const double Width = 440, Height = 64, Rest = 214, Tucked = 70, FocusedOut = 14;

    public DeckCard(SpaceCard space, bool isTarget, int index)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        News = space.Windows.Where(w => w.HasBadge).Take(2).Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").ToList();
    }

    public SpaceCard Space { get; }
    public int Index { get; }
    public string Name => Space.Name;
    public Symbol Icon => Space.Icon;
    public IBrush Color => Space.Color;
    public IBrush Wash => SpaceText.Wash(Space.Space.Color, IsFocused ? 0.36 : 0.24);
    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public string CountText => Count > 99 ? "99+" : Count.ToString();
    public bool IsFocused => Space.IsFocused;
    public bool IsTarget { get; }

    /// <summary>Under the name: what the space is doing.</summary>
    public string StateLine => Space.IsFocused
        ? $"Đang mở · {Space.Windows.Count(w => w.IsOpen)} cửa sổ"
        : $"Ẩn · {Space.HotkeyText}";

    /// <summary>Up to two windows with news, shown when the card grows out.</summary>
    public IReadOnlyList<string> News { get; }
    public bool HasNews => News.Count > 0;
    public string QuietLine => "Không có gì mới";

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    [ObservableProperty]
    private int _z;

    [ObservableProperty]
    private bool _isOut;

    [ObservableProperty]
    private double _detailOpacity;

    /// <summary>Where the card sits: how much of it shows (<paramref name="visible"/>), its row, its size, how much of its news shows.</summary>
    public void Place(double visible, double y, double scale, int z, double detail)
    {
        Shift = TransformOperations.Parse($"translate({visible - Width:0.#}px,{y:0.#}px) scale({scale:0.###})");
        Z = z;
        IsOut = detail > 0.5;
        DetailOpacity = detail;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one card per running space, overlapping like files in a drawer, the focused one lit and further out.
/// Under the pointer it magnifies like a dock: the card at the pointer comes all the way out and grows, its neighbours
/// come out part of the way, the far ones step back to their picture; it follows the pointer smoothly.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    /// <summary>Row step (cards overlap by Height − Step); how far the rows spread around the pointer; its reach.</summary>
    public const double Step = 46, Spread = 26, Reach = 120, Top = Spread / 2 + 6;

    private double? _pointer;

    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        var running = spaces.Where(s => !s.IsClosed).OrderByDescending(s => s.IsFocused).ToList();
        Cards = running.Select((s, i) => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled, i)).ToList();
        Dragged = dragged;
        _mode = mode;
        DropLine = pulled is null || mode != OverlayMode.Dropping ? "Thả lên một space để chuyển cửa sổ sang đó"
            : $"Thả để chuyển sang {Cards.First(c => c.IsTarget).Name}";
        if (pulled is not null && Cards.FirstOrDefault(c => c.Space.Space.Id == pulled) is { } p) _pointer = Center(p.Index);
        Arrange();
    }

    public IReadOnlyList<DeckCard> Cards { get; }
    public string? Dragged { get; }
    public string DropLine { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDropping), nameof(DeckOpacity))]
    private OverlayMode _mode;

    public bool IsDropping => Mode == OverlayMode.Dropping;

    /// <summary>Faded at rest so it never pulls the eye; fully there under the pointer or while dropping.</summary>
    public double DeckOpacity => Mode == OverlayMode.Idle ? 0.55 : 1;

    /// <summary>The deck's room: every card spread and grown (moving never lays out the window).</summary>
    public double DeckHeight => Cards.Count == 0 ? 0 : (Cards.Count - 1) * Step + DeckCard.Height + Spread + 16;
    public double DeckWidth => DeckCard.Width + 24;

    private static double Center(int index) => Top + index * Step + DeckCard.Height / 2;

    /// <summary>The pointer's height over the deck (null: it left). While a window is dropped the drag sets it too.</summary>
    public void PointerAt(double? y)
    {
        if (Mode == OverlayMode.Dropping && y is null) return;
        _pointer = y;
        if (Mode != OverlayMode.Dropping) Mode = y is null ? OverlayMode.Idle : OverlayMode.Hover;
        Arrange();
    }

    private void Arrange()
    {
        foreach (var card in Cards)
        {
            var baseY = Top + card.Index * Step;
            if (_pointer is not { } p)
            {
                // At rest: name and picture out; the focused space on top and further out.
                card.Place(DeckCard.Rest + (card.IsFocused ? DeckCard.FocusedOut : 0), baseY, 1, card.IsFocused ? 50 : card.Index, 0);
                continue;
            }
            // How close the pointer is: 1 on the card's middle, 0 from Reach away, eased so it swells smoothly.
            var d = Math.Abs(Center(card.Index) - p);
            var f = Math.Clamp(1 - d / Reach, 0, 1);
            f = f * f * (3 - 2 * f);
            var visible = DeckCard.Tucked + (card.IsFocused ? 8 : 0) + (DeckCard.Width - DeckCard.Tucked) * f;
            // Rows part around the pointer, so the grown card is never hidden under its neighbours.
            var spread = Math.Clamp((Center(card.Index) - p) / Step, -1, 1) * Spread / 2;
            var detail = Math.Clamp((f - 0.75) / 0.25, 0, 1);
            card.Place(visible, baseY + spread, 1 + 0.06 * f, (int)(f * 100) + 10, detail);
        }
    }
}
