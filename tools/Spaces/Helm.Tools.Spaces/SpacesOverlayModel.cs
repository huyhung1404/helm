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
/// colour, the count in red on the corner. Pointed at, the card only gets wider, and the room shows what is worth
/// knowing: the window with news (what Claude asks, who flashed) and how to get there.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    /// <summary>The card as laid out (its left part is past the screen edge), its height, and how much shows at rest.</summary>
    public const double Width = 400, Height = 46, Rest = 172;

    public DeckCard(SpaceCard space, bool isTarget, int index)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        var news = space.Windows.Where(w => w.HasBadge).ToList();
        TopNews = news.Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").FirstOrDefault();
        var open = space.Windows.Count(w => w.IsOpen);
        var where = space.IsFocused ? $"Đang mở · {open} cửa sổ" : $"{open} cửa sổ · {space.HotkeyText}";
        MetaLine = news.Count > 1 ? $"+{news.Count - 1} tin khác · {where}" : where;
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

    /// <summary>The first window with news (null: nothing new, the wide card then only says where it is).</summary>
    public string? TopNews { get; }
    public bool HasNews => TopNews is not null;

    /// <summary>More news, how many windows, the hotkey.</summary>
    public string MetaLine { get; }

    /// <summary>How wide the card gets: only as wide as what it has to say.</summary>
    public double OpenWidth => HasNews ? Width - 8 : 300;

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    [ObservableProperty]
    private double _detailOpacity;

    /// <summary>At rest a card with nothing new is faded; one with news stays fully there.</summary>
    [ObservableProperty]
    private double _cardOpacity = 1;

    /// <summary>Where the card sits: its row never changes, only how much of it shows.</summary>
    public void Place(double y, bool open, bool resting)
    {
        Shift = TransformOperations.Parse($"translate({(open ? OpenWidth : Rest) - Width:0.#}px,{y:0.#}px)");
        DetailOpacity = open ? 1 : 0;
        CardOpacity = resting && !HasCount ? 0.45 : 1;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one card per running space, one under the other, all the same size. The card under the pointer
/// gets wider; nothing else moves.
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

    public double DeckHeight => Top + Cards.Count * DeckCard.Height + Math.Max(0, Cards.Count - 1) * Gap + 8;
    public double DeckWidth => DeckCard.Width;

    /// <summary>The pointer's height over the deck (null: it left): the card in that row gets wider.</summary>
    public void PointerAt(double? y)
    {
        if (Mode == OverlayMode.Dropping) return;
        var open = y is { } p && Cards.Count > 0
            ? Math.Clamp((int)((p - Top + Gap / 2) / (DeckCard.Height + Gap)), 0, Cards.Count - 1)
            : -1;
        if (open == _open) return;
        _open = open;
        Mode = open < 0 ? OverlayMode.Idle : OverlayMode.Hover;
        Arrange();
    }

    private void Arrange()
    {
        foreach (var card in Cards)
            card.Place(Top + card.Index * (DeckCard.Height + Gap), card.Index == _open, _open < 0);
    }
}
