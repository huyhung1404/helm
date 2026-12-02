using CommunityToolkit.Mvvm.Input;

namespace Helm.Modules.Wallet;

// The accounts' pictures: picked (or taken on the phone) for a bank account, a wallet, cash; shown by the stock-take's
// rows and the overview's money card.
public sealed partial class WalletViewModel
{
    private readonly IGoalPhotos? _photos;
    private readonly CheckBook? _checkBook;

    /// <summary>Every account's face (its picture or initials), one instance per account.</summary>
    public AccountFaces Faces { get; }

    /// <summary>A picture can be given to an account here (a picker, and somewhere to keep it).</summary>
    public bool CanSetAccountPhotos => _photos is not null && Faces.Book is { HasPhotos: true };

    public bool CanTakeAccountPhoto => CanSetAccountPhotos && _photos!.CanTakePhoto;

    [RelayCommand]
    private Task PickAccountPhotoAsync(AccountFace? face) => SetAccountPhotoAsync(face, camera: false);

    [RelayCommand]
    private Task TakeAccountPhotoAsync(AccountFace? face) => SetAccountPhotoAsync(face, camera: true);

    [RelayCommand]
    private void RemoveAccountPhoto(AccountFace? face)
    {
        if (face is null || Faces.Book is not { } book) return;
        Faces.ShowNow(face.Account, null);
        book.RemovePhoto(face.Account);
    }

    private async Task SetAccountPhotoAsync(AccountFace? face, bool camera)
    {
        if (face is null || _photos is null || Faces.Book is not { HasPhotos: true } book) return;
        try
        {
            if (await (camera ? _photos.TakeAsync() : _photos.PickAsync()) is not { } picture) return;
            Faces.ShowNow(face.Account, picture);
            await book.SetPhotoAsync(face.Account, picture);
            ShowToast($"Đã đổi ảnh của {face.Name}");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or UnauthorizedAccessException)
        {
            ShowToast("Không đọc được ảnh này: " + ex.Message);
        }
    }
}
