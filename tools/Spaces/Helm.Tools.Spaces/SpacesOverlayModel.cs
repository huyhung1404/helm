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
/// One running space drawn as a folder of papers (like a folder in Explorer), tucked into the left edge of the screen:
/// the back with its tab, papers peeking out of it, the front in the space's colour with its name, state and picture
/// (right-aligned, the part that is out) and the count in red on the corner. Pointed at, it grows out and the papers
/// rise to show its news.
/// </summary>
public sealed partial class DeckCard : ObservableObject
{
    /// <summary>The folder's width; how much shows at rest, stepped back, and the focused space's extra.</summary>
    public const double Width = 230, Rest = 200, Back = 168, FocusedOut = 12;

    /// <summary>Heights: at rest, small (another folder is open), and where the front begins (under the tab).</summary>
    public const double Normal = 112, Small = 64, FrontTop = 34;

    public DeckCard(SpaceCard space, bool isTarget, int index)
    {
        Space = space;
        IsTarget = isTarget;
        Index = index;
        News = space.Windows.Where(w => w.HasBadge).Take(3).Select(w => w.Note ?? $"{w.Title} · {w.BadgeText}").ToList();
        var c = Avalonia.Media.Color.Parse(space.Space.Color);
        BackBrush = new SolidColorBrush(Mix(c, Colors.Black, 0.28));
        FrontBrush = new LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0.5, 0, Avalonia.RelativeUnit.Relative),
            EndPoint = new Avalonia.RelativePoint(0.5, 1, Avalonia.RelativeUnit.Relative),
            GradientStops = { new GradientStop(Mix(c, Colors.White, 0.22), 0), new GradientStop(c, 0.55), new GradientStop(Mix(c, Colors.Black, 0.08), 1) },
        };
        EdgeBrush = new SolidColorBrush(Mix(c, Colors.White, 0.45));
    }

    private static Avalonia.Media.Color Mix(Avalonia.Media.Color a, Avalonia.Media.Color b, double t) => Avalonia.Media.Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Paper is paper in both themes.</summary>
    public static IBrush Paper { get; } = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xFA, 0xFB, 0xFC));
    public static IBrush PaperUnder { get; } = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xE4, 0xE8, 0xEE));

    public SpaceCard Space { get; }
    public int Index { get; }
    public string Name => Space.Name;
    public Symbol Icon => Space.Icon;
    public IBrush BackBrush { get; }
    public IBrush FrontBrush { get; }
    public IBrush EdgeBrush { get; }
    public IBrush PaperBrush => Paper;
    public IBrush PaperUnderBrush => PaperUnder;
    public static IBrush PaperInkBrush { get; } = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x37, 0x41, 0x51));
    public IBrush PaperInk => PaperInkBrush;
    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public string CountText => Count > 99 ? "99+" : Count.ToString();
    public bool IsFocused => Space.IsFocused;
    public bool IsTarget { get; }

    /// <summary>On the front, under the name.</summary>
    public string StateLine => Space.IsFocused
        ? $"Đang mở · {Space.Windows.Count(w => w.IsOpen)} cửa sổ"
        : $"Ẩn · {Space.HotkeyText}";

    /// <summary>Written on the top paper: up to three windows with news.</summary>
    public IReadOnlyList<string> News { get; }
    public bool HasNews => News.Count > 0;

    [ObservableProperty]
    private ITransform _shift = TransformOperations.Identity;

    /// <summary>The front stretched to the folder's height (a plain shape: stretching it is cheap and looks right).</summary>
    [ObservableProperty]
    private ITransform _frontStretch = TransformOperations.Identity;

    [ObservableProperty]
    private ITransform _paperShift = TransformOperations.Identity;

    [ObservableProperty]
    private int _z;

    [ObservableProperty]
    private bool _isOut;

    /// <summary>The state line (gone when small) and the news (only open).</summary>
    [ObservableProperty]
    private double _stateOpacity = 1;

    [ObservableProperty]
    private double _detailOpacity;

    /// <summary>Folders other than the open space's are a little darker.</summary>
    [ObservableProperty]
    private double _dimOpacity;

    /// <summary>The tallest a folder gets (set by the overlay from how many there are).</summary>
    public double MaxHeight { get; set; } = Normal;
    public double FrontMax => MaxHeight - FrontTop;

    /// <summary>Where the folder sits and how tall it is (<paramref name="state"/>: −1 small, 0 at rest, 1 open).</summary>
    public void Place(double visible, double y, double height, int state)
    {
        Shift = TransformOperations.Parse($"translate({visible - Width:0.#}px,{y:0.#}px)");
        FrontStretch = TransformOperations.Parse($"scaleY({(height - FrontTop) / FrontMax:0.####})");
        PaperShift = TransformOperations.Parse($"translateY({(state > 0 ? -10 : state < 0 ? 8 : 0)}px)");
        Z = state > 0 ? 10 : 0;
        IsOut = state > 0;
        StateOpacity = state < 0 ? 0 : 1;
        DetailOpacity = state > 0 ? 1 : 0;
        DimOpacity = IsFocused || state > 0 ? 0 : 0.32;
    }
}

/// <summary>
/// The floating overlay at the left edge of the screen (moves up and down by dragging; where it sits is kept per PC
/// and screen set): one folder per running space, one under the other, the open space's lit and further out.
/// Its height never changes: at rest the folders are the same height; the one under the pointer opens taller (its
/// news shows) and the others get smaller by just as much.
/// </summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public const double Gap = 10, Top = 16;

    private int _open = -1;

    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? pulled = null, string? dragged = null)
    {
        var running = spaces.Where(s => !s.IsClosed).OrderByDescending(s => s.IsFocused).ToList();
        Cards = running.Select((s, i) => new DeckCard(s, mode == OverlayMode.Dropping && s.Space.Id == pulled, i)).ToList();
        foreach (var c in Cards) c.MaxHeight = OpenHeight;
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
    [NotifyPropertyChangedFor(nameof(IsDropping), nameof(DeckOpacity))]
    private OverlayMode _mode;

    public bool IsDropping => Mode == OverlayMode.Dropping;

    /// <summary>Faded at rest so it never pulls the eye; fully there under the pointer or while dropping.</summary>
    public double DeckOpacity => Mode == OverlayMode.Idle ? 0.6 : 1;

    /// <summary>An open folder takes what the others give up: the sum never changes.</summary>
    public double OpenHeight => Cards.Count <= 1 ? DeckCard.Normal : Cards.Count * DeckCard.Normal - (Cards.Count - 1) * DeckCard.Small;

    /// <summary>The deck's room, the same in every state.</summary>
    public double DeckHeight => Top + Cards.Count * DeckCard.Normal + Math.Max(0, Cards.Count - 1) * Gap + 8;
    public double DeckWidth => DeckCard.Width + 20;

    private double HeightOf(int index) => _open < 0 ? DeckCard.Normal : index == _open ? OpenHeight : DeckCard.Small;

    /// <summary>The pointer's height over the deck (null: it left). It opens the folder it is over, as drawn now.</summary>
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
            var state = _open < 0 ? 0 : card.Index == _open ? 1 : -1;
            var visible = state switch
            {
                1 => DeckCard.Width,
                -1 => DeckCard.Back,
                _ => DeckCard.Rest,
            } + (card.IsFocused && state <= 0 ? DeckCard.FocusedOut : 0);
            card.Place(visible, y, h, state);
            y += h + Gap;
        }
    }
}
