using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;

namespace Helm.Tools.Spaces;

/// <summary>Words and icons shared by the page, the editor and the overlay.</summary>
public static class SpaceText
{
    public static string Hotkey(int n) => n is >= 1 and <= 9 ? $"Ctrl+Alt+{n}" : "Chưa có phím";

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
    public string? LaunchLine => Window.Rule.Launch is { } l ? "Mở lại bằng: " + l : "Chỉ gom khi đã mở (không tự mở được)";
    public bool IsOpen => Window.IsOpen;
    public string StateText => Window.IsOpen ? "" : "chưa mở";
    public int Badge => Window.Notifications;
    public bool HasBadge => Window.Notifications > 0;
    public string BadgeText => Window.Source == NotificationSource.Claude && Window.Notifications > 0 ? "Claude" : Window.Notifications.ToString();
    public string? Note => Window.Note;
    public bool HasNote => Window.Note is not null;
}

/// <summary>One space on the page: its windows, state on this PC, notifications and layout.</summary>
public sealed partial class SpaceCard : ObservableObject
{
    public SpaceCard(Space space, SpaceState state, IReadOnlyList<WindowNow> windows, IReadOnlyList<ScreenLayout> layouts, DateTimeOffset lastUsed, DateTimeOffset now)
    {
        Space = space;
        State = state;
        Windows = windows.Select(w => new WindowRow(w)).ToList();
        Layouts = layouts;
        var open = windows.Count(w => w.IsOpen);
        StateLine = state switch
        {
            SpaceState.Focused => $"Đang tập trung · {open}/{windows.Count} cửa sổ",
            SpaceState.Running => $"Đang chạy, ẩn · {open}/{windows.Count} cửa sổ",
            _ => $"Đã đóng · dùng {SpaceText.Ago(lastUsed, now)}",
        };
        var current = layouts.FirstOrDefault(l => l.IsCurrent);
        LayoutLine = current is null
            ? "Chưa có bố cục cho bộ màn hình này: lần đầu mở sẽ dùng bố cục gần nhất"
            : $"Bố cục {current.Screens} · lưu {SpaceText.Ago(current.Saved, now)}";
    }

    public Space Space { get; }
    public SpaceState State { get; }
    public IReadOnlyList<WindowRow> Windows { get; }
    public IReadOnlyList<ScreenLayout> Layouts { get; }

    public string Name => Space.Name;
    public string Initial => SpaceText.Initial(Space.Name);
    public Symbol Icon => SpaceText.SpaceIcon(Space.Icon);
    public IBrush Color => SpaceText.Brush(Space.Color);
    public string HotkeyText => SpaceText.Hotkey(Space.Hotkey);
    public string StateLine { get; }
    public string LayoutLine { get; }
    public int Notifications => Windows.Sum(w => w.Badge);
    public bool HasNotifications => Notifications > 0;
    public bool IsFocused => State == SpaceState.Focused;
    public bool IsClosed => State == SpaceState.Closed;
    public bool CanFocus => State != SpaceState.Focused;

    public string ActionText => State == SpaceState.Closed ? $"Mở {Windows.Count} cửa sổ" : "Tập trung";
}

/// <summary>An app whose windows stay on screen whatever space is focused (Slack, Helm, music).</summary>
public sealed record SharedApp(AppKind Kind, string Name)
{
    public Symbol Icon => SpaceText.Icon(Kind);
}

/// <summary>A window open now that is in no space.</summary>
public sealed class LooseRow(LooseWindow window)
{
    public LooseWindow Window { get; } = window;
    public Symbol Icon => SpaceText.Icon(Window.Kind);
    public string Title => Window.Title;
    public string App => Window.App;
}

/// <summary>The Spaces page.</summary>
public sealed partial class SpacesViewModel : ObservableObject
{
    public SpacesViewModel(IReadOnlyList<SpaceCard> spaces, IReadOnlyList<SharedApp> shared, IReadOnlyList<LooseWindow> loose, int hiddenOthers)
    {
        Spaces = new(spaces);
        Shared = shared;
        Loose = loose.Select(l => new LooseRow(l)).ToList();
        HiddenOthers = hiddenOthers;
    }

    public ObservableCollection<SpaceCard> Spaces { get; }
    public IReadOnlyList<SharedApp> Shared { get; }
    public IReadOnlyList<LooseRow> Loose { get; }
    public int HiddenOthers { get; }

    public bool IsFirstRun => Spaces.Count == 0;
    public bool HasSpaces => Spaces.Count > 0;
    public bool HasLoose => Loose.Count > 0;

    public SpaceCard? Focused => Spaces.FirstOrDefault(s => s.IsFocused);
    public bool HasFocus => Focused is not null;
    public bool NoFocus => HasSpaces && Focused is null;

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

    /// <summary>The editor sheet should open for this space (null: a new one).</summary>
    public event Action<SpaceCard?>? EditRequested;

    [RelayCommand]
    private void Edit(SpaceCard? card) => EditRequested?.Invoke(card);

    [RelayCommand]
    private void NewSpace() => EditRequested?.Invoke(null);

    [RelayCommand]
    private void Focus(SpaceCard card)
    {
        // Demo: the real page asks the engine; the overlay and this page follow its state.
    }

    [RelayCommand]
    private void LeaveFocus()
    {
    }
}
