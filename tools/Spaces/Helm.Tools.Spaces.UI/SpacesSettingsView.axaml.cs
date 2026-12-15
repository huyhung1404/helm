using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Helm.Tools.Spaces;

/// <summary>Spaces' settings (see the XAML), shown in a sheet over the page. Changes apply at once.</summary>
public partial class SpacesSettingsView : UserControl
{
    private bool _loading = true;

    public SpacesSettingsView() : this(SpacesDemo.Page(SpacesDemoStage.Focused))
    {
    }

    public SpacesSettingsView(SpacesViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        var backend = model.Backend;
        (backend.HotkeyStyle switch { "AltShift" => AltShift, "CtrlAltShift" => CtrlAltShift, _ => CtrlAlt }).IsChecked = true;
        OverlaySwitch.IsChecked = backend.ShowOverlay;
        MuteSwitch.IsChecked = backend.MuteHidden;
        ClaudeSwitch.IsChecked = backend.ClaudeHooks;
        ExtensionPath.Text = backend.ExtensionFolder ?? "";
        ShowExtensionState();
        // The extension may be added while the sheet is open: its state is read again every couple of seconds.
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => ShowExtensionState();
        AttachedToVisualTree += (_, _) =>
        {
            _loading = true;
            ScreenBox.ItemsSource = ScreenNames();
            ScreenBox.SelectedIndex = Math.Min(backend.OverlayScreen, ScreenBox.ItemCount - 1);
            _loading = false;
            timer.Start();
        };
        DetachedFromVisualTree += (_, _) => timer.Stop();
        _loading = false;
    }

    public event Action? CloseRequested;

    private bool? _connected;

    /// <summary>"Đã kết nối" while the extension reported in the last 3 minutes (it reports at least once a minute).</summary>
    private void ShowExtensionState()
    {
        var connected = Model.Backend.ExtensionSeen is { } seen && DateTimeOffset.Now - seen < TimeSpan.FromMinutes(3);
        if (_connected == connected) return;
        _connected = connected;
        ExtensionState.Text = connected ? "Đã kết nối" : "Chưa kết nối";
        // A resource is looked up once the view is in the window: before that FindResource gives UnsetValue (crashed 0.1.2).
        ExtensionState.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(connected ? "HelmSuccess" : "HelmSecondaryText"));
    }

    private SpacesViewModel Model => (SpacesViewModel)DataContext!;

    /// <summary>"Màn hình chính", then the others from left to right with their size.</summary>
    private List<string> ScreenNames()
    {
        var names = new List<string> { "Màn hình chính" };
        if (TopLevel.GetTopLevel(this)?.Screens is { } screens)
        {
            var all = screens.All.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
            for (var i = 0; i < all.Count; i++)
                names.Add($"Màn hình {i + 1} · {all[i].Bounds.Width}×{all[i].Bounds.Height}" + (all[i].IsPrimary ? " (chính)" : ""));
        }
        return names;
    }

    private void Keys_Changed(object? sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { IsChecked: true, Name: { } name }) return;
        Model.Backend.HotkeyStyle = name;
        Model.Refresh();
    }

    private void Overlay_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_loading) Model.Backend.ShowOverlay = OverlaySwitch.IsChecked == true;
    }

    private void Screen_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ScreenBox.SelectedIndex >= 0) Model.Backend.OverlayScreen = ScreenBox.SelectedIndex;
    }

    private void Claude_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_loading) Model.Backend.ClaudeHooks = ClaudeSwitch.IsChecked == true;
    }

    private void OpenExtension_Click(object? sender, RoutedEventArgs e)
    {
        if (Model.Backend.ExtensionFolder is { } folder) Model.Backend.OpenFolder(folder);
    }

    private void Mute_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_loading) Model.Backend.MuteHidden = MuteSwitch.IsChecked == true;
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Xuất space",
            SuggestedFileName = $"spaces-{DateTime.Now:yyyy-MM-dd}.json",
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType("Spaces") { Patterns = ["*.json"] }],
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        Model.Notice = await Model.Backend.ExportAsync(stream);
        CloseRequested?.Invoke();
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Nhập space",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Spaces") { Patterns = ["*.json"] }],
        });
        if (files.FirstOrDefault() is not { } picked) return;
        await using var stream = await picked.OpenReadAsync();
        try
        {
            Model.Notice = await Model.Backend.ImportAsync(stream);
        }
        catch (System.Text.Json.JsonException)
        {
            Model.Notice = "Tệp này không phải tệp space của Helm.";
        }
        CloseRequested?.Invoke();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}
