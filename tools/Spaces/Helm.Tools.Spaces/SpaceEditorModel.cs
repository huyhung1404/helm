using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Tools.Spaces;

/// <summary>A colour a space can take (the tile, the overlay chip).</summary>
public sealed partial class ColorChoice(string hex, bool isChosen) : ObservableObject
{
    public string Hex { get; } = hex;
    public IBrush Brush { get; } = SpaceText.Brush(hex);

    [ObservableProperty]
    private bool _isChosen = isChosen;
}

/// <summary>One layout row: which PC, which screens, when saved.</summary>
public sealed class LayoutRow(ScreenLayout layout, DateTimeOffset now)
{
    public string Title => layout.Machine + " · " + layout.Screens;
    public string Line => (layout.IsCurrent ? "Đang dùng · " : "") + "lưu " + SpaceText.Ago(layout.Saved, now);
    public bool IsCurrent => layout.IsCurrent;
}

/// <summary>The sheet that edits a space: name, colour, hotkey, its windows, windows to add, layouts, close and delete.</summary>
public sealed partial class SpaceEditorModel : ObservableObject
{
    private static readonly string[] Palette = ["#22D3EE", "#A78BFA", "#F59E0B", "#F97316", "#34D399", "#F472B6", "#60A5FA", "#94A3B8"];
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 40, 0, TimeSpan.FromHours(7));

    public SpaceEditorModel(SpaceCard? card, IReadOnlyList<LooseWindow> available)
    {
        IsNew = card is null;
        _name = card?.Name ?? "";
        _hotkey = card is null ? "Ctrl+Alt+5" : card.HotkeyText;
        Colors = Palette.Select(c => new ColorChoice(c, c == (card?.Space.Color ?? Palette[4]))).ToList();
        Windows = card?.Windows ?? [];
        Available = available.Select(a => new LooseRow(a)).ToList();
        Layouts = card?.Layouts.Select(l => new LayoutRow(l, Now)).ToList() ?? [];
    }

    public bool IsNew { get; }
    public string Title => IsNew ? "Space mới" : "Sửa space";

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _hotkey;

    public IReadOnlyList<ColorChoice> Colors { get; }
    public IReadOnlyList<WindowRow> Windows { get; }
    public IReadOnlyList<LooseRow> Available { get; }
    public IReadOnlyList<LayoutRow> Layouts { get; }
    public bool HasWindows => Windows.Count > 0;
    public bool HasLayouts => Layouts.Count > 0;
    public bool HasAvailable => Available.Count > 0;

    public event Action? CloseRequested;

    [RelayCommand]
    private void PickColor(ColorChoice choice)
    {
        foreach (var c in Colors) c.IsChosen = c == choice;
    }

    [RelayCommand]
    private void Done() => CloseRequested?.Invoke();
}
