using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;

namespace Helm.Tools.Spaces;

/// <summary>A colour a space can take (the picture's background, the overlay).</summary>
public sealed partial class ColorChoice(string hex, bool isChosen) : ObservableObject
{
    public string Hex { get; } = hex;
    public IBrush Brush { get; } = SpaceText.Brush(hex);

    [ObservableProperty]
    private bool _isChosen = isChosen;
}

/// <summary>An icon a space can take as its picture.</summary>
public sealed partial class IconChoice(string name, Symbol symbol, bool isChosen) : ObservableObject
{
    public string Name { get; } = name;
    public Symbol Symbol { get; } = symbol;

    [ObservableProperty]
    private bool _isChosen = isChosen;
}

/// <summary>A window of the space in the editor, with its remove button.</summary>
public sealed class EditorWindow(WindowRow row, SpaceEditorModel owner)
{
    public WindowRow Row { get; } = row;
    public Symbol Icon => Row.Icon;
    public string Title => Row.Window.Title ?? Row.RuleLine;
    public string Line => Row.Window.Title is null ? "chưa mở · " + Row.LaunchLine : Row.RuleLine;
    public IRelayCommand Remove { get; } = new RelayCommand(() => owner.RemoveWindow(row));
}

/// <summary>A window open now that can be added, with its add button.</summary>
public sealed class EditorCandidate(LooseWindow window, SpaceEditorModel owner)
{
    public LooseWindow Window { get; } = window;
    public Symbol Icon => SpaceText.Icon(Window.Kind);
    public string Title => Window.Title;
    public string App => Window.App;
    public IRelayCommand Add { get; } = new RelayCommand(() => owner.AddWindow(window));
}

/// <summary>
/// The sheet that edits a space: name, hotkey, colour, its picture (an icon or a photo of the user's own), its windows
/// and the windows open now to add, and deleting it. Changes are saved as they are made.
/// </summary>
public sealed partial class SpaceEditorModel : ObservableObject
{
    public static readonly string[] Palette = ["#22D3EE", "#A78BFA", "#F59E0B", "#F97316", "#34D399", "#F472B6", "#60A5FA", "#94A3B8"];

    /// <summary>Icons offered as a picture; names unknown to this FluentIcons are left out.</summary>
    private static readonly string[] IconNames =
    [
        "Phone", "Rocket", "Games", "Sparkle", "Code", "Cube", "Folder", "Globe", "Home", "Briefcase", "Book", "Star",
        "Heart", "Camera", "Bug", "Beaker", "Lightbulb", "Leaf", "Wrench", "Chat", "Money", "Cart", "Building", "People",
        "Pen", "Server", "Shield", "Calendar", "Trophy", "Flash",
    ];

    private readonly ISpacesBackend _backend;
    private bool _loading;

    public SpaceEditorModel(ISpacesBackend backend, SpaceCard? card)
    {
        _backend = backend;
        _loading = true;
        IsNew = card is null;
        var used = backend.Cards().Select(c => c.Space.Hotkey).ToHashSet();
        var space = card?.Space ?? new Space("", "", Palette[backend.Cards().Count % Palette.Length],
            Enumerable.Range(1, 9).FirstOrDefault(n => !used.Contains(n)), [], "Folder");
        SpaceId = card?.Id ?? backend.Create(new SpaceDraft("Space mới", space.Color, space.Icon, space.Hotkey));
        _name = card?.Name ?? "";
        HotkeyChoices = ["Không có", .. Enumerable.Range(1, 9).Select(SpaceText.Hotkey)];
        _hotkeyIndex = space.Hotkey;
        Colors = Palette.Select(c => new ColorChoice(c, string.Equals(c, space.Color, StringComparison.OrdinalIgnoreCase))).ToList();
        Icons = IconNames.Where(n => Enum.TryParse<Symbol>(n, out _))
            .Select(n => new IconChoice(n, Enum.Parse<Symbol>(n), n == space.Icon)).ToList();
        _loading = false;
        Reload();
        backend.Changed += Reload;
    }

    public string SpaceId { get; }
    public bool IsNew { get; }
    public string Title => IsNew ? "Space mới" : "Sửa space";

    [ObservableProperty]
    private string _name;

    public IReadOnlyList<string> HotkeyChoices { get; }

    [ObservableProperty]
    private int _hotkeyIndex;

    public IReadOnlyList<ColorChoice> Colors { get; }
    public IReadOnlyList<IconChoice> Icons { get; }

    [ObservableProperty]
    private IImage? _avatar;

    [ObservableProperty]
    private IBrush _color = Brushes.Transparent;

    [ObservableProperty]
    private Symbol _icon = Symbol.Folder;

    [ObservableProperty]
    private IReadOnlyList<EditorWindow> _windows = [];

    [ObservableProperty]
    private IReadOnlyList<EditorCandidate> _available = [];

    /// <summary>The first press of "close all" only asks; the second closes.</summary>
    [ObservableProperty]
    private bool _confirmClose;

    /// <summary>The first press of Delete only asks; the second deletes.</summary>
    [ObservableProperty]
    private bool _confirmDelete;

    public bool HasAvatar => Avatar is not null;
    public bool NoAvatar => Avatar is null;
    public bool HasWindows => Windows.Count > 0;
    public bool NoWindows => Windows.Count == 0;
    public bool HasAvailable => Available.Count > 0;

    /// <summary>The view should open a picture picker (it has the window's storage provider).</summary>
    public event Action? PickAvatarRequested;

    public event Action? CloseRequested;

    partial void OnNameChanged(string value) => Save();

    partial void OnHotkeyIndexChanged(int value) => Save();

    partial void OnAvatarChanged(IImage? value)
    {
        OnPropertyChanged(nameof(HasAvatar));
        OnPropertyChanged(nameof(NoAvatar));
    }

    partial void OnWindowsChanged(IReadOnlyList<EditorWindow> value)
    {
        OnPropertyChanged(nameof(HasWindows));
        OnPropertyChanged(nameof(NoWindows));
    }

    partial void OnAvailableChanged(IReadOnlyList<EditorCandidate> value) => OnPropertyChanged(nameof(HasAvailable));

    [RelayCommand]
    private void PickColor(ColorChoice choice)
    {
        foreach (var c in Colors) c.IsChosen = c == choice;
        Save();
    }

    [RelayCommand]
    private void PickIcon(IconChoice choice)
    {
        foreach (var c in Icons) c.IsChosen = c == choice;
        if (Avatar is not null) _backend.ClearAvatar(SpaceId);
        Save();
    }

    [RelayCommand]
    private void PickAvatar() => PickAvatarRequested?.Invoke();

    [RelayCommand]
    private void ClearAvatar() => _backend.ClearAvatar(SpaceId);

    /// <summary>A picture the user chose, already cropped square and made small by the view.</summary>
    public Task SetAvatarAsync(byte[] png) => _backend.SetAvatarAsync(SpaceId, png);

    public void AddWindow(LooseWindow window) => _backend.AddWindow(SpaceId, window.Handle);

    public void RemoveWindow(WindowRow row) => _backend.RemoveWindow(SpaceId, row.Window.Rule.Id, row.Window.Handle);

    [RelayCommand]
    private void CloseAll()
    {
        if (!ConfirmClose)
        {
            ConfirmClose = true;
            return;
        }
        ConfirmClose = false;
        _backend.CloseAll(SpaceId);
    }

    [RelayCommand]
    private void Delete()
    {
        if (!ConfirmDelete)
        {
            ConfirmDelete = true;
            return;
        }
        _backend.Changed -= Reload;
        _backend.Delete(SpaceId);
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Done()
    {
        _backend.Changed -= Reload;
        // A new space left without a name or a window was not wanted.
        if (IsNew && string.IsNullOrWhiteSpace(Name) && Windows.Count == 0) _backend.Delete(SpaceId);
        CloseRequested?.Invoke();
    }

    private void Save()
    {
        if (_loading) return;
        var color = Colors.FirstOrDefault(c => c.IsChosen)?.Hex ?? Palette[0];
        var icon = Icons.FirstOrDefault(c => c.IsChosen)?.Name ?? "Folder";
        var name = string.IsNullOrWhiteSpace(Name) ? "Space mới" : Name.Trim();
        _backend.Update(SpaceId, new SpaceDraft(name, color, icon, HotkeyIndex));
    }

    private void Reload()
    {
        if (_backend.Cards().FirstOrDefault(c => c.Id == SpaceId) is not { } card) return;
        Avatar = card.Avatar;
        Color = card.Color;
        Icon = card.Icon;
        Windows = card.Windows.Select(w => new EditorWindow(w, this)).ToList();
        Available = _backend.Loose().Select(l => new EditorCandidate(l, this)).ToList();
    }
}
