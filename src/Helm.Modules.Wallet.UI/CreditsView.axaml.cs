using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Helm.Modules.Wallet.Ui;

/// <summary>The Tín dụng tab of <see cref="WalletView"/>: credit cards and loans; a row opens its <see cref="CreditSheet"/>.</summary>
public partial class CreditsView : UserControl
{
    private readonly WalletViewModel? _wallet;
    private readonly Action<string?>? _open;

    /// <summary>For the XAML loader and the previewer only.</summary>
    public CreditsView() => InitializeComponent();

    /// <param name="open">Opens a credit's sheet (null: a new one).</param>
    public CreditsView(WalletViewModel wallet, Action<string?> open)
    {
        _wallet = wallet;
        _open = open;
        DataContext = wallet;
        InitializeComponent();
    }

    private void Add_Click(object? sender, RoutedEventArgs e) => _open?.Invoke(null);

    private void Open_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CreditRow row }) _open?.Invoke(row.Id);
    }

    private void Avatar_Click(object? sender, RoutedEventArgs e)
    {
        if (_wallet is not null && sender is Button { DataContext: CreditRow row } button) PhotoMenu.Show(_wallet, row.Face, button);
    }
}

/// <summary>A tap on an account's or a credit's picture: pick one, take one (the phone), or go back to the initials.</summary>
internal static class PhotoMenu
{
    public static void Show(WalletViewModel wallet, AccountFace face, Control anchor)
    {
        if (!wallet.CanSetAccountPhotos) return;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        menu.Items.Add(new MenuItem { Header = "Chọn ảnh…", Command = wallet.PickAccountPhotoCommand, CommandParameter = face });
        if (wallet.CanTakeAccountPhoto) menu.Items.Add(new MenuItem { Header = "Chụp ảnh", Command = wallet.TakeAccountPhotoCommand, CommandParameter = face });
        if (face.HasPhoto) menu.Items.Add(new MenuItem { Header = "Bỏ ảnh", Command = wallet.RemoveAccountPhotoCommand, CommandParameter = face });
        menu.ShowAt(anchor);
    }
}
