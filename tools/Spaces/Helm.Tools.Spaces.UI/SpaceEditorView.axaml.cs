using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Helm.Tools.Spaces;

/// <summary>A space's editor (see the XAML), shown in a sheet over the page.</summary>
public partial class SpaceEditorView : UserControl
{
    /// <summary>The size a picture is kept at (square): sharp on the page's 56 px tile at 200 %.</summary>
    public const int AvatarSize = 128;

    public SpaceEditorView() : this(SpacesDemo.Editor())
    {
    }

    public SpaceEditorView(SpaceEditorModel model)
    {
        DataContext = model;
        InitializeComponent();
        model.PickAvatarRequested += async () => await PickAvatarAsync(model);
        // A new space: straight to its name.
        if (model.IsNew) AttachedToVisualTree += (_, _) => NameBox.Focus();
    }

    private async Task PickAvatarAsync(SpaceEditorModel model)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ảnh đại diện cho space",
            AllowMultiple = false,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });
        if (picked.FirstOrDefault() is not { } file) return;
        await using var stream = await file.OpenReadAsync();
        using var source = new Bitmap(stream);
        await model.SetAvatarAsync(SquarePng(source, AvatarSize));
    }

    /// <summary>The middle square of a picture, made <paramref name="size"/> px and saved as PNG.</summary>
    public static byte[] SquarePng(Bitmap source, int size)
    {
        var side = Math.Min(source.PixelSize.Width, source.PixelSize.Height);
        var crop = new Rect((source.PixelSize.Width - side) / 2.0, (source.PixelSize.Height - side) / 2.0, side, side);
        using var target = new RenderTargetBitmap(new PixelSize(size, size));
        using (var dc = target.CreateDrawingContext())
        using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            dc.DrawImage(source, crop, new Rect(0, 0, size, size));
        using var png = new MemoryStream();
        target.Save(png, PngBitmapEncoderOptions.Default);
        return png.ToArray();
    }
}
