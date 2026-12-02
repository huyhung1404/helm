using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// A bill's sheet (<see cref="WalletView"/> opens it from the bill's card on the overview), or a new bill (from the add
/// card). Pays this month, edits, deletes; the add opens straight in the form and closes once saved.
/// </summary>
public partial class BillSheet : UserControl
{
    private readonly BillsViewModel? _bills;
    private readonly Action? _close;
    private BillRow? _row;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public BillSheet() => InitializeComponent();

    /// <param name="row">The bill; null: a new one.</param>
    public BillSheet(BillsViewModel bills, BillRow? row, Action close)
    {
        _bills = bills;
        _row = row;
        _close = close;
        DataContext = bills;
        InitializeComponent();
        AmountGrouping.Attach(this);
        if (row is null) bills.BeginAddCommand.Execute(null);
        else
        {
            bills.CancelEditCommand.Execute(null);
            row.IsAskingAmount = false;
        }
        bills.DismissMessageCommand.Execute(null);
        AttachedToVisualTree += (_, _) =>
        {
            bills.PropertyChanged += OnChanged;
            if (row is not null) row.PropertyChanged += OnChanged;
            Show();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            bills.PropertyChanged -= OnChanged;
            if (_row is not null) _row.PropertyChanged -= OnChanged;
            if (bills.IsEditing) bills.CancelEditCommand.Execute(null);
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        // A new bill saved: the sheet's work is done.
        if (_row is null && e.PropertyName == nameof(BillsViewModel.IsEditing) && _bills is { IsEditing: false })
        {
            _close?.Invoke();
            return;
        }
        Show();
    }

    private void Show()
    {
        if (_row is null)
        {
            Title.Text = "Hoá đơn mới";
            Detail.Text = "Khoản tới mỗi tháng: điện, internet, tiền nhà. Helm nhắc trước hạn.";
            RowPart.IsVisible = false;
            return;
        }
        Title.Text = _row.Name;
        Detail.Text = $"{_row.AmountText} · {_row.DueText} · {_row.StateText}";
        AskAmount.IsVisible = _row.IsAskingAmount;
        PayButton.IsVisible = _row.CanPay;
        if (_row.IsAskingAmount && PayBox.Text != _row.PayAmount) PayBox.Text = _row.PayAmount;
    }

    private void Pay_Click(object? sender, RoutedEventArgs e)
    {
        if (_row is null) return;
        if (_row.IsAskingAmount) _row.PayAmount = PayBox.Text ?? "";
        _row.PayCommand.Execute(null);
        if (_row.IsAskingAmount) PayBox.Focus();
    }

    private void CancelPay_Click(object? sender, RoutedEventArgs e) => _row?.CancelPayCommand.Execute(null);

    private void Edit_Click(object? sender, RoutedEventArgs e) => _row?.EditCommand.Execute(null);

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        _row?.DeleteCommand.Execute(null);
        // Deleted: the card goes; Hoàn tác stays on the page's notice.
        _close?.Invoke();
    }

    private void CancelEdit_Click(object? sender, RoutedEventArgs e)
    {
        _bills?.CancelEditCommand.Execute(null);
        if (_row is null) _close?.Invoke();
    }

    private void Save_Click(object? sender, RoutedEventArgs e) => _bills?.SaveEditCommand.Execute(null);

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();
}
