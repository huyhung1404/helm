using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Helm.Tools.NovelReader.Ui;

/// <summary>A novel's cover (JPEG bytes) as an Avalonia bitmap brush, decoded once per picture.</summary>
public sealed class CoverImage : IValueConverter
{
    public static CoverImage Instance { get; } = new();

    private static readonly ConditionalWeakTable<byte[], Bitmap> Decoded = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } bytes) return null;
        if (Decoded.TryGetValue(bytes, out var bitmap)) return Wrap(bitmap, targetType);
        try
        {
            using var stream = new MemoryStream(bytes);
            // The shelf shows covers about 230 px tall, up to twice that in pixels on a sharp screen.
            bitmap = Bitmap.DecodeToHeight(stream, 460);
            Decoded.AddOrUpdate(bytes, bitmap);
            return Wrap(bitmap, targetType);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    /// <summary>An ImageBrush for a Border's background, or the bitmap itself for an Image.</summary>
    private static object Wrap(Bitmap bitmap, Type targetType) =>
        targetType.IsAssignableFrom(typeof(Bitmap)) ? bitmap : new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
}

/// <summary>Small formats for the page.</summary>
public static class NovelText
{
    /// <summary>A file size such as "27.3 MB".</summary>
    public static IValueConverter Size { get; } = new FuncValueConverter<long, string>(bytes => NovelFormat.Size(bytes));

    /// <summary>The text size, "18".</summary>
    public static IValueConverter Whole { get; } = new FuncValueConverter<double, string>(v => v.ToString("0", CultureInfo.InvariantCulture));

    /// <summary>The widest a column of text of this size gets: about 85 letters.</summary>
    public static IValueConverter Column { get; } = new FuncValueConverter<double, double>(size => size * 46);

    /// <summary>One decimal, "1.6".</summary>
    public static IValueConverter OneDecimal { get; } = new FuncValueConverter<double, string>(v => v.ToString("0.0", CultureInfo.InvariantCulture));

    /// <summary>A part of one as a percentage, "80 %".</summary>
    public static IValueConverter Percent { get; } = new FuncValueConverter<double, string>(v => v.ToString("P0", CultureInfo.InvariantCulture));

    /// <summary>Seconds, "0.45 s".</summary>
    public static IValueConverter Seconds { get; } = new FuncValueConverter<double, string>(v => v.ToString("0.00", CultureInfo.InvariantCulture) + " s");

    /// <summary>"Chapter 3 / 180" from "3 / 180".</summary>
    public static IValueConverter Chapter { get; } = new FuncValueConverter<string, string>(p => string.IsNullOrEmpty(p) ? "" : "Chương " + p);
}

/// <summary>The tip of a card's text: a web novel shows its download, another novel opens.</summary>
public sealed class DownloadTip : IValueConverter
{
    public static DownloadTip Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Chi tiết tải: chương nào đã có, chương nào còn thiếu" : "Đọc";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
