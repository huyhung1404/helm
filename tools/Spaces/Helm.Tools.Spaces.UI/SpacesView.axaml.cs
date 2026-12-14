using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Helm.Core.Ui;

namespace Helm.Tools.Spaces;

/// <summary>The Spaces page (see the XAML): "narrow" below 720 px, the editor in a sheet over the page.</summary>
public partial class SpacesView : UserControl
{
    private SheetHandle? _sheet;

    public SpacesView() : this(SpacesDemo.Page(SpacesDemoStage.Focused))
    {
    }

    public SpacesView(SpacesViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        model.EditRequested += OpenEditor;
        model.SharedPickerRequested += OpenSharedPicker;
        // The sheet sits over the window: it goes with the page.
        DetachedFromVisualTree += (_, _) => { _sheet?.Close(); _sheet = null; };
    }

    private SpacesViewModel Model => (SpacesViewModel)DataContext!;

    /// <summary>The editor of a space (null: a new one), in a sheet over the page.</summary>
    public void OpenEditor(SpaceCard? card)
    {
        _sheet?.Close();
        var model = new SpaceEditorModel(Model.Backend, card);
        var view = new SpaceEditorView(model);
        var sheet = Sheet.Show(this, view, width: 520);
        model.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    /// <summary>"Thêm vào…" on a loose window: a menu of the spaces.</summary>
    private void AddLoose_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LooseRow row } button) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var space in Model.Spaces)
        {
            var item = new MenuItem { Header = space.Name };
            item.Click += (_, _) => Model.AddLooseTo(row, space);
            menu.Items.Add(item);
        }
        var create = new MenuItem { Header = "Space mới…" };
        create.Click += (_, _) => OpenEditor(null);
        menu.Items.Add(create);
        menu.ShowAt(button);
    }

    /// <summary>The gear: carry the spaces to another Helm (a file), or bring them in.</summary>
    private void Gear_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var export = new MenuItem { Header = "Xuất space ra tệp…" };
        export.Click += async (_, _) => await ExportAsync();
        var import = new MenuItem { Header = "Nhập space từ tệp…" };
        import.Click += async (_, _) => await ImportAsync();
        menu.Items.Add(export);
        menu.Items.Add(import);
        menu.Items.Add(new Separator());
        var mute = new MenuItem
        {
            Header = "Tắt thông báo của app đang bị ẩn",
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = Model.Backend.MuteHidden,
        };
        mute.Click += (_, _) => Model.Backend.MuteHidden = !Model.Backend.MuteHidden;
        menu.Items.Add(mute);
        menu.ShowAt(GearButton);
    }

    private async Task ExportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Xuất space",
            SuggestedFileName = $"spaces-{DateTime.Now:yyyy-MM-dd}.json",
            DefaultExtension = "json",
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Spaces") { Patterns = ["*.json"] }],
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        Model.Notice = await Model.Backend.ExportAsync(stream);
    }

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Nhập space",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Spaces") { Patterns = ["*.json"] }],
        });
        if (files.FirstOrDefault() is not { } file) return;
        await using var stream = await file.OpenReadAsync();
        try
        {
            Model.Notice = await Model.Backend.ImportAsync(stream);
        }
        catch (System.Text.Json.JsonException)
        {
            Model.Notice = "Tệp này không phải tệp space của Helm.";
        }
    }

    /// <summary>"Thêm app": the picker of apps, in a sheet over the page.</summary>
    public void OpenSharedPicker()
    {
        _sheet?.Close();
        var view = new SharedPickerView(Model);
        var sheet = Sheet.Show(this, view, width: 480);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < 720;
        Classes.Set("narrow", narrow);
        // A phone: the first-run steps stack, "Leave focus" goes under the name.
        Steps.Columns = narrow ? 1 : 3;
        Thickness[] wide = [new(0, 0, 8, 0), new(4, 0, 4, 0), new(8, 0, 0, 0)];
        for (var i = 0; i < Steps.Children.Count; i++) Steps.Children[i].Margin = narrow ? new Thickness(0, 0, 0, 8) : wide[i];
        Grid.SetRow(LeaveButton, narrow ? 1 : 0);
        Grid.SetColumn(LeaveButton, narrow ? 1 : 2);
        LeaveButton.Margin = narrow ? new Thickness(0, 12, 0, 0) : new Thickness(12, 0, 0, 0);
        LeaveButton.HorizontalAlignment = narrow ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Stretch;
    }
}
