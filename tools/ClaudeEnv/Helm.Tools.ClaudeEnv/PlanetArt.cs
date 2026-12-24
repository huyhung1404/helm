using Avalonia;
using Avalonia.Media;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// The pictures of Env Switch, drawn: six planets (one per profile; 0, the sun, is the Claude account) and a ship per
/// project. The only place with their colours; they are bright enough to stand on Helm's dark and light backgrounds.
/// </summary>
public static class PlanetArt
{
    public const int Count = 6;

    private sealed record Palette(string Name, Color Light, Color Mid, Color Deep, Color Detail);

    private static readonly Palette[] Palettes =
    [
        new("Mặt trời", Color.Parse("#FFE1A8"), Color.Parse("#FF8A5B"), Color.Parse("#D9432F"), Color.Parse("#FFC46B")),
        new("Tím có vành", Color.Parse("#E3C8FF"), Color.Parse("#9B6BFF"), Color.Parse("#4B2BBF"), Color.Parse("#F3A6FF")),
        new("Đại dương", Color.Parse("#B8FFF0"), Color.Parse("#1FC7C1"), Color.Parse("#0A6F93"), Color.Parse("#A6F36B")),
        new("Kẹo hồng", Color.Parse("#FFD9EC"), Color.Parse("#FF6FB1"), Color.Parse("#B52A86"), Color.Parse("#FFF0B8")),
        new("Hổ phách", Color.Parse("#FFF0B0"), Color.Parse("#F5B52E"), Color.Parse("#B0620C"), Color.Parse("#9A4F0A")),
        new("Băng xanh", Color.Parse("#E4F5FF"), Color.Parse("#4F9DFF"), Color.Parse("#1D3FBF"), Color.Parse("#BFE9FF")),
    ];

    private static readonly Color[] Ships =
    [
        Color.Parse("#FF7A66"), Color.Parse("#FFC93C"), Color.Parse("#5EE6A8"), Color.Parse("#58C7FF"),
        Color.Parse("#B79BFF"), Color.Parse("#FF8FC7"), Color.Parse("#A8E05F"), Color.Parse("#FFA24C"),
    ];

    /// <summary>A ship pointing right, about 26 long, its middle at 0,0.</summary>
    private static Geometry ShipBody { get; } = Geometry.Parse("F1 M17,0 C13,-3.6 8,-5 3,-5 L-5,-5 L-13,-11 L-11,-4 L-11,4 L-13,11 L-5,5 L3,5 C8,5 13,3.6 17,0 Z");
    private static readonly Geometry ShipHull = Geometry.Parse("M8,-4.4 C5,-5 4,-5 3,-5 L-7,-5 L-7,5 L3,5 C4,5 5,5 8,4.4 Q10,0 8,-4.4 Z");
    private static readonly Geometry Flame = Geometry.Parse("M-11,-3.4 Q-19,-2.4 -27,0 Q-19,2.4 -11,3.4 Z");
    private static readonly Geometry[] Blobs =
    [
        Geometry.Parse("M-.42,-.5 C-.1,-.72 .25,-.5 .16,-.26 C.1,-.08 -.12,-.16 -.2,.04 C-.3,.2 -.62,-.2 -.42,-.5 Z"),
        Geometry.Parse("M.5,.02 C.78,-.1 .98,.14 .82,.34 C.66,.56 .34,.46 .3,.28 C.28,.14 .36,.08 .5,.02 Z"),
        Geometry.Parse("M-.2,.42 C.02,.34 .2,.5 .1,.64 C-.02,.78 -.36,.72 -.34,.56 C-.33,.48 -.28,.45 -.2,.42 Z"),
    ];

    private static readonly IBrush?[] Glows = new IBrush?[Count], Bodies = new IBrush?[Count];
    private static readonly IBrush Shade = Radial(new RelativePoint(0.34, 0.28, RelativeUnit.Relative), 0.86,
        (0.0, Color.FromArgb(70, 255, 255, 255)), (0.28, Color.FromArgb(0, 255, 255, 255)), (0.62, Color.FromArgb(0, 6, 8, 30)), (1.0, Color.FromArgb(150, 6, 8, 30)));

    private static int Index(int look) => ((look % Count) + Count) % Count;

    public static string NameOf(int look) => Palettes[Index(look)].Name;

    public static Color Accent(int look) => Palettes[Index(look)].Mid;

    /// <summary>The ship colour of a project: always the same for the same name.</summary>
    public static Color ShipColor(string name)
    {
        var hash = name.Aggregate(2166136261u, (h, c) => unchecked((h ^ char.ToLowerInvariant(c)) * 16777619u));
        return Ships[(hash ^ (hash >> 15)) % (uint)Ships.Length];
    }

    /// <summary>A card's wash: the planet's colour from the planet's side, gone before the text.</summary>
    public static IBrush Wash(int look)
    {
        var c = Accent(look);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 0.2, RelativeUnit.Relative),
            GradientStops = { new(Color.FromArgb(120, c.R, c.G, c.B), 0), new(Color.FromArgb(34, c.R, c.G, c.B), 0.55), new(Color.FromArgb(10, c.R, c.G, c.B), 1) },
        };
    }

    private static RadialGradientBrush Radial(RelativePoint center, double radius, params (double At, Color Color)[] stops)
    {
        var brush = new RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = new RelativeScalar(radius, RelativeUnit.Relative), RadiusY = new RelativeScalar(radius, RelativeUnit.Relative) };
        foreach (var (at, color) in stops) brush.GradientStops.Add(new GradientStop(color, at));
        return brush;
    }

    /// <summary>Draws a planet; <paramref name="time"/> (seconds) turns it.</summary>
    public static void Draw(DrawingContext g, Point center, double r, int look, double time)
    {
        if (r < 1) return;
        var i = Index(look);
        var p = Palettes[i];
        Glows[i] ??= Radial(RelativePoint.Center, 0.5, (0, Color.FromArgb(150, p.Mid.R, p.Mid.G, p.Mid.B)), (0.55, Color.FromArgb(70, p.Mid.R, p.Mid.G, p.Mid.B)), (1, Color.FromArgb(0, p.Mid.R, p.Mid.G, p.Mid.B)));
        Bodies[i] ??= Radial(new RelativePoint(0.34, 0.28, RelativeUnit.Relative), 0.85, (0, p.Light), (0.45, p.Mid), (1, p.Deep));
        var detail = new SolidColorBrush(p.Detail, 0.75);

        using var _ = g.PushTransform(Matrix.CreateScale(r, r) * Matrix.CreateTranslation(center.X, center.Y));
        var disc = new Rect(-1, -1, 2, 2);
        g.DrawEllipse(Glows[i], null, new Point(), 1.55, 1.55);
        if (i == 0) Rays(g, p, time);
        if (i == 1) Ring(g, p, front: false);
        if (i == 5 && Math.Sin(time * 0.6) < 0) Moon(g, p, time);

        using (g.PushGeometryClip(new EllipseGeometry(disc)))
        {
            g.DrawEllipse(Bodies[i], null, new Point(), 1, 1);
            switch (i)
            {
                case 0:
                    for (var k = 0; k < 3; k++) Band(g, new Pen(detail, 0.1, lineCap: PenLineCap.Round), -0.5 + k * 0.48, 0.13, time * 0.35 + k * 2);
                    break;
                case 1:
                    Band(g, new Pen(detail, 0.12), -0.42, 0.05, time * 0.3);
                    Band(g, new Pen(new SolidColorBrush(p.Light, 0.4), 0.2), 0.02, 0.04, time * 0.24 + 1);
                    Band(g, new Pen(detail, 0.08), 0.42, 0.05, time * 0.3 + 3);
                    break;
                case 3:
                    for (var k = 0; k < 4; k++)
                        Band(g, new Pen(k % 2 == 0 ? detail : new SolidColorBrush(p.Light, 0.55), 0.2), -0.72 + k * 0.46, 0.1, time * 0.4 + k * 1.4);
                    break;
                case 2:
                    Scroll(g, time * 0.09, () => { foreach (var blob in Blobs) g.DrawGeometry(detail, null, blob); });
                    break;
                case 4:
                    Scroll(g, time * 0.08, () =>
                    {
                        (double X, double Y, double R)[] craters = [(-0.45, -0.35, 0.2), (0.25, -0.05, 0.27), (-0.25, 0.42, 0.16), (0.72, 0.5, 0.18), (0.62, -0.58, 0.13)];
                        foreach (var c in craters)
                        {
                            g.DrawEllipse(new SolidColorBrush(p.Light, 0.55), null, new Point(c.X + 0.03, c.Y + 0.04), c.R, c.R);
                            g.DrawEllipse(new SolidColorBrush(p.Detail, 0.65), null, new Point(c.X, c.Y), c.R, c.R);
                        }
                    });
                    break;
                default:
                    Band(g, new Pen(new SolidColorBrush(p.Light, 0.7), 0.3), -0.86, 0.08, time * 0.3);
                    Band(g, new Pen(detail, 0.07), 0.1, 0.12, time * 0.35 + 2);
                    Band(g, new Pen(new SolidColorBrush(p.Light, 0.7), 0.26), 0.9, 0.07, time * 0.3 + 1);
                    break;
            }
            g.DrawEllipse(Shade, null, new Point(), 1, 1);
        }
        if (i == 1) Ring(g, p, front: true);
        if (i == 5 && Math.Sin(time * 0.6) >= 0) Moon(g, p, time);
    }

    private static void Rays(DrawingContext g, Palette p, double time)
    {
        var pen = new Pen(new SolidColorBrush(p.Detail, 0.85), 0.09, lineCap: PenLineCap.Round);
        for (var k = 0; k < 12; k++)
        {
            var a = time * 0.12 + k * Math.PI / 6;
            var to = (k % 2 == 0 ? 1.36 : 1.24) + 0.05 * Math.Sin(time * 2 + k);
            g.DrawLine(pen, new Point(Math.Cos(a) * 1.13, Math.Sin(a) * 1.13), new Point(Math.Cos(a) * to, Math.Sin(a) * to));
        }
    }

    private static void Ring(DrawingContext g, Palette p, bool front)
    {
        using var turn = g.PushTransform(Matrix.CreateRotation(-0.3));
        using var half = g.PushClip(new Rect(-2, front ? 0 : -2, 4, 2));
        g.DrawEllipse(null, new Pen(new SolidColorBrush(p.Detail, 0.9), 0.13), new Point(), 1.52, 0.4);
        g.DrawEllipse(null, new Pen(new SolidColorBrush(p.Light, 0.5), 0.05), new Point(), 1.7, 0.47);
    }

    private static void Moon(DrawingContext g, Palette p, double time) =>
        g.DrawEllipse(new SolidColorBrush(p.Light), null, new Point(1.42 * Math.Cos(time * 0.6), 0.36 * Math.Sin(time * 0.6)), 0.17, 0.17);

    /// <summary>A wavy stripe across the planet; the wave travels with <paramref name="phase"/>.</summary>
    private static void Band(DrawingContext g, IPen pen, double y, double wave, double phase)
    {
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(new Point(-1.1, y + wave * Math.Sin(phase - 3.3)), false);
            for (var x = -0.9; x <= 1.11; x += 0.2) c.LineTo(new Point(x, y + wave * Math.Sin(phase + x * 3)));
            c.EndFigure(false);
        }
        g.DrawGeometry(null, pen, line);
    }

    /// <summary>A surface that moves sideways and comes round again, as a turning planet's does.</summary>
    private static void Scroll(DrawingContext g, double turns, Action draw)
    {
        const double around = 2.4;
        var x = (turns - Math.Floor(turns)) * around;
        foreach (var offset in new[] { x - around, x })
            using (g.PushTransform(Matrix.CreateTranslation(offset, 0))) draw();
    }

    /// <summary>Draws a ship heading along <paramref name="angle"/>, with its engine on when it is running or flying.</summary>
    public static void DrawShip(DrawingContext g, Point at, double angle, double scale, Color color, bool engine, double time)
    {
        using var _ = g.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateRotation(angle) * Matrix.CreateTranslation(at.X, at.Y));
        if (engine)
        {
            using var flicker = g.PushTransform(Matrix.CreateTranslation(10, 0) * Matrix.CreateScale(0.85 + 0.25 * Math.Sin(time * 21), 1) * Matrix.CreateTranslation(-10, 0));
            g.DrawGeometry(new SolidColorBrush(Color.Parse("#FFB13C")), null, Flame);
        }
        g.DrawGeometry(new SolidColorBrush(color), new Pen(new SolidColorBrush(Color.Parse("#22305C"), 0.7), 1.6), ShipBody);
        // A white hull between the coloured nose and fins, with two windows: a rocket, at any size.
        g.DrawGeometry(Brushes.White, null, ShipHull);
        g.DrawEllipse(new SolidColorBrush(Color.Parse("#2B4C9B")), null, new Point(3.6, 0), 2, 2);
        g.DrawEllipse(new SolidColorBrush(Color.Parse("#2B4C9B")), null, new Point(-2.4, 0), 2, 2);
    }
}
