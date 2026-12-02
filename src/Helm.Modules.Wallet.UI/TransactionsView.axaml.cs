using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>Giao dịch, a tab of <see cref="WalletView"/>: the month's transactions by day, filtered and searched.</summary>
public partial class TransactionsView : UserControl
{
    private readonly WalletViewModel? _viewModel;
    private bool _syncing;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public TransactionsView() => InitializeComponent();

    public TransactionsView(WalletViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        AttachedToVisualTree += (_, _) =>
        {
            viewModel.PropertyChanged += OnChanged;
            SyncFilter();
        };
        DetachedFromVisualTree += (_, _) => viewModel.PropertyChanged -= OnChanged;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // A phone: the search on its own row, the filters under it on the left.
        var narrow = e.NewSize.Width < 620;
        Grid.SetColumn(Filters, narrow ? 0 : 1);
        Grid.SetRow(Filters, narrow ? 1 : 0);
        Filters.Margin = narrow ? new Avalonia.Thickness(0, 10, 0, 0) : new Avalonia.Thickness(10, 0, 0, 0);
        Filters.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WalletViewModel.FilterIndex)) SyncFilter();
    }

    private void Filter_Changed(object? sender, RoutedEventArgs e)
    {
        if (_syncing || _viewModel is null || sender is not RadioButton { IsChecked: true } button) return;
        _viewModel.FilterIndex = ReferenceEquals(button, FilterSpending) ? 1 : ReferenceEquals(button, FilterIncome) ? 2 : 0;
    }

    private void SyncFilter()
    {
        if (_viewModel is null) return;
        _syncing = true;
        (_viewModel.FilterIndex switch { 1 => FilterSpending, 2 => FilterIncome, _ => FilterAll }).IsChecked = true;
        _syncing = false;
    }
}
