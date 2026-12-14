using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Helm.Tools.Spaces;

/// <summary>The "always shown" picker (see the XAML), shown in a sheet over the page.</summary>
public partial class SharedPickerView : UserControl
{
    public SharedPickerView() : this(SpacesDemo.Page(SpacesDemoStage.Normal))
    {
    }

    public SharedPickerView(SpacesViewModel model)
    {
        DataContext = model;
        InitializeComponent();
    }

    public event Action? CloseRequested;

    private SpacesViewModel Model => (SpacesViewModel)DataContext!;

    private void Pick_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SharedApp app }) Model.AddSharedCommand.Execute(app);
    }

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "App luôn hiện",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("App") { Patterns = ["*.exe"] }],
        });
        if (files.FirstOrDefault()?.Name is { Length: > 0 } exe) Model.Backend.AddShared(exe);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}
