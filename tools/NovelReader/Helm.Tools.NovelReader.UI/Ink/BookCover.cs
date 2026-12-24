using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Helm.Tools.NovelReader.Ui.Ink;

/// <summary>
/// A novel as a book: its picture, or a thread-bound Chinese book with an ink painting of its own (always the same for the
/// same novel), its title on a paper slip and a red seal. A bookmark ribbon hangs out of a novel that was begun, further
/// down the more of it is read. Small (a header) it keeps only the painting and the seal.
/// </summary>
public sealed class BookCover : Control
{
    public static readonly StyledProperty<string?> BookIdProperty = AvaloniaProperty.Register<BookCover, string?>(nameof(BookId));
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<BookCover, string?>(nameof(Title));
    public static readonly StyledProperty<byte[]?> PictureProperty = AvaloniaProperty.Register<BookCover, byte[]?>(nameof(Picture));
    public static readonly StyledProperty<double?> ReadPartProperty = AvaloniaProperty.Register<BookCover, double?>(nameof(ReadPart));

    /// <summary>Height for a width.</summary>
    public const double Aspect = 1.42;

    private const double Tall = 142;   // the painting is made on a sheet of 100 × 142

    private sealed record Paint(string High, string Low, string Ink, string Sun, string Cloth);

    private static readonly Paint[] Paints =
    [
        new("#F5E6CB", "#E9B18A", "#43303A", "#D8452C", "#8C2F2A"),
        new("#E8EFE1", "#9CC7B2", "#1E4A45", "#E9A23B", "#1E5A52"),
        new("#182345", "#6A7CB4", "#0C1328", "#F8EDCB", "#2B3970"),
        new("#F6E4E6", "#D595AB", "#4A2038", "#C23A4B", "#7A2F55"),
        new("#F9EABF", "#E2AC50", "#4B3112", "#C9442C", "#8F5316"),
        new("#392D5C", "#E0937F", "#1D1533", "#FFDDA8", "#4B3A7C"),
        new("#E2F0F4", "#82B4CC", "#1C3F57", "#E4572E", "#1F5C7A"),
        new("#F1EEE8", "#BDB6AA", "#2C2A2A", "#B8322A", "#4A4541"),
    ];

    private static readonly FontFamily Serif = new("Cambria, Georgia, Noto Serif, serif");
    private static readonly Color Slip = Color.Parse("#FBF5E6");
    private static readonly Color Seal = Color.Parse("#B92D22");

    static BookCover()
    {
        AffectsRender<BookCover>(BookIdProperty, TitleProperty, PictureProperty, ReadPartProperty);
        AffectsMeasure<BookCover>(BookIdProperty);
    }

    public string? BookId { get => GetValue(BookIdProperty); set => SetValue(BookIdProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public byte[]? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }

    /// <summary>How much is read, 0 to 1: the bookmark. Null: no bookmark.</summary>
    public double? ReadPart { get => GetValue(ReadPartProperty); set => SetValue(ReadPartProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 100;
        if (double.IsFinite(availableSize.Height)) width = Math.Min(width, availableSize.Height / Aspect);
        return new Size(width, width * Aspect);
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        var small = w < 72;
        var pages = small ? 0 : Math.Max(2.5, w * 0.024);
        var cover = new Rect(0, 0, w - pages, h - pages * 0.6);
        var corner = small ? 4 : 5;
        if (!small)
        {
            // It stands on the shelf: a shadow behind it, then the edges of its pages.
            g.DrawRectangle(Brushes.Black, null, new RoundedRect(new Rect(2, 4, w - 4, h - 4), 5), new BoxShadows(new BoxShadow { Blur = 14, OffsetX = 3, OffsetY = 5, Color = Color.FromArgb(105, 0, 0, 0) }));
            g.DrawRectangle(InkBrush.Fill(Color.Parse("#D9CDB4")), null, new Rect(pages, pages, w - pages, h - pages), 3, 3);
            for (var i = 0; i < 2; i++)
                g.DrawLine(InkBrush.Line(Color.Parse("#A4957A"), 0.6), new Point(w - pages * (0.7 - i * 0.35), pages + 3), new Point(w - pages * (0.7 - i * 0.35), h - 3));
        }
        using (g.PushClip(new RoundedRect(cover, corner)))
        {
            if (Bitmap is { } picture) DrawPicture(g, picture, cover);
            else
                using (g.PushTransform(Matrix.CreateScale(cover.Width / 100, cover.Height / Tall))) DrawPainting(g, small);
            // The fold beside the spine.
            if (!small) g.FillRectangle(InkBrush.Across((Color.FromArgb(70, 0, 0, 0), 0), (Color.FromArgb(0, 0, 0, 0), 0.5), (Color.FromArgb(34, 255, 255, 255), 0.75), (Color.FromArgb(0, 0, 0, 0), 1)), new Rect(0, 0, w * 0.11, h));
        }
        g.DrawRectangle(null, new Pen(InkBrush.Fill(Colors.White, 0.16)), cover.Deflate(0.5), corner, corner);
        if (!small && ReadPart is { } read) Ribbon(g, cover, read);
    }

    private Bitmap? Bitmap => CoverImage.Instance.Convert(Picture, typeof(Bitmap), null, CultureInfo.InvariantCulture) as Bitmap;

    private static void DrawPicture(DrawingContext g, Bitmap picture, Rect to)
    {
        var size = picture.Size;
        var scale = Math.Max(to.Width / size.Width, to.Height / size.Height);
        var part = new Size(to.Width / scale, to.Height / scale);
        g.DrawImage(picture, new Rect(new Point((size.Width - part.Width) / 2, (size.Height - part.Height) / 2), part), to);
    }

    private void DrawPainting(DrawingContext g, bool small)
    {
        var seed = CoverArt.Seed(BookId ?? "");
        var paint = Paints[seed % Paints.Length];
        var (high, low, ink, sun, cloth) = (Color.Parse(paint.High), Color.Parse(paint.Low), Color.Parse(paint.Ink), Color.Parse(paint.Sun), Color.Parse(paint.Cloth));
        g.FillRectangle(InkBrush.Down((high, 0), (low, 1)), new Rect(0, 0, 100, Tall));
        var motif = seed / Paints.Length % 6;
        var disc = new Point(70, motif is 1 or 5 ? 40 : 34);
        g.DrawEllipse(InkBrush.Glow(sun, 0.3), null, disc, 34, 34);
        g.DrawEllipse(InkBrush.Fill(sun), null, disc, motif == 2 ? 19 : 12, motif == 2 ? 19 : 12);
        Hills(g, 92, 40, InkBrush.Mix(ink, low, 0.62), low, seed);
        switch (motif)
        {
            case 0:
                Hills(g, 116, 46, InkBrush.Mix(ink, low, 0.34), low, seed + 1);
                Hills(g, 142, 40, ink, InkBrush.Mix(ink, low, 0.3), seed + 2);
                break;
            case 1:
                Hills(g, 142, 24, InkBrush.Mix(ink, low, 0.3), low, seed + 1);
                for (var i = 0; i < 4; i++) InkBrush.Bamboo(g, 46 + i * 14, 146, 132 - i % 2 * 26, 3.4 - i % 3 * 0.6, i % 2 - 0.4, ink, 1 - i % 3 * 0.22, seed + i);
                break;
            case 2:
                Hills(g, 142, 34, ink, InkBrush.Mix(ink, low, 0.4), seed + 2);
                InkBrush.Crane(g, 62, 66, 1.3, 0.9, ink, 1);
                InkBrush.Crane(g, 80, 84, 0.9, 0.3, ink, 0.85);
                break;
            case 3:
                g.FillRectangle(InkBrush.Fill(high, 0.35), new Rect(0, 92, 100, 50));
                for (var i = 0; i < 8; i++)
                    g.DrawLine(InkBrush.Line(ink, 0.8, 0.4), new Point((i * 37 + seed % 20) % 80, 97 + i * 5.4), new Point((i * 37 + seed % 20) % 80 + 16 + i * 2, 97 + i * 5.4));
                InkBrush.Boat(g, 64, 112, 1.35, ink);
                break;
            case 4:
                Hills(g, 142, 34, ink, InkBrush.Mix(ink, low, 0.35), seed + 1);
                InkBrush.Pagoda(g, 66, 122, 1.35, InkBrush.Fill(ink), InkBrush.Fill(Color.Parse("#FFD37A")));
                break;
            default:
                Hills(g, 142, 20, InkBrush.Mix(ink, low, 0.3), low, seed + 1);
                Plum(g, ink, sun, seed);
                break;
        }
        if (small)
        {
            SealAt(g, new Rect(24, 45, 52, 52), 27);
            return;
        }
        // Bound with thread along the left edge.
        g.FillRectangle(InkBrush.Fill(cloth), new Rect(0, 0, 9.5, Tall));
        var thread = InkBrush.Line(Color.Parse("#F3E6C8"), 0.8, 0.9);
        g.DrawLine(thread, new Point(9.5, 0), new Point(9.5, Tall));
        for (var i = 0; i < 6; i++) g.DrawLine(thread, new Point(0, 9 + i * 24.8), new Point(9.5, 9 + i * 24.8));
        TitleSlip(g, ink);
        // Above the foot of the cover, where the shelf puts its buttons.
        SealAt(g, new Rect(79, 80, 14, 14), 7.4);
    }

    private static void Hills(DrawingContext g, double foot, double height, Color top, Color bottom, int seed) =>
        g.DrawGeometry(InkBrush.Down((top, 0), (bottom, 1)), null, new Ridge(104, foot, height, 3, 2, seed).Shape);

    private static void Plum(DrawingContext g, Color ink, Color blossom, int seed)
    {
        var branch = Geometry.Parse("M104,128 C84,116 78,96 60,84 C52,78 50,66 44,52");
        g.DrawGeometry(null, InkBrush.Line(ink, 3.4), branch);
        g.DrawGeometry(null, InkBrush.Line(ink, 1.8), Geometry.Parse("M74,98 C80,84 88,78 92,62 M58,82 C48,84 42,92 36,96 M50,68 C58,62 62,56 66,46"));
        var random = new Random(seed);
        foreach (var at in (Point[])[new(92, 62), new(84, 78), new(66, 46), new(44, 52), new(52, 70), new(36, 96), new(62, 86), new(80, 108), new(58, 60)])
        {
            var size = 1.9 + random.NextDouble();
            for (var i = 0; i < 5; i++)
            {
                var angle = i * Math.PI * 2 / 5;
                g.DrawEllipse(InkBrush.Fill(blossom, 0.92), null, at + new Point(Math.Cos(angle) * size, Math.Sin(angle) * size), size, size);
            }
            g.DrawEllipse(InkBrush.Fill(Color.Parse("#FFE9A8")), null, at, size * 0.5, size * 0.5);
        }
    }

    /// <summary>The title down a paper slip, a word on each line, as on a couplet.</summary>
    private void TitleSlip(DrawingContext g, Color ink)
    {
        var words = (Title ?? "").Split([' ', '_'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return;
        if (words.Length > 6) words = [.. words.Take(5), "…"];
        const double wide = 33;
        var size = Math.Min(12.5, 92.0 / (words.Length * 1.3));
        // Every word the same size: the longest one still fits on the slip.
        size *= Math.Min(1, (wide - 5) / words.Max(word => Text(word, size, ink).Width));
        var texts = words.Select(word => Text(word, size, ink)).ToList();
        var line = size * 1.3;
        var slip = new Rect(14, 8, wide, line * words.Length + 9);
        g.DrawRectangle(InkBrush.Fill(Slip, 0.96), null, slip, 1, 1);
        g.DrawRectangle(null, InkBrush.Line(ink, 0.6, 0.75), slip.Deflate(1.6));
        for (var i = 0; i < texts.Count; i++)
            g.DrawText(texts[i], new Point(slip.Center.X - texts[i].Width / 2, slip.Y + 4.5 + line * i + (line - texts[i].Height) / 2));
    }

    private void SealAt(DrawingContext g, Rect at, double size)
    {
        g.DrawRectangle(InkBrush.Fill(Seal), null, at, at.Width * 0.16, at.Width * 0.16);
        g.DrawRectangle(null, InkBrush.Line(Slip, at.Width * 0.035, 0.85), at.Deflate(at.Width * 0.09), at.Width * 0.1, at.Width * 0.1);
        var text = Text(CoverArt.Initials(Title ?? ""), size, Slip);
        g.DrawText(text, new Point(at.Center.X - text.Width / 2, at.Center.Y - text.Height / 2));
    }

    private static FormattedText Text(string text, double size, Color color) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Serif, FontStyle.Normal, FontWeight.Bold), size, InkBrush.Fill(color));

    private static void Ribbon(DrawingContext g, Rect cover, double read)
    {
        var wide = Math.Max(8, cover.Width * 0.085);
        var x = cover.Right - wide * 2;
        var end = cover.Height * (0.14 + 0.62 * Math.Clamp(read, 0, 1));
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            c.BeginFigure(new Point(x, -3), true);
            c.LineTo(new Point(x + wide, -3));
            c.LineTo(new Point(x + wide, end));
            c.LineTo(new Point(x + wide / 2, end - wide * 0.55));
            c.LineTo(new Point(x, end));
            c.EndFigure(true);
        }
        g.DrawGeometry(InkBrush.Fill(Colors.Black, 0.25), null, shape);
        using (g.PushTransform(Matrix.CreateTranslation(-1, -1)))
            g.DrawGeometry(InkBrush.Down((Color.Parse("#9E1F1A"), 0), (Color.Parse("#E0483A"), 1)), InkBrush.Line(Color.Parse("#7E1713"), 0.6), shape);
    }
}
