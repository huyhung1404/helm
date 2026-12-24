using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Helm.Tools.NovelReader.Ui.Ink;

/// <summary>A row of ink mountains: its outline, and how high it stands at a place (to put a pagoda on it).</summary>
internal sealed class Ridge
{
    private readonly double[] _tops;
    private const double Step = 4;

    /// <param name="height">How far the highest peak stands over <paramref name="foot"/>.</param>
    /// <param name="jag">How rough the slopes are, in pixels.</param>
    public Ridge(double width, double foot, double height, int peaks, double jag, int seed)
    {
        var random = new Random(seed);
        var hills = Enumerable.Range(0, peaks).Select(i => (
            At: (i + 0.2 + 0.6 * random.NextDouble()) / peaks * width,
            High: height * (0.45 + 0.55 * random.NextDouble()),
            Wide: width / peaks * (0.22 + 0.22 * random.NextDouble()))).ToArray();
        _tops = new double[(int)(width / Step) + 2];
        var rough = 0.0;
        for (var i = 0; i < _tops.Length; i++)
        {
            var x = i * Step;
            var up = 0.0;
            // Steep in the middle, long soft feet: the karst peaks of a scroll painting.
            foreach (var (at, high, wide) in hills)
            {
                var d = Math.Abs(x - at) / wide;
                up = Math.Max(up, high / (1 + Math.Pow(d, 2.4)));
            }
            rough = rough * 0.55 + (random.NextDouble() - 0.5) * jag;
            _tops[i] = foot - up - rough * Math.Min(1, up / (height * 0.3));
        }
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(0, foot + 4), true);
            for (var i = 0; i < _tops.Length; i++) g.LineTo(new Point(i * Step, _tops[i]));
            g.LineTo(new Point((_tops.Length - 1) * Step, foot + 4));
            g.EndFigure(true);
        }
        Shape = shape;
    }

    public Geometry Shape { get; }

    public double TopAt(double x) => _tops[Math.Clamp((int)(x / Step), 0, _tops.Length - 1)];

    /// <summary>The highest place between two.</summary>
    public double PeakBetween(double from, double to)
    {
        var best = from;
        for (var x = from; x <= to; x += Step)
            if (TopAt(x) < TopAt(best)) best = x;
        return best;
    }
}

/// <summary>What the scene and the covers are painted with. Coordinates in the caller's units.</summary>
internal static class InkBrush
{
    private static readonly Geometry Leaf = Geometry.Parse("M0,0 C3,-2.4 10,-2.6 17,0 C10,1.6 4,1.8 0,0 Z");
    private static readonly Geometry Roof = Geometry.Parse("M-13,2 C-9,1 -6,-2 -4,-5 L4,-5 C6,-2 9,1 13,2 L11,3.4 L-11,3.4 Z");
    private static readonly Geometry BoatHull = Geometry.Parse("M-13,-1.5 C-8,1 8,1 13,-1.5 C10,4 -10,4 -13,-1.5 Z");
    private static readonly Geometry BoatRoof = Geometry.Parse("M-6,0 C-5,-6 5,-6 6,0 Z");

    public static IBrush Fill(Color color, double opacity = 1) => new ImmutableSolidColorBrush(color, opacity);

    public static IPen Line(Color color, double width, double opacity = 1) => new ImmutablePen(new ImmutableSolidColorBrush(color, opacity), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    public static IBrush Down(params (Color Color, double At)[] stops) => Gradient(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative), stops);

    public static IBrush Across(params (Color Color, double At)[] stops) => Gradient(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 0, RelativeUnit.Relative), stops);

    private static IBrush Gradient(RelativePoint from, RelativePoint to, (Color Color, double At)[] stops) =>
        new ImmutableLinearGradientBrush(stops.Select(s => new ImmutableGradientStop(s.At, s.Color)).ToList(), startPoint: from, endPoint: to);

    /// <summary>Soft in every direction: mist, and the light around a lantern.</summary>
    public static IBrush Glow(Color color, double opacity) => new ImmutableRadialGradientBrush(
        [new ImmutableGradientStop(0, Fade(color, opacity)), new ImmutableGradientStop(1, Fade(color, 0))],
        radiusX: RelativeScalar.Middle, radiusY: RelativeScalar.Middle);

    public static Color Fade(Color c, double opacity) => Color.FromArgb((byte)(255 * opacity), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Matrix Place(double x, double y, double scale, double angle = 0) =>
        Matrix.CreateRotation(angle) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y);

    /// <summary>A pagoda standing at (x, y): three roofs, its windows lit.</summary>
    public static void Pagoda(DrawingContext g, double x, double y, double scale, IBrush ink, IBrush light)
    {
        using var _ = g.PushTransform(Place(x, y, scale));
        g.FillRectangle(ink, new Rect(-9, -3, 18, 4));
        for (var i = 0; i < 3; i++)
        {
            var size = 1 - i * 0.2;
            var foot = -3 - i * 13.0;
            g.FillRectangle(ink, new Rect(-7 * size, foot - 9, 14 * size, 9.5));
            for (var w = -1; w <= 1; w++) g.FillRectangle(light, new Rect((w * 4.2 - 1.2) * size, foot - 7, 2.4 * size, 4.6));
            using (g.PushTransform(Place(0, foot - 10, size))) g.DrawGeometry(ink, null, Roof);
        }
        g.FillRectangle(ink, new Rect(-0.8, -50, 1.6, 10));
    }

    /// <summary>A bamboo stalk from (x, foot) up, leaning with the wind, with leaves at its joints.</summary>
    public static void Bamboo(DrawingContext g, double x, double foot, double height, double thick, double wind, Color ink, double opacity, int seed)
    {
        var pen = Line(ink, thick, opacity);
        var leaf = Fill(ink, opacity);
        var joints = Math.Max(3, (int)(height / (thick * 9)));
        Point At(double t) => new(x + (0.06 * height + wind * 6) * t * t, foot - height * t);
        for (var i = 0; i < joints; i++)
        {
            g.DrawLine(pen, At((i + 0.06) / joints), At((i + 0.94) / joints));
            if (i < joints / 3) continue;
            var at = At((i + 1.0) / joints);
            for (var k = 0; k < 3; k++)
            {
                var left = (i + k + seed) % 2 == 0;
                var angle = (left ? Math.PI - 0.35 : 0.35) + (left ? -1 : 1) * (k * 0.42 - 0.1) + wind * 0.08;
                using (g.PushTransform(Place(at.X, at.Y, thick * (0.5 + 0.09 * ((i * 3 + k + seed) % 4)), angle))) g.DrawGeometry(leaf, null, Leaf);
            }
        }
    }

    /// <summary>A crane in flight; <paramref name="flap"/> from -1 (wings down) to 1 (up).</summary>
    public static void Crane(DrawingContext g, double x, double y, double scale, double flap, Color color, double opacity)
    {
        using var _ = g.PushTransform(Place(x, y, scale));
        var pen = Line(color, 1.5, opacity);
        g.DrawLine(pen, new Point(-8, 1.4), new Point(9, -1));
        g.DrawLine(Line(color, 1, opacity), new Point(9, -1), new Point(15, -3));
        g.DrawLine(Line(color, 0.7, opacity), new Point(-8, 1.4), new Point(-15, 2.4));
        foreach (var side in (double[])[-1, 0.55])
        {
            var tip = new Point(-2 + side * 4, -9 * flap * (side < 0 ? 1 : 0.8) - 1);
            var wing = new StreamGeometry();
            using (var c = wing.Open())
            {
                c.BeginFigure(new Point(3, -0.4), true);
                c.QuadraticBezierTo(new Point(4 + side * 2, tip.Y * 0.7), tip + new Point(side * 4, 0));
                c.QuadraticBezierTo(new Point(-1, tip.Y * 0.35), new Point(-4, 0.8));
                c.EndFigure(true);
            }
            g.DrawGeometry(Fill(color, opacity), null, wing);
        }
    }

    /// <summary>A small covered boat on the water.</summary>
    public static void Boat(DrawingContext g, double x, double y, double scale, Color ink)
    {
        using var _ = g.PushTransform(Place(x, y, scale));
        g.DrawGeometry(Fill(ink), null, BoatHull);
        g.DrawGeometry(Fill(ink, 0.85), null, BoatRoof);
        g.DrawLine(Line(ink, 0.8), new Point(9, -9), new Point(12, 5));
    }

    /// <summary>A paper lantern, its light around it.</summary>
    public static void Lantern(DrawingContext g, double x, double y, double scale, double light, Color paper, IBrush glow)
    {
        using var _ = g.PushTransform(Place(x, y, scale));
        using (g.PushOpacity(light)) g.DrawEllipse(glow, null, new Point(0, 0), 20, 20);
        g.DrawRectangle(Down((Mix(paper, Colors.White, 0.1), 0), (Mix(paper, Color.Parse("#FFE9A8"), 0.75), 1)), null, new Rect(-4.6, -6, 9.2, 11), 3.4, 3.4);
        g.FillRectangle(Fill(Color.Parse("#5A2416")), new Rect(-2.6, 4.6, 5.2, 1.3));
    }
}
