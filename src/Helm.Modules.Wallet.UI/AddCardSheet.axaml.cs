using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>What the overview's add card opens: a bill, a fund or a goal.</summary>
public partial class AddCardSheet : UserControl
{
    private readonly Action<string>? _pick;
    private readonly Action? _close;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public AddCardSheet() => InitializeComponent();

    /// <param name="pick">"bill", "fund" or "goal".</param>
    public AddCardSheet(bool bills, bool funds, bool goals, Action<string> pick, Action close, bool credits = false)
    {
        _pick = pick;
        _close = close;
        InitializeComponent();
        Bill.IsVisible = bills;
        Fund.IsVisible = funds;
        Goal.IsVisible = goals;
        Credit.IsVisible = credits;
    }

    private void Pick_Click(object? sender, RoutedEventArgs e) =>
        _pick?.Invoke(ReferenceEquals(sender, Bill) ? "bill" : ReferenceEquals(sender, Fund) ? "fund" : ReferenceEquals(sender, Credit) ? "credit" : "goal");

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();
}
