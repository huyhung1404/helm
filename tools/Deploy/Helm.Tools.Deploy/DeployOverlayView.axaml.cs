using Avalonia.Controls;
using Avalonia.Input;

namespace Helm.Tools.Deploy;

/// <summary>The batch's floating bar (see the XAML). <see cref="DragRequested"/>: the card (not a button) was pressed.</summary>
public partial class DeployOverlayView : UserControl
{
    public DeployOverlayView() : this(DeployDemo.Overlay(DeployDemoStage.Running))
    {
    }

    public DeployOverlayView(DeployOverlayModel model)
    {
        DataContext = model;
        InitializeComponent();
        OpenCard.PointerPressed += OnCardPressed;
        CollapsedCard.PointerPressed += OnCardPressed;
        // A double click on the card opens or collapses it.
        OpenCard.DoubleTapped += (_, _) => model.ToggleCommand.Execute(null);
        CollapsedCard.DoubleTapped += (_, _) => model.ToggleCommand.Execute(null);
    }

    /// <summary>The window may move with the mouse.</summary>
    public event EventHandler<PointerPressedEventArgs>? DragRequested;

    private void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
        DragRequested?.Invoke(this, e);
    }
}
