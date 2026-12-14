using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Helm.Tools.Spaces;

/// <summary>What the overlay shows.</summary>
public enum OverlayMode
{
    /// <summary>A small bar: how many spaces run, one chip per space with its count.</summary>
    Compact,

    /// <summary>The pointer is over it: each space's windows that have news.</summary>
    Details,

    /// <summary>A window is being dragged: bigger chips to drop it on (moves it to that space), and "New space".</summary>
    Dropping,
}

/// <summary>One running space in the overlay.</summary>
public sealed class OverlayChip(SpaceCard space, bool isDropTarget = false)
{
    public SpaceCard Space { get; } = space;
    public string Name => Space.Name;
    public string Initial => Space.Initial;
    public IBrush Color => Space.Color;
    public int Count => Space.Notifications;
    public bool HasCount => Count > 0;
    public bool IsFocused => Space.IsFocused;
    public bool IsDropTarget { get; } = isDropTarget;
    public string HotkeyText => Space.HotkeyText;

    /// <summary>Only windows with news, for the details card.</summary>
    public IReadOnlyList<WindowRow> News => Space.Windows.Where(w => w.HasBadge).ToList();
    public bool HasNews => News.Count > 0;
    public string Summary => Space.IsFocused ? "Đang tập trung" : HasNews ? $"{Count} thông báo · ẩn" : "Không có gì mới · ẩn";
}

/// <summary>The floating overlay (top left by default, moves by dragging; where it sits is kept per PC and screen set).</summary>
public sealed partial class SpacesOverlayModel : ObservableObject
{
    public SpacesOverlayModel(IReadOnlyList<SpaceCard> spaces, OverlayMode mode, string? dropTarget = null, string? dragged = null)
    {
        Mode = mode;
        Chips = spaces.Where(s => !s.IsClosed).Select(s => new OverlayChip(s, s.Space.Id == dropTarget)).ToList();
        Closed = spaces.Count(s => s.IsClosed);
        Dragged = dragged;
        DropLine = dropTarget is null ? "Thả lên một space để chuyển cửa sổ sang đó"
            : $"Thả để chuyển sang {Chips.First(c => c.IsDropTarget).Name}";
    }

    public OverlayMode Mode { get; }
    public IReadOnlyList<OverlayChip> Chips { get; }
    public int Closed { get; }
    public string? Dragged { get; }
    public string DropLine { get; }

    public bool IsCompact => Mode == OverlayMode.Compact;
    public bool IsDetails => Mode == OverlayMode.Details;
    public bool IsDropping => Mode == OverlayMode.Dropping;

    public int Running => Chips.Count;
    public bool HasFocus => Chips.Any(c => c.IsFocused);
    public string RunningText => Running.ToString();
    public string HeaderLine => $"{Running} space đang chạy" + (Closed > 0 ? $" · {Closed} đã đóng" : "");
}
