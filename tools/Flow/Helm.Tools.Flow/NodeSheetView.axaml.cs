using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Tools.Flow;

public partial class NodeSheetView : UserControl
{
    /// <summary>For the XAML compiler; the page makes it with its node.</summary>
    public NodeSheetView() => InitializeComponent();

    public NodeSheetView(NodeViewModel model) : this()
    {
        DataContext = model;
        model.Done += () => CloseRequested?.Invoke();
    }

    /// <summary>Done with the node (a change made, or Close).</summary>
    public event Action? CloseRequested;

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();
}
