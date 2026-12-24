using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv;

/// <summary>The sky behind a sheet: a nebula and stars all the way down, a planet and a passing ship behind the title. Violet
/// paper with the same sky in ink by day. Only the title's strip moves, and it comes to rest.</summary>
internal sealed class SkyView : Panel
{
    public SkyView()
    {
        IsHitTestVisible = false;
        Children.Add(new Stars());
        Children.Add(new Flyby { Height = 104, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top });
    }

    private static IBrush Cloud(string colour, double opacity)
    {
        var c = Color.Parse(colour);
        return new ImmutableRadialGradientBrush(
            [new ImmutableGradientStop(0, Color.FromArgb((byte)(255 * opacity), c.R, c.G, c.B)), new ImmutableGradientStop(1, Color.FromArgb(0, c.R, c.G, c.B))],
            radiusX: RelativeScalar.Middle, radiusY: RelativeScalar.Middle);
    }

    private sealed class Stars : Control
    {
        public Stars() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

        public override void Render(DrawingContext g)
        {
            var (w, h) = (Bounds.Width, Bounds.Height);
            var light = ActualThemeVariant == ThemeVariant.Light;
            var strength = light ? 0.2 : 0.42;
            g.DrawEllipse(Cloud("#7A4BFF", strength), null, new Point(w * 0.86, 20), w * 0.62, 170);
            g.DrawEllipse(Cloud("#2F7BFF", strength * 0.8), null, new Point(w * 0.05, h * 0.5), w * 0.6, h * 0.36);
            g.DrawEllipse(Cloud("#E04FB0", strength * 0.55), null, new Point(w * 0.9, h), w * 0.6, h * 0.3);
            var random = new Random(41);
            var ink = Color.Parse(light ? "#5B40DB" : "#FFFFFF");
            for (var i = 0; i < (int)(w * h / 3600); i++)
            {
                var size = 0.5 + 0.9 * random.NextDouble() * random.NextDouble();
                g.DrawEllipse(new ImmutableSolidColorBrush(ink, (light ? 0.16 : 0.25) + 0.4 * random.NextDouble()), null, new Point(random.NextDouble() * w, random.NextDouble() * h), size, size);
            }
        }
    }

    private sealed class Flyby : Control
    {
        private const double MovesFor = 9;
        private double _time;
        private MotionClock.IMotionLoop? _loop;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _loop = MotionClock.Run(this, dt =>
            {
                _time += dt;
                InvalidateVisual();
                return _time < MovesFor;
            });
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _loop?.Dispose();
            _loop = null;
            base.OnDetachedFromVisualTree(e);
        }

        public override void Render(DrawingContext g)
        {
            var w = Bounds.Width;
            var planet = new Point(w * 0.62, 46);
            var faint = ActualThemeVariant == ThemeVariant.Light ? 0.55 : 0.8;
            // The orbit the ship flies: it slows down and stays on it.
            g.DrawEllipse(null, new ImmutablePen(new ImmutableSolidColorBrush(Color.Parse("#A9B8FF"), 0.35), 1, new ImmutableDashStyle([2, 5], 0)), planet, 92, 30);
            using (g.PushOpacity(faint)) PlanetArt.Draw(g, planet, 21, 1, _time);
            var t = Math.Min(1, _time / MovesFor);
            var angle = Math.PI * (1.15 + 0.6 * (1 - Math.Pow(1 - t, 3)));
            var at = planet + new Point(92 * Math.Cos(angle), 30 * Math.Sin(angle));
            using (g.PushOpacity(faint)) PlanetArt.DrawShip(g, at, Math.Atan2(30 * Math.Cos(angle), -92 * Math.Sin(angle)), 0.5, Color.Parse("#FFB45E"), t < 1, _time);
        }
    }
}
