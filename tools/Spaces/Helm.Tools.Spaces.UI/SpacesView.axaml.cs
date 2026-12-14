using Avalonia;
using Avalonia.Controls;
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
        // The sheet sits over the window: it goes with the page.
        DetachedFromVisualTree += (_, _) => { _sheet?.Close(); _sheet = null; };
    }

    private SpacesViewModel Model => (SpacesViewModel)DataContext!;

    /// <summary>The editor of a space (null: a new one), in a sheet over the page.</summary>
    public void OpenEditor(SpaceCard? card)
    {
        _sheet?.Close();
        var model = new SpaceEditorModel(card, Model.Loose.Select(l => l.Window).ToList());
        var view = new SpaceEditorView(model);
        var sheet = Sheet.Show(this, view, width: 520);
        model.CloseRequested += () => sheet?.Close();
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
