using Avalonia.Controls;

namespace Helm.Tools.Spaces;

/// <summary>A space's editor (see the XAML), shown in a sheet over the page.</summary>
public partial class SpaceEditorView : UserControl
{
    public SpaceEditorView() : this(SpacesDemo.Editor())
    {
    }

    public SpaceEditorView(SpaceEditorModel model)
    {
        DataContext = model;
        InitializeComponent();
    }
}
