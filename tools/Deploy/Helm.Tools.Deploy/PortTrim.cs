using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Helm.Tools.Deploy;

/// <summary>Three rows of waves along the bottom of the floating bar. They stand still: the port above them moves.</summary>
public sealed class WaveEdge : Control
{
    private static readonly IBrush[] Water = [.. new[] { 0.16, 0.22, 0.34 }.Select(o => new ImmutableSolidColorBrush(Color.Parse("#2F9C9A"), o))];

    public WaveEdge() => IsHitTestVisible = false;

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
                    // A crest that leans forward, then a long trough.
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

/// <summary>The ribs of a container's wall, over its colour.</summary>
public sealed class Corrugated : Control
{
    private static readonly IBrush Shade = new ImmutableSolidColorBrush(Colors.Black, 0.22);

    public Corrugated() => IsHitTestVisible = false;

    public override void Render(DrawingContext g)
    {
        for (var y = 3.0; y < Bounds.Height; y += 6) g.FillRectangle(Shade, new Rect(0, y, Bounds.Width, 2));
    }
}
