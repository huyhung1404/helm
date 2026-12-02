using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>Shares money the user paid with friends (a transaction's "Ứng trước, chia tiền"): a new session or an open one.</summary>
public partial class SplitFormSheet : UserControl
{
    private readonly Action? _close;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public SplitFormSheet() => InitializeComponent();

    public SplitFormSheet(SplitForm form, Action close)
    {
        _close = close;
        DataContext = form;
        InitializeComponent();
        AmountGrouping.Attach(this);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();
}
