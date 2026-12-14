using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;

namespace Helm.Tools.Spaces;

/// <summary>Words and icons shared by the page, the editor and the overlay.</summary>
public static class SpaceText
{
    /// <summary>The keys held with the number ("Ctrl+Alt+"), as chosen in the settings.</summary>
    public static string KeyPrefix { get; set; } = HotkeyStyles.Prefix(HotkeyStyles.Default);

    public static string Hotkey(int n) => n is >= 1 and <= 9 ? KeyPrefix + n : "Chưa có phím";

    /// <summary>The built-in "Windows" space (every window in no space) as a card.</summary>
    public static SpaceCard WindowsCard(bool focused, IReadOnlyList<WindowNow> windows) =>
        new(new Space(SpacesController.WindowsSpace, "Windows", "#94A3B8", 0, [], "Window"),
            focused ? SpaceState.Focused : windows.Count > 0 ? SpaceState.Running : SpaceState.Closed, windows);

    public static string Initial(string name) => string.IsNullOrWhiteSpace(name) ? "?" : name.Trim()[..1].ToUpperInvariant();

    public static IBrush Brush(string color) => Avalonia.Media.Brush.Parse(color);

    /// <summary>A space's picture; an unknown name falls back to a folder (a synced space from a newer Helm).</summary>
    public static Symbol SpaceIcon(string name) => Enum.TryParse<Symbol>(name, out var s) ? s : Symbol.Folder;

    /// <summary>A wash of the space's colour, strongest at the right edge (where the card's content sits).</summary>
    public static IBrush Wash(string color, double strength = 0.28)
    {
        var c = Color.Parse(color);
        return new LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0, 0.5, Avalonia.RelativeUnit.Relative),
            EndPoint = new Avalonia.RelativePoint(1, 0.5, Avalonia.RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.35),
                new GradientStop(Color.FromArgb((byte)(255 * strength), c.R, c.G, c.B), 1),
            },
        };
    }

    public static Symbol Icon(AppKind kind) => kind switch
    {
        AppKind.VsCode => Symbol.Code,
        AppKind.Unity => Symbol.Cube,
        AppKind.Explorer => Symbol.Folder,
        AppKind.Browser => Symbol.Globe,
        AppKind.Terminal => Symbol.WindowConsole,
        AppKind.Chat => Symbol.Chat,
        _ => Symbol.Window,
    };

    /// <summary>How the rule finds the window, in words ("VS Code · thư mục QDC_Android").</summary>
    public static string Rule(WindowRule rule) => rule.Kind switch
    {
        AppKind.VsCode => $"{rule.App} · thư mục {rule.Match}",
        AppKind.Unity => $"Unity · project {rule.Match}",
        AppKind.Explorer => $"Explorer · {rule.Match}",
        AppKind.Browser => $"{rule.App} · cửa sổ riêng của space",
        AppKind.Terminal => $"{rule.App} · {rule.Match}",
        _ => $"{rule.App} · tiêu đề có “{rule.Match}”",
    };

    public static string Source(NotificationSource source, int count) => source switch
    {
        NotificationSource.Flash => "nháy",
        NotificationSource.Title => $"{count} mới",
        NotificationSource.Claude => "Claude",
        NotificationSource.Toast => "thông báo",
        _ => "",
    };

    public static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var d = now - when;
        if (d < TimeSpan.FromMinutes(1)) return "vừa xong";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} phút trước";
        if (when.Date == now.Date) return $"lúc {when:HH:mm}";
        if (when.Date == now.Date.AddDays(-1)) return "hôm qua";
        return $"{(int)d.TotalDays} ngày trước";
    }
}

/// <summary>One window of a space on the page and in the editor.</summary>
public sealed class WindowRow(WindowNow window)
{
    public WindowNow Window { get; } = window;
    public Symbol Icon => SpaceText.Icon(Window.Rule.Kind);
    public string Title => Window.Title ?? Window.Rule.Match;
    public string RuleLine => SpaceText.Rule(Window.Rule);
    public string LaunchLine => Window.Rule.Launch is { } l ? "Mở lại bằng: " + l
        : Window.Rule.Kind is AppKind.Other or AppKind.Browser ? "Chỉ giữ khi đang mở" : "Helm nhận lại cửa sổ này khi nó mở lại";
    public bool IsOpen => Window.IsOpen;
    public string StateText => Window.IsOpen ? "" : "chưa mở";
    public int Badge => Window.Notifications;
    public bool HasBadge => Window.Notifications > 0;
    public string BadgeText => Window.Source == NotificationSource.Claude && Window.Notifications > 0 ? "Claude" : Window.Notifications.ToString();
    public string? Note => Window.Note;
    public bool HasNote => Window.Note is not null;
}

/// <summary>One space on the page: its windows, state on this PC, notifications, its picture.</summary>
public sealed class SpaceCard
{
    /// <param name="reopenable">Remembered windows closed now that Helm can open again on this PC.</param>
    public SpaceCard(Space space, SpaceState state, IReadOnlyList<WindowNow> windows, IImage? avatar = null,
        IReadOnlyList<ScreenLayout>? layouts = null, DateTimeOffset? lastUsed = null, DateTimeOffset? now = null, int reopenable = 0)
    {
        Reopenable = reopenable;
        Space = space;
        State = state;
        Avatar = avatar;
        Windows = windows.Select(w => new WindowRow(w)).ToList();
        Layouts = layouts ?? [];
        var open = windows.Count(w => w.IsOpen);
        StateLine = state switch
        {
            SpaceState.Focused => $"Đang tập trung · {open}/{windows.Count} cửa sổ",
            SpaceState.Running => $"Đang chạy, ẩn · {open}/{windows.Count} cửa sổ",
            _ when windows.Count == 0 => "Chưa có cửa sổ nào: bấm sửa để thêm",
            _ when lastUsed is { } used && now is { } n => $"Đã đóng · dùng {SpaceText.Ago(used, n)}",
            _ => "Đã đóng",
        };
        var current = Layouts.FirstOrDefault(l => l.IsCurrent);
        LayoutLine = current is null || now is null ? null : $"Bố cục {current.Screens} · lưu {SpaceText.Ago(current.Saved, now.Value)}";
    }

    public Space Space { get; }
    public string Id => Space.Id;
    public SpaceState State { get; }
    public IReadOnlyList<WindowRow> Windows { get; }
    public IReadOnlyList<ScreenLayout> Layouts { get; }

    public string Name => Space.Name;
    public string Initial => SpaceText.Initial(Space.Name);
    public Symbol Icon => SpaceText.SpaceIcon(Space.Icon);
    public IBrush Color => SpaceText.Brush(Space.Color);

    /// <summary>The user's own picture for the space (null: its icon shows).</summary>
    public IImage? Avatar { get; }
    public bool HasAvatar => Avatar is not null;
    public bool NoAvatar => Avatar is null;

    public string HotkeyText => SpaceText.Hotkey(Space.Hotkey);
    public string StateLine { get; }
    public string? LayoutLine { get; }
    public bool HasLayoutLine => LayoutLine is not null;
    public int Notifications => Windows.Sum(w => w.Badge);
    public bool HasNotifications => Notifications > 0;
    public bool IsFocused => State == SpaceState.Focused;
    public bool HasOpenWindows => Windows.Any(w => w.IsOpen) && !IsWindows;
    public bool IsWindows => Space.Id == SpacesController.WindowsSpace;
    public bool IsClosed => State == SpaceState.Closed;
    public bool CanFocus => State != SpaceState.Focused && (Windows.Any(w => w.IsOpen) || Reopenable > 0);

    /// <summary>Remembered windows closed now that can be opened again on this PC.</summary>
    public int Reopenable { get; }

    /// <summary>Some windows are open, others can be opened again ("Mở lại 2 cửa sổ còn thiếu").</summary>
    public bool CanReopen => Reopenable > 0 && Windows.Any(w => w.IsOpen);
    public string ReopenText => $"Mở lại {Reopenable} cửa sổ còn thiếu";

    public string ActionText => Windows.Any(w => w.IsOpen) ? "Tập trung" : $"Mở lại {Reopenable} cửa sổ";
}

/// <summary>An app whose windows stay on screen whatever space is focused (Slack, Helm, music).</summary>
/// <param name="Example">A window of the app open now (to tell apps apart in the picker), or null.</param>
public sealed record SharedApp(AppKind Kind, string Name, string Exe = "", string? Example = null)
{
    public Symbol Icon => SpaceText.Icon(Kind);
    public string Line => Example is null ? Exe : $"{Exe} · {Example}";
}

/// <summary>A window open now that is in no space.</summary>
public sealed class LooseRow(LooseWindow window)
{
    public LooseWindow Window { get; } = window;
    public Symbol Icon => SpaceText.Icon(Window.Kind);
    public string Title => Window.Title;
    public string App => Window.App;
}

/// <summary>The Spaces page, over the backend (the engine, or the Gallery's demo).</summary>
public sealed partial class SpacesViewModel : ObservableObject
{
    public SpacesViewModel(ISpacesBackend backend)
    {
        Backend = backend;
        Refresh();
        backend.Changed += Refresh;
    }

    public ISpacesBackend Backend { get; }

    public ObservableCollection<SpaceCard> Spaces { get; } = [];

    [ObservableProperty]
    private IReadOnlyList<SharedApp> _shared = [];

    [ObservableProperty]
    private IReadOnlyList<LooseRow> _loose = [];

    /// <summary>Apps of open windows that could join "always shown".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoSharedCandidates))]
    private IReadOnlyList<SharedApp> _sharedCandidates = [];

    public bool NoSharedCandidates => SharedCandidates.Count == 0;

    public int HiddenOthers => Backend.HiddenCount;

    public string? Problem => Backend.Problem;

    /// <summary>What the last export or import did (null: nothing to say).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string? _notice;

    public bool HasNotice => Notice is not null;
    public bool HasProblem => Problem is not null;

    public bool IsFirstRun => Spaces.Count == 0;
    public bool HasSpaces => Spaces.Count > 0;
    public bool HasLoose => Loose.Count > 0;

    public SpaceCard? Focused => Spaces.FirstOrDefault(s => s.IsFocused);
    public bool HasFocus => Focused is not null;
    public bool NoFocus => HasSpaces && Focused is null && !WindowsFocused;

    /// <summary>The "Windows" space is focused: the spaces' windows are hidden, everything else is on screen.</summary>
    [ObservableProperty]
    private bool _windowsFocused;

    public string FocusLine => Focused is { } f
        ? $"{f.Windows.Count(w => w.IsOpen)} cửa sổ trên màn hình · ẩn {HiddenOthers} cửa sổ khác · Ctrl+Alt+0 để thoát"
        : "";

    public string CountsLine
    {
        get
        {
            if (Spaces.Count == 0) return "";
            var running = Spaces.Count(s => !s.IsClosed);
            var notes = Spaces.Where(s => !s.IsFocused).Sum(s => s.Notifications);
            var line = $"{Spaces.Count} spaces · {running} đang chạy";
            return notes > 0 ? line + $" · {notes} thông báo ở space khác" : line;
        }
    }

    /// <summary>The "always shown" picker should open.</summary>
    public event Action? SharedPickerRequested;

    [RelayCommand]
    private void PickShared() => SharedPickerRequested?.Invoke();

    /// <summary>The editor sheet should open for this space (null: a new one).</summary>
    public event Action<SpaceCard?>? EditRequested;

    public void Refresh()
    {
        Spaces.Clear();
        foreach (var card in Backend.Cards()) Spaces.Add(card);
        Shared = Backend.Shared();
        var loose = Backend.Loose();
        Loose = loose.Select(l => new LooseRow(l)).ToList();
        SharedCandidates = Backend.SharedCandidates();
        WindowsFocused = Backend.WindowsCard().IsFocused;
        foreach (var name in new[] { nameof(IsFirstRun), nameof(HasSpaces), nameof(HasLoose), nameof(Focused), nameof(HasFocus), nameof(NoFocus),
                     nameof(FocusLine), nameof(CountsLine), nameof(HiddenOthers), nameof(Problem), nameof(HasProblem), nameof(NoFocus) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void Edit(SpaceCard? card)
    {
        if (card?.IsWindows != true) EditRequested?.Invoke(card);
    }

    [RelayCommand]
    private void FocusWindows() => Backend.Focus(SpacesController.WindowsSpace);

    [RelayCommand]
    private void NewSpace() => EditRequested?.Invoke(null);

    [RelayCommand]
    private void Focus(SpaceCard card) => Backend.Focus(card.Id);

    [RelayCommand]
    private void LeaveFocus() => Backend.Leave();

    [RelayCommand]
    private void Reopen(SpaceCard card) => Backend.Reopen(card.Id);

    [RelayCommand]
    private void RemoveShared(SharedApp app) => Backend.RemoveShared(app.Exe);

    [RelayCommand]
    private void AddShared(SharedApp app) => Backend.AddShared(app.Exe);

    /// <summary>Puts a loose window in a space (from its "Thêm vào…" menu).</summary>
    public void AddLooseTo(LooseRow row, SpaceCard space) => Backend.AddWindow(space.Id, row.Window.Handle);
}
