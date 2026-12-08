using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Helm.Core.Ui;

namespace Helm.Tools.Flow;

/// <summary>
/// Flow's page: the flows, then Now beside the waterfall (both matter as much). Below 720 px it narrows for a phone:
/// Now and the waterfall take turns under two tabs. A node opens in a sheet.
/// </summary>
public partial class FlowView : UserControl
{
    private const double Narrow = 720;
    private SheetHandle? _sheet;
    private bool _narrow;

    /// <summary>For the XAML compiler; Helm makes the page with its view model.</summary>
    public FlowView() => InitializeComponent();

    public FlowView(FlowViewModel model) : this()
    {
        DataContext = model;
        model.NodeRequested += OpenNode;
        model.ScrollRequested += id => Waterfall.ScrollTo(id);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FlowViewModel.Filter)) ShowFilter();
        };
        Waterfall.NodeInvoked += node => Model?.Choose(node);
    }

    private FlowViewModel? Model => DataContext as FlowViewModel;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < Narrow;
        if (narrow == _narrow && e.PreviousSize.Width > 0) return;
        _narrow = narrow;
        Classes.Set("narrow", narrow);
        Page.Margin = narrow ? new Thickness(16, 18, 16, 12) : new Thickness(40, 28, 40, 24);
        Grid.SetColumn(StateTabs, narrow ? 0 : 1);
        Grid.SetRow(StateTabs, narrow ? 1 : 0);
        StateTabs.Margin = narrow ? new Thickness(0, 8, 0, 0) : default;
        FirstRunSteps.Columns = narrow ? 1 : 3;
        PhoneTabs.IsVisible = narrow;
        Body.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : "360,*");
        Grid.SetColumn(WaterfallPart, narrow ? 0 : 1);
        Waterfall.Compact = narrow;
        ShowParts();
    }

    private void ShowParts()
    {
        NowPart.IsVisible = !_narrow || NowTab.IsChecked == true;
        WaterfallPart.IsVisible = !_narrow || WaterfallTab.IsChecked == true;
    }

    private void Part_Changed(object? sender, RoutedEventArgs e) => ShowParts();

    private void Flow_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: FlowCard card }) Model?.Open(card.Id);
    }

    private void NewFlow_Click(object? sender, RoutedEventArgs e)
    {
        NewFlowBox.IsVisible = !NewFlowBox.IsVisible;
        if (NewFlowBox.IsVisible) NewFlowTitle.Focus();
    }

    private void Created_Click(object? sender, RoutedEventArgs e)
    {
        // The command ran first: a created flow cleared the title.
        if (Model?.NewFlowTitle.Length == 0) NewFlowBox.IsVisible = false;
    }

    private void NowNode_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NowNode item }) Reveal(item.Node);
    }

    private void Branch_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NowBranch { Item.Tail: { } tail } }) Reveal(tail);
    }

    /// <summary>From Now to the node in the waterfall (a phone switches to it), with its sheet.</summary>
    private void Reveal(FlowNode node)
    {
        if (_narrow) WaterfallTab.IsChecked = true;
        Model?.Reveal(node);
    }

    private void Filter_Click(object? sender, RoutedEventArgs e)
    {
        var filter = sender == DecisionsFilter ? FlowFilter.Decisions : sender == DroppedFilter ? FlowFilter.Dropped : FlowFilter.Open;
        Model?.SetFilter(filter);
        ShowFilter();
    }

    private void ShowFilter()
    {
        var filter = Model?.Filter ?? FlowFilter.None;
        DecisionsFilter.IsChecked = filter == FlowFilter.Decisions;
        DroppedFilter.IsChecked = filter == FlowFilter.Dropped;
        OpenFilter.IsChecked = filter == FlowFilter.Open;
    }

    private void OpenNode(FlowNode node)
    {
        if (Model is not { } model) return;
        _sheet?.Close();
        var view = new NodeSheetView(model.NodeModel(node));
        var sheet = Sheet.Show(this, view, width: 460);
        view.CloseRequested += () => sheet?.Close();
        _sheet = sheet;
    }
}
