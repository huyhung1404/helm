using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Deploy;

/// <summary>The Deploy page (see the XAML): tabs, and "narrow" below 720 px.</summary>
public partial class DeployView : UserControl
{
    public DeployView() : this(DeployDemo.Page(DeployDemoStage.Next))
    {
    }

    public DeployView(DeployViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        model.ChooseFolderRequested += async (_, _) => await ChooseFolderAsync();
        // The real page reads the repository and GitHub when it opens.
        if (model.IsLive) AttachedToVisualTree += (_, _) => _ = model.RefreshAsync();
    }

    private async Task ChooseFolderAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions { Title = "Thư mục repo Helm", AllowMultiple = false });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        Model.RepoFolder = path;
        await Model.SaveFolderCommand.ExecuteAsync(null);
    }

    private DeployViewModel Model => (DeployViewModel)DataContext!;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < 720;
        Classes.Set("narrow", narrow);
        // A phone: the tabs on their own line under the counts, on the left.
        Grid.SetRow(Tabs, narrow ? 1 : 0);
        Grid.SetColumn(Tabs, narrow ? 0 : 1);
        Tabs.Margin = narrow ? new Thickness(0, 10, 0, 0) : default;
    }

    private void Tab_Changed(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { IsChecked: true } tab || DataContext is null) return;
        Model.Tab = tab == VersionsTab ? DeployTab.Versions : tab == HistoryTab ? DeployTab.History : DeployTab.Batch;
        Scroller.Offset = default;
    }
}
