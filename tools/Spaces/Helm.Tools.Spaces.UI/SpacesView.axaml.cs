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

    /// <summary>✕ on a space: asks in a small menu, then closes every window of it (for good; they open again next time).</summary>
    private void CloseAll_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SpaceCard card } button) return;
        var open = card.Windows.Count(w => w.IsOpen);
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var close = new MenuItem { Header = $"Đóng hẳn {open} cửa sổ của {card.Name}" };
        close.Click += (_, _) => Model.Backend.CloseAll(card.Id);
        menu.Items.Add(close);
        menu.Items.Add(new MenuItem { Header = "Lần sau mở space, Helm mở lại chúng ở đúng chỗ. App có thể hỏi lưu.", IsEnabled = false });
        menu.ShowAt(button);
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

    /// <summary>The gear: Spaces' settings, in a sheet over the page.</summary>
    private void Gear_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => OpenSettings();

    public void OpenSettings()
    {
        _sheet?.Close();
        var view = new SpacesSettingsView(Model);
        var sheet = Sheet.Show(this, view, width: 480);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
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
