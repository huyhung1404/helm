using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// What the floating add opens (<see cref="WalletView"/>): a quick add with Chi / Thu, the categories used most and the
/// day. It closes once a transaction is saved; "Đủ chi tiết" closes it and opens the whole form with what was typed.
/// </summary>
public partial class QuickAddSheet : UserControl
{
    private readonly WalletViewModel? _viewModel;
    private readonly Action? _close;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public QuickAddSheet() => InitializeComponent();

    public QuickAddSheet(WalletViewModel viewModel, Action close)
    {
        _viewModel = viewModel;
        _close = close;
        viewModel.ResetQuick();
        DataContext = viewModel;
        InitializeComponent();
        AttachedToVisualTree += (_, _) =>
        {
            viewModel.QuickAdded += OnAdded;
            // The cursor waits in the box.
            Dispatcher.UIThread.Post(() => Box.Focus(), DispatcherPriority.Loaded);
        };
        DetachedFromVisualTree += (_, _) => viewModel.QuickAdded -= OnAdded;
    }

    private void OnAdded() => _close?.Invoke();

    private void Kind_Changed(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || sender is not RadioButton { IsChecked: true } button) return;
        _viewModel.QuickIsIncome = ReferenceEquals(button, Income);
        Title.Text = _viewModel.QuickIsIncome ? "Tiền vào" : "Khoản chi";
        Box.PlaceholderText = _viewModel.QuickIsIncome ? "2tr lương thưởng" : "45k cà phê";
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();

    private void Details_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        var income = _viewModel.QuickIsIncome;
        if (income && !_viewModel.QuickText.TrimStart().StartsWith('+') && _viewModel.QuickText.Trim().Length > 0) _viewModel.QuickText = "+" + _viewModel.QuickText.Trim();
        _close?.Invoke();
        _viewModel.OpenQuickOptionsCommand.Execute(null);
    }
}
