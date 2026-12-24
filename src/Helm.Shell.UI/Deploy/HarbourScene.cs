using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Helm.Core.Ui;

namespace Helm.Deploy.Ui;

/// <summary>
/// The harbour before a batch leaves: a cargo ship per item, moored behind the boom that the pattern opens. Closed: the
/// boom has its padlock and the lighthouse is lit; open (no token yet): the boom hangs loose and the lamp is dark. Only
/// a picture: the words are beside it. Always dusk, in both themes; dark water below, for the words over it. It
/// moves for a while after it shows or changes, then rests.
/// </summary>
public sealed class HarbourScene : Control
{
    public static readonly StyledProperty<IReadOnlyList<string>?> ShipsProperty = AvaloniaProperty.Register<HarbourScene, IReadOnlyList<string>?>(nameof(Ships));
    public static readonly StyledProperty<bool> IsClosedProperty = AvaloniaProperty.Register<HarbourScene, bool>(nameof(IsClosed), true);

    /// <summary>The sea begins here; the words start under the boom, about 40 px lower.</summary>
    private const double Horizon = 58;
    private const double MovesFor = 12;
    private const int MostShips = 6;

    private static readonly IBrush Sky = Down(("#0B1F38", 0), ("#14506B", 0.45), ("#3E8F8D", 0.72), ("#F3B36B", 0.95), ("#FFD9A0", 1));
    private static readonly IBrush Sea = Down(("#2F9C9A", 0), ("#127080", 0.12), ("#0B4058", 0.36), ("#08263F", 0.62), ("#0B1F38", 1));
    private static readonly IBrush Sun = Down(("#FFF3C9", 0), ("#FFB55E", 1));
    private static readonly IBrush Beam = new ImmutableLinearGradientBrush(
        [new ImmutableGradientStop(0, Color.Parse("#80FFF1B8")), new ImmutableGradientStop(1, Color.Parse("#00FFF1B8"))],
        startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(1, 0, RelativeUnit.Relative));
    private static readonly IBrush Halo = Paint("#FFD9A0", 0.18), Mist = Paint("#FFE3C2", 0.2), Red = Paint("#E4572E"), Cream = Paint("#FFF8EC"),
        Ink = Paint("#12304A"), Lit = Paint("#FFE08A"), Dark = Paint("#4A5A68"), Under = Paint("#0B2438", 0.55), Brass = Paint("#FFC857");
    private static readonly IBrush[] Boxes = [Paint("#F7F3E8"), Paint("#FFC857"), Paint("#E4572E"), Paint("#2A9D8F")];
    private static readonly Geometry Hull = Geometry.Parse("M-36,-9 L38,-9 C36,-3 32,3 27,7 L-30,7 C-34,3 -36,-3 -36,-9 Z");

    private double _time, _left;
    private MotionClock.IMotionLoop? _loop;

    static HarbourScene() => AffectsRender<HarbourScene>(ShipsProperty, IsClosedProperty);

    public HarbourScene()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    /// <summary>The items' keys, in the batch's order: each ship has its item's colour.</summary>
    public IReadOnlyList<string>? Ships { get => GetValue(ShipsProperty); set => SetValue(ShipsProperty, value); }

    public bool IsClosed { get => GetValue(IsClosedProperty); set => SetValue(IsClosedProperty, value); }

    private static IBrush Paint(string colour, double opacity = 1) => new ImmutableSolidColorBrush(Color.Parse(colour), opacity);

    private static IBrush Down(params (string Color, double At)[] stops) => new ImmutableLinearGradientBrush(
        stops.Select(s => new ImmutableGradientStop(s.At, Color.Parse(s.Color))).ToList(),
        startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(0, 1, RelativeUnit.Relative));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShipsProperty || change.Property == IsClosedProperty) Wake();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Wake();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _loop?.Dispose();
        _loop = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void Wake()
    {
        _left = MovesFor;
        if (_loop is { IsRunning: true } || TopLevel.GetTopLevel(this) is null) return;
        _loop = MotionClock.Run(this, dt =>
        {
            _left -= dt;
            _time += dt;
            InvalidateVisual();
            return _left > 0;
        });
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;

        g.FillRectangle(Sky, new Rect(0, 0, w, Horizon + 1));
        var sun = new Point(w * 0.6, Horizon);
        using (g.PushClip(new Rect(0, 0, w, Horizon)))
        {
            g.DrawEllipse(Halo, null, sun, 50, 50);
            g.DrawEllipse(Halo, null, sun, 37, 37);
            g.DrawEllipse(Sun, null, sun, 25, 25);
            for (var i = 0; i < 4; i++)
                Cloud(g, new Point(((0.2 + i * 0.27) * w + _time * (3 + i)) % (w + 90) - 45, 14 + i % 3 * 12), 0.6 + i % 2 * 0.3);
        }
        g.FillRectangle(Sea, new Rect(0, Horizon, w, h - Horizon));
        for (var i = 0; i < 5; i++)
        {
            var half = 24 - i * 3 + 4 * Math.Sin(_time * 1.7 + i * 1.3);
            g.DrawLine(new Pen(Paint("#FFD08A", 0.5 - i * 0.08), 2, lineCap: PenLineCap.Round), new Point(sun.X - half, Horizon + 4 + i * 6), new Point(sun.X + half, Horizon + 4 + i * 6));
        }
        for (var row = 0; row < 7; row++)
        {
            // Quieter where the words are.
            var y = Horizon + 10 + row * 15.0;
            var length = 9.0 + row * 3;
            var gap = length * 5;
            var pen = new Pen(Paint("#FFFFFF", row < 3 ? 0.14 : 0.06), 1.4, lineCap: PenLineCap.Round);
            for (var x = -gap + (_time * (4 + row) + row * 47) % gap; x < w; x += gap) g.DrawLine(pen, new Point(x, y), new Point(x + length, y));
        }

        Lighthouse(g, new Point(44, Horizon + 10));

        var keys = Ships ?? [];
        var shown = Math.Min(keys.Count, MostShips);
        var (from, to) = (96.0, w - 14);
        var room = shown > 0 ? (to - from) / shown : 0;
        var size = Math.Clamp(room / 92, 0.4, 0.86);
        for (var i = 0; i < shown; i++)
            Ship(g, new Point(from + room * (i + 0.5), Horizon + 18 + 1.3 * Math.Sin(_time * 1.7 + i * 1.9)), size, Paint(PortColours.Of(keys[i]).ToString()), i);

        Boom(g, 74, w);
    }

    /// <summary>The floats across the harbour's mouth, with the padlock in the middle; open, they drift along the shore.</summary>
    private void Boom(DrawingContext g, double from, double w)
    {
        var to = IsClosed ? w + 10 : from + (w - from) * 0.42;
        Point At(double t) => new(from + (to - from) * t, Horizon + 32 + (IsClosed ? 3 : 9) * Math.Sin(t * Math.PI) + 1.1 * Math.Sin(_time * 1.6 + t * 9));
        var count = Math.Max(4, (int)((to - from) / 26));
        var rope = new Pen(Paint("#FFFFFF", 0.7), 1.4);
        for (var i = 0; i < count; i++) g.DrawLine(rope, At(i / (double)count), At((i + 1) / (double)count));
        for (var i = 0; i <= count; i++)
        {
            var p = At(i / (double)count);
            g.DrawRectangle(i % 2 == 0 ? Red : Cream, new Pen(Ink, 0.8), new Rect(p.X - 5.5, p.Y - 3.5, 11, 7), 3.5, 3.5);
        }
        if (!IsClosed) return;
        var at = At(0.5) + new Point(0, 1);
        g.DrawRectangle(null, new Pen(Cream, 2.6), new Rect(at.X - 5, at.Y - 13, 10, 14), 5, 5);
        g.DrawRectangle(Brass, new Pen(Ink, 1), new Rect(at.X - 9, at.Y - 5, 18, 14), 3, 3);
        g.DrawEllipse(Ink, null, at + new Point(0, 0.5), 2, 2);
        g.FillRectangle(Ink, new Rect(at.X - 0.9, at.Y + 1, 1.8, 4.5));
    }

    private void Ship(DrawingContext g, Point at, double size, IBrush paint, int index)
    {
        using var _ = g.PushTransform(Matrix.CreateRotation(0.016 * Math.Sin(_time * 1.4 + index)) * Matrix.CreateScale(size, size) * Matrix.CreateTranslation(at.X, at.Y));
        var line = new Pen(Ink, 0.8);
        for (var c = 0; c < 5; c++)
            for (var r = 0; r < (c == 4 ? 1 : 2); r++)
                g.DrawRectangle((c + r * 2 + index) % 3 == 0 ? paint : Boxes[(c * 3 + r + index) % Boxes.Length], line, new Rect(-15 + c * 9.4, -17 - r * 8, 9, 7.6));
        g.DrawRectangle(paint, line, new Rect(-29, -33, 6, 8));
        g.DrawRectangle(Brushes.White, line, new Rect(-32, -26, 14, 17), 1.5, 1.5);
        for (var i = 0; i < 3; i++) g.FillRectangle(Brass, new Rect(-30 + i * 3.8, -23, 2.6, 3));
        g.DrawGeometry(paint, line, Hull);
        using (g.PushGeometryClip(Hull)) g.FillRectangle(Under, new Rect(-40, 1.5, 84, 8));
        g.DrawLine(new Pen(Paint("#FFFFFF", 0.85), 1.4), new Point(-33, -5.6), new Point(35, -5.6));
    }

    private static void Cloud(DrawingContext g, Point at, double size)
    {
        g.DrawRectangle(Mist, null, new Rect(at.X - 34 * size, at.Y, 68 * size, 9 * size), 4.5 * size, 4.5 * size);
        g.DrawRectangle(Mist, null, new Rect(at.X - 16 * size, at.Y - 7 * size, 34 * size, 9 * size), 4.5 * size, 4.5 * size);
    }

    private void Lighthouse(DrawingContext g, Point at)
    {
        const double k = 0.86;
        var lamp = at + new Point(0, -57 * k);
        if (IsClosed)
        {
            var turn = 0.13 * Math.Sin(_time * 0.8);
            var light = new StreamGeometry();
            using (var c = light.Open())
            {
                c.BeginFigure(lamp, true);
                c.LineTo(lamp + new Point(190, turn * 190 - 8));
                c.LineTo(lamp + new Point(190, turn * 190 + 24));
                c.EndFigure(true);
            }
            g.DrawGeometry(Beam, null, light);
        }
        g.DrawEllipse(Paint("#E8C48A"), null, at + new Point(0, 3 * k), 42 * k, 8 * k);
        g.DrawEllipse(Paint("#3F9B6C"), null, at + new Point(-3 * k, -1 * k), 31 * k, 8 * k);
        var tower = new StreamGeometry();
        using (var c = tower.Open())
        {
            c.BeginFigure(at + new Point(-8.5 * k, -2 * k), true);
            c.LineTo(at + new Point(-5.5 * k, -51 * k));
            c.LineTo(at + new Point(5.5 * k, -51 * k));
            c.LineTo(at + new Point(8.5 * k, -2 * k));
            c.EndFigure(true);
        }
        g.DrawGeometry(Cream, null, tower);
        using (g.PushGeometryClip(tower))
            for (var i = 0; i < 3; i++) g.FillRectangle(Red, new Rect(at.X - 10 * k, at.Y - (44 - i * 17) * k, 20 * k, 8.5 * k));
        g.DrawRectangle(IsClosed ? Lit : Dark, null, new Rect(lamp.X - 4.5 * k, lamp.Y - 4 * k, 9 * k, 10 * k));
        g.DrawRectangle(Paint("#B23A1E"), null, new Rect(lamp.X - 7 * k, lamp.Y - 8 * k, 14 * k, 4.5 * k), 2 * k, 2 * k);
        g.DrawRectangle(Ink, null, new Rect(lamp.X - 8 * k, lamp.Y + 6 * k, 16 * k, 2.6 * k));
    }
}

/// <summary>A sea chart under the 9-dot grid: faint depth lines, a compass rose, two coasts. It never moves and stays
/// far fainter than the dots.</summary>
public sealed class SeaChart : Control
{
    private static readonly IBrush Water = new ImmutableLinearGradientBrush(
        [new ImmutableGradientStop(0, Color.Parse("#0E3550")), new ImmutableGradientStop(1, Color.Parse("#0A2440"))],
        startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(0, 1, RelativeUnit.Relative));
    private static readonly IBrush Land = new ImmutableSolidColorBrush(Color.Parse("#E8C48A"), 0.2);
    private static readonly IPen Grid = Line(0.09, 1), Depth = Line(0.16, 1), Rose = Line(0.13, 1), Course = Line(0.3, 1.3, new ImmutableDashStyle([4, 4], 0));
    private static readonly IBrush Point = new ImmutableSolidColorBrush(Color.Parse("#7CC4D6"), 0.1);

    public SeaChart()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    private static ImmutablePen Line(double opacity, double width, ImmutableDashStyle? dash = null) =>
        new(new ImmutableSolidColorBrush(Color.Parse("#7CC4D6"), opacity), width, dash);

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        g.FillRectangle(Water, new Rect(0, 0, w, h));
        var middle = new Point(w / 2, h / 2);
        for (var x = middle.X % 38; x < w; x += 38) g.DrawLine(Grid, new Point(x, 0), new Point(x, h));
        for (var y = middle.Y % 38; y < h; y += 38) g.DrawLine(Grid, new Point(0, y), new Point(w, y));

        // Coasts in opposite corners, with depth lines around them.
        foreach (var (at, size) in new[] { (new Point(-6, h + 4), h * 0.3), (new Point(w + 6, -4), h * 0.26) })
        {
            for (var i = 3; i >= 1; i--) g.DrawEllipse(null, Depth, at, size * (1 + i * 0.22), size * (0.85 + i * 0.22));
            g.DrawEllipse(Land, Depth, at, size, size * 0.85);
        }

        var r = Math.Min(w, h) * 0.46;
        g.DrawEllipse(null, Rose, middle, r, r);
        g.DrawEllipse(null, Rose, middle, r * 0.93, r * 0.93);
        for (var i = 0; i < 36; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 18);
            g.DrawLine(Rose, middle + new Point(sin, cos) * (r * 0.93), middle + new Point(sin, cos) * r);
        }
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 4);
            var tip = r * (i % 2 == 0 ? 0.9 : 0.55);
            var side = r * 0.1;
            var star = new StreamGeometry();
            using (var c = star.Open())
            {
                c.BeginFigure(middle, true);
                c.LineTo(middle + new Point(sin * side * 1.6 + cos * side, cos * side * 1.6 - sin * side));
                c.LineTo(middle + new Point(sin * tip, cos * tip));
                c.EndFigure(true);
            }
            g.DrawGeometry(Point, Rose, star);
        }
    }
}

/// <summary>Waves along a card's bottom. They stand still.</summary>
public sealed class Swell : Control
{
    private static readonly IBrush[] Water = [.. new[] { 0.16, 0.22, 0.34 }.Select(o => new ImmutableSolidColorBrush(Color.Parse("#2F9C9A"), o))];

    public Swell() => IsHitTestVisible = false;

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        for (var row = 0; row < Water.Length; row++)
        {
            var top = h * (0.3 + row * 0.22);
            var length = 58.0 + row * 14;
            var shape = new StreamGeometry();
            using (var c = shape.Open())
            {
                var x = -row * 23.0;
                c.BeginFigure(new Point(x, h), true);
                c.LineTo(new Point(x, top));
                for (; x < w; x += length)
                {
                    c.CubicBezierTo(new Point(x + length * 0.3, top - h * 0.2), new Point(x + length * 0.45, top - h * 0.16), new Point(x + length * 0.5, top));
                    c.CubicBezierTo(new Point(x + length * 0.6, top + h * 0.1), new Point(x + length * 0.85, top + h * 0.08), new Point(x + length, top));
                }
                c.LineTo(new Point(x, h));
                c.EndFigure(true);
            }
            g.DrawGeometry(Water[row], null, shape);
        }
    }
}

/// <summary>The end of a container in its item's colour: ribs, and a door bar.</summary>
public sealed class ContainerWall : Control
{
    public static readonly StyledProperty<IBrush?> PaintProperty = AvaloniaProperty.Register<ContainerWall, IBrush?>(nameof(Paint));

    private static readonly IBrush Shade = new ImmutableSolidColorBrush(Colors.Black, 0.22), Bar = new ImmutableSolidColorBrush(Colors.White, 0.5);

    static ContainerWall() => AffectsRender<ContainerWall>(PaintProperty);

    public ContainerWall() => IsHitTestVisible = false;

    public IBrush? Paint { get => GetValue(PaintProperty); set => SetValue(PaintProperty, value); }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        g.FillRectangle(Paint ?? Brushes.Gray, new Rect(0, 0, w, h));
        for (var y = 3.0; y < h; y += 6) g.FillRectangle(Shade, new Rect(0, y, w, 2));
        g.FillRectangle(Bar, new Rect(w - 6, 0, 1.5, h));
        g.DrawRectangle(Bar, null, new Rect(w - 8, h / 2 - 3, 5.5, 6), 1, 1);
    }
}
