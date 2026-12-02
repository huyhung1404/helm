using System.Collections.Concurrent;
using CommunityToolkit.Mvvm.ComponentModel;
using Helm.Core.Services;
using Helm.Core.Sync;

namespace Helm.Modules.Wallet;

/// <summary>
/// How an account looks (synced record in <c>wallet.accounts</c>, one per account): the picture the user gave it (a bank's
/// logo, a wallet's photo). An account without one shows its initials on its colour.
/// </summary>
public sealed record WalletAccountLook
{
    public string Bank { get; init; } = "";
    public string Account { get; init; } = "";
    public BlobRef? Photo { get; init; }
}

/// <summary>The accounts' pictures on top of Helm Sync. Callable from any thread.</summary>
public sealed class AccountBook
{
    public const string Collection = "wallet.accounts";

    private readonly ISyncedCollection<WalletAccountLook> _looks;
    private readonly BlobStore? _blobs;
    private readonly object _gate = new();

    public AccountBook(ISyncedCollection<WalletAccountLook> looks, BlobStore? blobs = null)
    {
        _looks = looks;
        _blobs = blobs;
        _looks.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A picture was set or removed, here or on another device (any thread).</summary>
    public event EventHandler? Changed;

    /// <summary>Whether accounts can have pictures here (the blob store is there; tests have none).</summary>
    public bool HasPhotos => _blobs is not null;

    /// <summary>The blobs a record names: it syncs after them.</summary>
    public static IEnumerable<string> PhotosOf(WalletAccountLook look) => look.Photo is { } photo ? [photo.Id] : [];

    /// <summary>One record per account, the same id on every device (two devices setting a picture keep the latest).</summary>
    public static string IdOf(MoneyAccount account) => "account:" + account.Bank + "|" + account.Account;

    public BlobRef? PhotoOf(MoneyAccount account) => _looks.Get(IdOf(account))?.Photo;

    /// <summary>Sets an account's picture (already made small by the platform); the old one is dropped.</summary>
    public async Task SetPhotoAsync(MoneyAccount account, byte[] picture, CancellationToken ct = default)
    {
        if (_blobs is null) return;
        using var content = new MemoryStream(picture);
        var blob = await _blobs.ImportAsync(content, null, ct).ConfigureAwait(false);
        lock (_gate)
        {
            var id = IdOf(account);
            var old = _looks.Get(id)?.Photo;
            _looks.Upsert(id, new WalletAccountLook { Bank = account.Bank, Account = account.Account, Photo = blob });
            if (old is not null) _blobs.Discard(old.Id);
        }
    }

    public void RemovePhoto(MoneyAccount account)
    {
        lock (_gate)
        {
            var id = IdOf(account);
            if (_looks.Get(id) is not { Photo: { } photo } look) return;
            _looks.Upsert(id, look with { Photo = null });
            _blobs?.Discard(photo.Id);
        }
    }

    /// <summary>The picture's bytes, or null when it is not on this device yet (offline: tried again on the next change).</summary>
    public async Task<byte[]?> ReadPhotoAsync(BlobRef photo, CancellationToken ct = default)
    {
        if (_blobs is null) return null;
        try
        {
            return await _blobs.ReadAllAsync(photo, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is BlobUnavailableException or System.Security.Cryptography.CryptographicException or IOException
            or HttpRequestException or TaskCanceledException or SyncAuthException or SyncRequestException)
        {
            return null;
        }
    }
}

/// <summary>
/// An account's face wherever it shows (the stock-take's rows, the overview's money card): its picture, else its initials
/// on a colour of its own. One instance per account, so a new picture shows everywhere at once.
/// </summary>
public sealed partial class AccountFace : ObservableObject
{
    [ObservableProperty] private byte[]? _photo;

    internal AccountFace(MoneyAccount account, string? lender = null, string? name = null)
    {
        Account = account;
        Initials = InitialsOf(lender is null ? account : new MoneyAccount(lender, ""));
        ColorSlot = account.IsCash ? 1 : (int)(StableHash(lender ?? account.Bank) % 8);
        _name = name;
    }

    private readonly string? _name;

    public MoneyAccount Account { get; }

    public string Name => _name ?? Account.Name;

    public bool IsCash => Account.IsCash;

    /// <summary>"T", "MB", "VCB": up to three letters from the bank's name; cash shows the đồng sign.</summary>
    public string Initials { get; }

    /// <summary>A <see cref="WalletPalette"/> slot, the same for one bank on every device.</summary>
    public int ColorSlot { get; }

    public bool HasPhoto => Photo is not null;

    /// <summary>Where the picture came from (the blob), so it is read again only when it changes.</summary>
    internal string? PhotoId { get; set; }

    partial void OnPhotoChanged(byte[]? value) => OnPropertyChanged(nameof(HasPhoto));

    internal static string InitialsOf(MoneyAccount account)
    {
        if (account.IsCash) return "₫";
        var words = account.Bank.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        // A short name in capitals is already the bank's initials (TCB, VCB, MB).
        if (words.Length == 1 && words[0].Length <= 4 && words[0].All(c => !char.IsLetter(c) || char.IsUpper(c))) return words[0];
        if (words.Length == 1) return words[0][..1].ToUpperInvariant();
        return string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
    }

    private static uint StableHash(string text)
    {
        // FNV-1a: string.GetHashCode differs between runs and devices.
        var hash = 2166136261u;
        foreach (var c in text.ToUpperInvariant()) hash = (hash ^ c) * 16777619u;
        return hash;
    }
}

/// <summary>The accounts' faces, kept for the page's life: pictures are read once and follow changes from other devices.</summary>
public sealed class AccountFaces
{
    private readonly AccountBook? _book;
    private readonly IUiDispatcher _ui;
    private readonly ConcurrentDictionary<MoneyAccount, AccountFace> _faces = new();
    private readonly ConcurrentDictionary<string, byte[]> _cache = new(StringComparer.Ordinal);

    internal AccountFaces(AccountBook? book, IUiDispatcher ui)
    {
        _book = book;
        _ui = ui;
        if (book is not null) book.Changed += (_, _) => _ui.Post(RefreshAll);
    }

    public AccountBook? Book => _book;

    /// <summary>The face of <paramref name="account"/> (made on first use, its picture read in the background).</summary>
    public AccountFace Of(MoneyAccount account)
    {
        if (_faces.TryGetValue(account, out var face)) return face;
        face = _faces.GetOrAdd(account, a => new AccountFace(a));
        Refresh(face);
        return face;
    }

    /// <summary>A credit's face (its picture kept like an account's; its lender's initials stand in).</summary>
    public AccountFace OfCredit(string id, string lender, string name)
    {
        var key = CreditBook.FaceKey(id);
        if (_faces.TryGetValue(key, out var face) && face.Name == name && face.Initials == AccountFace.InitialsOf(new MoneyAccount(lender, ""))) return face;
        face = new AccountFace(key, lender, name);
        _faces[key] = face;
        Refresh(face);
        return face;
    }

    /// <summary>Shows a picture the user just picked at once (it is stored in the background).</summary>
    internal void ShowNow(MoneyAccount account, byte[]? photo) => Of(account).Photo = photo;

    private void RefreshAll()
    {
        foreach (var face in _faces.Values) Refresh(face);
    }

    private void Refresh(AccountFace face)
    {
        var photo = _book?.PhotoOf(face.Account);
        if (photo is null)
        {
            face.PhotoId = null;
            face.Photo = null;
            return;
        }
        if (face.PhotoId == photo.Id && face.Photo is not null) return;
        face.PhotoId = photo.Id;
        if (_cache.TryGetValue(photo.Id, out var cached))
        {
            face.Photo = cached;
            return;
        }
        _ = Task.Run(async () =>
        {
            if (await _book!.ReadPhotoAsync(photo).ConfigureAwait(false) is not { } bytes) return;
            _cache[photo.Id] = bytes;
            _ui.Post(() =>
            {
                if (face.PhotoId == photo.Id) face.Photo = bytes;
            });
        });
    }
}
