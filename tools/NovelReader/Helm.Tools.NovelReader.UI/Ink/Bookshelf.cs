using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Helm.Tools.NovelReader.Ui.Ink;

/// <summary>
/// The books side by side in equal columns, as many as fit (two on a phone), every row as tall as its tallest book card.
/// It tells <see cref="ShelfBoards"/> behind it where the books stand.
/// </summary>
public sealed class ShelfPanel : Panel
{
    /// <summary>Room left and right of a cover, and above it (the case's top board and its ceiling).</summary>
    public const double Side = 12, Top = 34;

    private const double Narrowest = 158, Gap = 24;
    private readonly List<double> _rows = [];
    private int _columns = 1;
    private (int Columns, int Books) _drawn;

    /// <summary>Where the boards go: under the covers of each row, from the top.</summary>
    public IReadOnlyList<double> Boards { get; private set; } = [];

    /// <summary>How many books stand on the last board.</summary>
    public int OnLastBoard => Children.Count == 0 ? 0 : (Children.Count - 1) % _columns + 1;

    /// <summary>The case's side board and wall, left and right of the books.</summary>
    public static double Inset(double width) => width < 600 ? 8 : 18;

    public static double Cell(double width, int columns) => (width - Inset(width) * 2) / columns;

    public event EventHandler? BoardsMoved;

    public int Columns => _columns;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 900;
        _columns = Math.Max(2, (int)(width / Narrowest));
        // A wide screen: larger books, not more and more small ones.
        if (width > 1100) _columns = Math.Max(6, (int)(width / 186));
        var cell = Cell(width, _columns);
        _rows.Clear();
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(cell, double.PositiveInfinity));
            if (i % _columns == 0) _rows.Add(0);
            _rows[^1] = Math.Max(_rows[^1], Children[i].DesiredSize.Height);
        }
        return new Size(width, _rows.Sum() + Gap * Math.Max(0, _rows.Count - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (cell, left) = (Cell(finalSize.Width, _columns), Inset(finalSize.Width));
        var boards = new List<double>();
        var y = 0.0;
        for (var row = 0; row < _rows.Count; row++)
        {
            for (var i = row * _columns; i < Math.Min(Children.Count, (row + 1) * _columns); i++)
                Children[i].Arrange(new Rect(left + i % _columns * cell, y, cell, _rows[row]));
            boards.Add(y + Top + (cell - Side * 2) * BookCover.Aspect);
            y += _rows[row] + Gap;
        }
        var last = (_columns, Children.Count);
        if (!boards.SequenceEqual(Boards) || last != _drawn)
        {
            (Boards, _drawn) = (boards, last);
            BoardsMoved?.Invoke(this, EventArgs.Empty);
        }
        return finalSize;
    }
}

/// <summary>The colours of what lies on a cover: the same by day and by night, a cover is a painting either way.</summary>
public static class BookPlate
{
    public static IBrush Fill { get; } = InkBrush.Fill(Color.Parse("#0E1526"), 0.74);
    public static IBrush Hover { get; } = InkBrush.Fill(Color.Parse("#2A3960"), 0.95);
    public static IBrush Stroke { get; } = InkBrush.Fill(Color.Parse("#F3E6C8"), 0.4);
    public static IBrush Seal { get; } = InkBrush.Fill(Color.Parse("#B92D22"));
}

/// <summary>
/// The bookcase: one open wooden box per row of books, seen from the front, with depth: a back wall in the shade, side
/// walls, a ceiling and a floor that run back to it, and the board's thick front edge. The books stand in the middle of
/// the floor, each with its shadow. The full width of the page whatever the last row holds; a vase and rolled scrolls
/// stand where books are missing. Drawn only when the books move.
/// </summary>
public sealed class ShelfBoards : Control
{
    /// <summary>The floor: how far it runs back behind the books' feet and forward of them, then the board's front edge.</summary>
    private const double Behind = 9, Before = 8, Edge = 13;

    private sealed record Wood(string Lit, string Front, string Deep, string Floor, string Wall, string WallLow, double Shade);

    private static readonly Wood Night = new("#B27A4E", "#7A4C30", "#45291A", "#8A5A3A", "#2C1B14", "#4A2F20", 0.5);
    private static readonly Wood Day = new("#F0CB9C", "#CD9560", "#98663C", "#DDAE7C", "#A87850", "#C99A6C", 0.24);

    private ShelfPanel? _shelf;

    public ShelfBoards()
    {
        IsHitTestVisible = false;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public void Follow(ShelfPanel shelf)
    {
        if (_shelf == shelf) return;
        if (_shelf is not null) _shelf.BoardsMoved -= OnMoved;
        _shelf = shelf;
        shelf.BoardsMoved += OnMoved;
        InvalidateVisual();
    }

    private void OnMoved(object? sender, EventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext g)
    {
        if (_shelf is not { Boards.Count: > 0 } shelf || Bounds.Width < 80) return;
        var wood = ActualThemeVariant == ThemeVariant.Light ? Day : Night;
        var cell = ShelfPanel.Cell(Bounds.Width, shelf.Columns);
        for (var row = 0; row < shelf.Boards.Count; row++)
        {
            var foot = shelf.Boards[row];
            var top = foot - (cell - ShelfPanel.Side * 2) * BookCover.Aspect - ShelfPanel.Top + 2;
            Case(g, wood, top, foot);
            var books = row == shelf.Boards.Count - 1 ? shelf.OnLastBoard : shelf.Columns;
            double Middle(int column) => ShelfPanel.Inset(Bounds.Width) + (column + 0.5) * cell;
            for (var i = 0; i < books; i++)
                g.DrawEllipse(InkBrush.Glow(Colors.Black, 0.75), null, new Point(Middle(i) + 4, foot), cell * 0.56, 8);
            if (books < shelf.Columns) Vase(g, Middle(shelf.Columns - 1), foot);
            if (books < shelf.Columns - 1) Scrolls(g, Middle(shelf.Columns - 2), foot);
        }
    }

    private void Case(DrawingContext g, Wood wood, double top, double foot)
    {
        var w = Bounds.Width;
        var (side, deep) = w < 600 ? (6.0, 8.0) : (10.0, 16.0);
        var (lit, front, dark, wall) = (Color.Parse(wood.Lit), Color.Parse(wood.Front), Color.Parse(wood.Deep), Color.Parse(wood.Wall));
        var (left, right, high, low) = (side, w - side, top + 10, foot + Before);            // the opening
        var (backLeft, backRight, backHigh, backLow) = (left + deep, right - deep, high + 12, foot - Behind);   // the back wall
        var whole = new Rect(0, top, w, low + Edge - top);

        // The box itself, and the light on its upper edge.
        g.DrawRectangle(InkBrush.Down((lit, 0), (front, 0.05), (front, 0.9), (dark, 1)), null, new RoundedRect(whole, 4),
            new BoxShadows(new BoxShadow { OffsetY = 7, Blur = 12, Spread = -5, Color = Color.FromArgb((byte)(255 * wood.Shade), 0, 0, 0) }));

        // Inside: back wall, ceiling, side walls, floor.
        g.FillRectangle(InkBrush.Down((wall, 0), (Color.Parse(wood.WallLow), 1)), new Rect(backLeft, backHigh, backRight - backLeft, backLow - backHigh));
        for (var x = backLeft + 58; x < backRight - 20; x += 58)
        {
            g.DrawLine(InkBrush.Line(Colors.Black, 1, wood.Shade * 0.5), new Point(x, backHigh), new Point(x, backLow));
            g.DrawLine(InkBrush.Line(Colors.White, 1, 0.05), new Point(x + 1, backHigh), new Point(x + 1, backLow));
        }
        // Lantern light in the middle of the wall.
        using (g.PushClip(new Rect(backLeft, backHigh, backRight - backLeft, backLow - backHigh)))
            g.DrawEllipse(InkBrush.Glow(Color.Parse("#FFC27A"), 0.26), null, new Point(w / 2, backLow), w * 0.52, (backLow - backHigh) * 0.95);
        g.DrawGeometry(InkBrush.Fill(InkBrush.Mix(dark, Colors.Black, 0.35)), null, Face(new(left, high), new(right, high), new(backRight, backHigh), new(backLeft, backHigh)));
        g.DrawGeometry(InkBrush.Across((front, 0), (InkBrush.Mix(dark, wall, 0.5), 1)), null, Face(new(left, high), new(backLeft, backHigh), new(backLeft, backLow), new(left, low)));
        g.DrawGeometry(InkBrush.Across((InkBrush.Mix(dark, wall, 0.5), 0), (front, 1)), null, Face(new(right, high), new(backRight, backHigh), new(backRight, backLow), new(right, low)));
        g.DrawGeometry(InkBrush.Down((dark, 0), (Color.Parse(wood.Floor), 0.75), (lit, 1)), null, Face(new(backLeft, backLow), new(backRight, backLow), new(right, low), new(left, low)));
        // The top board throws its shadow down the wall.
        g.FillRectangle(InkBrush.Down((Color.FromArgb((byte)(230 * wood.Shade), 0, 0, 0), 0), (Color.FromArgb(0, 0, 0, 0), 1)), new Rect(backLeft, backHigh, backRight - backLeft, 38));

        // The board's front edge: lit along the top, its grain, brass corners.
        g.FillRectangle(InkBrush.Down((lit, 0), (front, 0.22), (dark, 1)), new Rect(1, low, w - 2, Edge - 1));
        g.DrawLine(InkBrush.Line(Colors.White, 1, 0.22), new Point(3, low + 0.5), new Point(w - 3, low + 0.5));
        g.DrawLine(InkBrush.Line(Colors.White, 1, 0.2), new Point(4, top + 0.8), new Point(w - 4, top + 0.8));
        for (var x = 34.0; x < w - 70; x += 97)
            g.DrawLine(InkBrush.Line(Colors.Black, 0.8, 0.18), new Point(x, low + 5 + x % 4), new Point(x + 46, low + 5 + x % 3));
        var brass = InkBrush.Down((Color.Parse("#F3D28A"), 0), (Color.Parse("#B07F31"), 1));
        foreach (var (x, y) in ((double, double)[])[(0, top), (w - 16, top), (0, low + Edge - 10), (w - 16, low + Edge - 10)])
            g.DrawRectangle(brass, null, new Rect(x, y, 16, 10), 3, 3);
    }

    private static StreamGeometry Face(Point a, Point b, Point c, Point d)
    {
        var shape = new StreamGeometry();
        using var draw = shape.Open();
        draw.BeginFigure(a, true);
        draw.LineTo(b);
        draw.LineTo(c);
        draw.LineTo(d);
        draw.EndFigure(true);
        return shape;
    }

    private static readonly Geometry VaseBody = Geometry.Parse("M-7,-62 L7,-62 C7,-54 5,-50 9,-45 C24,-36 22,-14 11,0 L-11,0 C-22,-14 -24,-36 -9,-45 C-5,-50 -7,-54 -7,-62 Z");
    private static readonly Geometry VaseWave = Geometry.Parse("M-18,-22 C-12,-32 -6,-14 0,-23 C6,-32 12,-14 18,-23 M-12,-39 C-6,-35 6,-35 12,-39 M-13,-5 L13,-5");
    private static readonly Geometry Branch = Geometry.Parse("M0,-60 C-4,-82 10,-92 4,-118 M2,-86 C-10,-92 -16,-100 -20,-112 M6,-98 C14,-102 20,-108 24,-118");

    /// <summary>A blue and white vase with a plum branch.</summary>
    private static void Vase(DrawingContext g, double x, double foot)
    {
        g.DrawEllipse(InkBrush.Glow(Colors.Black, 0.7), null, new Point(x + 4, foot), 34, 7);
        using var _ = g.PushTransform(Matrix.CreateTranslation(x, foot));
        g.DrawGeometry(null, InkBrush.Line(Color.Parse("#8A5E48"), 2.6), Branch);
        foreach (var (at, size) in ((Point, double)[])[(new(4, -118), 2.6), (new(-20, -112), 2.4), (new(24, -118), 2.2), (new(-9, -93), 2.7), (new(9, -100), 2.5), (new(16, -105), 2), (new(1, -80), 2.3)])
        {
            for (var i = 0; i < 5; i++)
                g.DrawEllipse(InkBrush.Fill(Color.Parse("#E8788A")), null, at + new Point(Math.Cos(i * Math.PI * 0.4) * size, Math.Sin(i * Math.PI * 0.4) * size), size, size);
            g.DrawEllipse(InkBrush.Fill(Color.Parse("#FFE9A8")), null, at, size * 0.5, size * 0.5);
        }
        g.DrawGeometry(InkBrush.Across((Color.Parse("#B9C6DA"), 0), (Color.Parse("#FFFFFF"), 0.35), (Color.Parse("#DCE4F0"), 0.65), (Color.Parse("#8093B4"), 1)), null, VaseBody);
        g.DrawGeometry(null, InkBrush.Line(Color.Parse("#2F56A6"), 1.8, 0.85), VaseWave);
    }

    /// <summary>Three rolled scrolls, one lying on two.</summary>
    private static void Scrolls(DrawingContext g, double x, double foot)
    {
        g.DrawEllipse(InkBrush.Glow(Colors.Black, 0.7), null, new Point(x + 4, foot), 56, 7);
        foreach (var (dx, y, ribbon) in ((double, double, string)[])[(-6, -7, "#1E5A52"), (6, -20, "#B92D22"), (-2, -33, "#2B3970")])
        {
            g.DrawRectangle(InkBrush.Down((Color.Parse("#6A3D22"), 0), (Color.Parse("#3A2013"), 1)), null, new Rect(x + dx - 48, foot + y - 3, 96, 6), 3, 3);
            g.DrawRectangle(InkBrush.Down((Color.Parse("#FFF8E6"), 0), (Color.Parse("#E8D7B0"), 0.55), (Color.Parse("#A98F62"), 1)), null, new Rect(x + dx - 40, foot + y - 6.5, 80, 13), 5, 5);
            g.FillRectangle(InkBrush.Fill(Color.Parse(ribbon)), new Rect(x + dx - 5, foot + y - 6.5, 9, 13));
        }
    }
}

/// <summary>A few faint bamboo stalks in the lower right corner of a long, mostly empty list. It stands still.</summary>
public sealed class BambooCorner : Control
{
    public BambooCorner()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        var ink = Color.Parse(ActualThemeVariant == ThemeVariant.Light ? "#4F6A71" : "#8FA0CC");
        using var _ = g.PushOpacity(ActualThemeVariant == ThemeVariant.Light ? 0.3 : 0.2);
        for (var i = 0; i < 4; i++)
            InkBrush.Bamboo(g, w - 34 - i * 34, h + 6, Math.Min(h * 0.8, 380) * (1 - i * 0.17), 6.4 - i, -1.2, ink, 1 - i * 0.16, i);
    }
}
