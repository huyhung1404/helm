using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// Kiểm kê, a tab of <see cref="WalletView"/> (<see cref="ChecksViewModel"/>): the totals, the money held in goals, every
/// transaction waiting for a category (one tap files it, as on the overview), then one card per account.
/// </summary>
public partial class ChecksView : UserControl
{
    private readonly WalletViewModel? _wallet;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public ChecksView() => InitializeComponent();

    public ChecksView(ChecksViewModel viewModel, WalletViewModel wallet)
    {
        _wallet = wallet;
        DataContext = viewModel;
        InitializeComponent();
        AmountGrouping.Attach(this);
        AttachedToVisualTree += (_, _) =>
        {
            wallet.ToCategorize.CollectionChanged += OnToTagChanged;
            wallet.PropertyChanged += OnWalletChanged;
            ShowToTag();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            wallet.ToCategorize.CollectionChanged -= OnToTagChanged;
            wallet.PropertyChanged -= OnWalletChanged;
        };
    }

    /// <summary>A tap on an account's picture: pick one, take one (the phone), or go back to the initials.</summary>
    private void Avatar_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_wallet is not null && sender is Button { DataContext: CheckRow row } button) PhotoMenu.Show(_wallet, row.Face, button);
    }

    private void OnToTagChanged(object? sender, NotifyCollectionChangedEventArgs e) => Dispatcher.UIThread.Post(ShowToTag);

    private void OnWalletChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WalletViewModel.MoreToCategorizeText)) Dispatcher.UIThread.Post(ShowToTag);
    }

    private void ShowToTag()
    {
        if (_wallet is null) return;
        var waiting = _wallet.ToCategorize.ToList();
        ToTagPart.IsVisible = waiting.Count > 0;
        ToTagCount.Text = waiting.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (ToTagList.ItemsSource is not IReadOnlyList<TransactionRow> old || !old.SequenceEqual(waiting)) ToTagList.ItemsSource = waiting;
        ToTagMore.Text = _wallet.MoreToCategorizeText;
        ToTagMore.IsVisible = _wallet.HasMoreToCategorize;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // A phone: what Helm counts and what is there side by side, the difference on its own line under them.
        var narrow = e.NewSize.Width < 620;
        Totals.ColumnDefinitions = new ColumnDefinitions(narrow ? "*,*" : "*,*,*");
        Totals.RowDefinitions = new RowDefinitions(narrow ? "Auto,Auto" : "Auto");
        Totals.RowSpacing = narrow ? 14 : 0;
        Grid.SetColumn(GapPart, narrow ? 0 : 2);
        Grid.SetRow(GapPart, narrow ? 1 : 0);
        Grid.SetColumnSpan(GapPart, narrow ? 2 : 1);
        foreach (var text in Totals.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("stat"))) text.FontSize = narrow ? 19 : 26;
    }
}
