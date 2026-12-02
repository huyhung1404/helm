using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// An account's face (<see cref="AccountFace"/>): the picture the user gave it, filling a rounded square; without one, its
/// initials ("T", "MB", "₫") on its own colour, the same on every device.
/// </summary>
public sealed class AccountAvatar : Control
{
    private static readonly ConditionalWeakTable<byte[], Bitmap?> Pictures = new();

    public static readonly StyledProperty<AccountFace?> FaceProperty = AvaloniaProperty.Register<AccountAvatar, AccountFace?>(nameof(Face));

    public static readonly StyledProperty<double> CornerRadiusProperty = AvaloniaProperty.Register<AccountAvatar, double>(nameof(CornerRadius), 12);

    private AccountFace? _watched;

    static AccountAvatar()
    {
        AffectsRender<AccountAvatar>(FaceProperty, CornerRadiusProperty);
    }

    public AccountAvatar()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public AccountFace? Face
    {
        get => GetValue(FaceProperty);
        set => SetValue(FaceProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FaceProperty) Watch(VisualRoot is null ? null : Face);
    }

    // A picture picked here or arriving from another device redraws the face (watched only while on screen).
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Face);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Watch(AccountFace? face)
    {
        if (ReferenceEquals(face, _watched)) return;
        if (_watched is not null) _watched.PropertyChanged -= OnFaceChanged;
        _watched = face;
        if (face is not null) face.PropertyChanged += OnFaceChanged;
        InvalidateVisual();
    }

    private void OnFaceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0 || Face is not { } face) return;
        var bounds = new Rect(0, 0, w, h);
        using (context.PushClip(new RoundedRect(bounds, Math.Min(CornerRadius, Math.Min(w, h) / 2))))
        {
            if (face.Photo is { Length: > 0 } bytes && Pictures.GetValue(bytes, Decode) is { } picture)
            {
                context.DrawImage(picture, Cover(picture.Size, bounds.Size), bounds);
                return;
            }
            var dark = WalletTheme.IsDark(this);
            context.FillRectangle(WalletTheme.Category(face.ColorSlot, 0xFF, dark), bounds);
            var size = Math.Min(w, h) * (face.Initials.Length >= 3 ? 0.3 : face.Initials.Length == 2 ? 0.36 : 0.44);
            var text = WalletTheme.Text(this, face.Initials, size, Brushes.White, FontWeight.SemiBold);
            context.DrawText(text, new Point((w - text.Width) / 2, (h - text.Height) / 2));
        }
    }

    /// <summary>The part of the picture that fills the box, centred (the rest is cut off).</summary>
    private static Rect Cover(Size picture, Size box)
    {
        var scale = Math.Max(box.Width / picture.Width, box.Height / picture.Height);
        var width = box.Width / scale;
        var height = box.Height / scale;
        return new Rect((picture.Width - width) / 2, (picture.Height - height) / 2, width, height);
    }

    private static Bitmap? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            return Bitmap.DecodeToWidth(stream, 160);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException or NotSupportedException or NullReferenceException)
        {
            return null;
        }
    }
}
