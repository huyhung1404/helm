using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>A split session's sheet (its overview card, a transaction of it): who paid back; close, reopen, delete.</summary>
public partial class SplitSheet : UserControl
{
    private readonly WalletViewModel? _wallet;
    private readonly SplitRow? _row;
    private readonly Action? _close;

    /// <summary>A person's first letter, in their circle.</summary>
    public static IValueConverter Initial { get; } = new FuncValueConverter<string?, string>(n => n is { Length: > 0 } s ? s.Trim()[..1].ToUpperInvariant() : "?");

    /// <summary>For the XAML loader and the previewer only.</summary>
    public SplitSheet() => InitializeComponent();

    public SplitSheet(WalletViewModel wallet, SplitRow row, Action close)
    {
        _wallet = wallet;
        _row = row;
        _close = close;
        DataContext = row;
        InitializeComponent();
        Eyebrow.Text = row.IsOpen ? "CHIA TIỀN · ĐANG CHỜ" : "CHIA TIỀN · ĐÃ ĐÓNG";
    }

    private void CloseSplit_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is null || _row is null) return;
        _wallet.CloseSplit(_row.Id);
        _close?.Invoke();
    }

    private void Reopen_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is null || _row is null) return;
        _wallet.ReopenSplit(_row.Id);
        _close?.Invoke();
    }

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is null || _row is null) return;
        if (await _wallet.DeleteSplitAsync(_row.Id)) _close?.Invoke();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();
}
