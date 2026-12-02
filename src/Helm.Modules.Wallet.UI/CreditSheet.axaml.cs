using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// A credit card's or a loan's sheet (from the Tín dụng tab or its overview card), or a new one (the tab's add, the
/// overview's add card): its numbers and schedule, or the form.
/// </summary>
public partial class CreditSheet : UserControl
{
    private readonly WalletViewModel? _wallet;
    private readonly Action? _close;
    private string? _id;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public CreditSheet() => InitializeComponent();

    /// <param name="id">The credit; null: a new one (the form).</param>
    public CreditSheet(WalletViewModel wallet, string? id, Action close)
    {
        _wallet = wallet;
        _id = id;
        _close = close;
        InitializeComponent();
        AmountGrouping.Attach(this);
        if (id is null) Edit();
        else ShowDetail();
        AttachedToVisualTree += (_, _) => wallet.CreditSaved += OnSaved;
        DetachedFromVisualTree += (_, _) => wallet.CreditSaved -= OnSaved;
    }

    private void OnSaved()
    {
        // A new one saved: the sheet's work is done; an edit goes back to the credit.
        if (_id is null) _close?.Invoke();
        else ShowDetail();
    }

    private void ShowDetail()
    {
        if (_wallet is null || _id is null || _wallet.CreditRowFor(_id) is not { } row)
        {
            _close?.Invoke();
            return;
        }
        DetailPart.DataContext = row;
        DetailPart.IsVisible = true;
        FormPart.IsVisible = false;
        CloseCreditButton.Content = row.IsClosed ? "Mở lại" : row.IsCard ? "Đóng thẻ" : row.IsRevolving ? "Ngừng dùng" : "Đã tất toán";
    }

    private void Edit()
    {
        if (_wallet is null) return;
        var form = _wallet.BeginCredit(_id);
        FormPart.DataContext = form;
        FormTitle.Text = form.IsNew ? "Khoản tín dụng mới" : "Sửa " + form.Name;
        FormPart.IsVisible = true;
        DetailPart.IsVisible = false;
    }

    private void Avatar_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is not null && DetailPart.DataContext is CreditRow row && sender is Control anchor) PhotoMenu.Show(_wallet, row.Face, anchor);
    }

    private void Edit_Click(object? sender, RoutedEventArgs e) => Edit();

    private void CancelEdit_Click(object? sender, RoutedEventArgs e)
    {
        if (_id is null) _close?.Invoke();
        else ShowDetail();
    }

    private void CloseCredit_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is null || _id is null || DetailPart.DataContext is not CreditRow row) return;
        _wallet.SetCreditClosed(_id, !row.IsClosed);
        _close?.Invoke();
    }

    private async void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is null || _id is null) return;
        if (await _wallet.DeleteCreditAsync(_id)) _close?.Invoke();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => _close?.Invoke();
}
