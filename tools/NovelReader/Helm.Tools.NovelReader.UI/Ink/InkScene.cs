// The layers' speeds, the setting sun and the warming sky come from:
// Lucian UX/UI Prompt #309 · MIT License (c) 2026 Seokwoooo · https://lucianlabs.dev/uxui-prompt/#309
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Helm.Core.Ui;

namespace Helm.Tools.NovelReader.Ui.Ink;

/// <summary>
/// The ink-wash landscape at the top of the library: misty peaks, a lit pavilion, cranes and paper lanterns; a moonlit
/// night in the dark theme, rice paper and a red sun in the light one, so the page's own text colours stay readable over
/// it. Scrolling moves its layers at their own speeds. It moves for a while after it shows, then rests. Only a picture:
/// it says nothing the words do not.
/// </summary>
public sealed class InkScene : Control
{
    /// <summary>How far the page is scrolled.</summary>
    public static readonly StyledProperty<double> ScrollProperty = AvaloniaProperty.Register<InkScene, double>(nameof(Scroll));

    /// <summary>The words lie under the picture (a phone), not on its left.</summary>
    public static readonly StyledProperty<bool> StackedProperty = AvaloniaProperty.Register<InkScene, bool>(nameof(Stacked));

    /// <summary>Behind a title (a sheet's, an open novel's): fainter, washed into the sheet's paper below, at rest sooner.</summary>
    public bool IsHeader { get; set; }

    /// <summary>Words and fields cover this much from the left: paper lies under all of it and the moon hangs clear of it.</summary>
    public static readonly StyledProperty<double> WordsProperty = AvaloniaProperty.Register<InkScene, double>(nameof(Words));

    /// <summary>Buttons lie over the right side: only the mountains, and the moon and the pavilion in the middle (neither on a
    /// phone, where the buttons take all the room).</summary>
    public static readonly StyledProperty<bool> QuietProperty = AvaloniaProperty.Register<InkScene, bool>(nameof(Quiet));

    private const double MovesFor = 25;
    private const double Spare = 60;   // the layers sway: they are this much wider on each side

    /// <summary>The layers' speeds, far to near.</summary>
    private static readonly double[] Speeds = [0.12, 0.28, 0.5, 0.8];

    private sealed record Look(IBrush Sky, IBrush Dusk, Color Paper, Color Disc, Color[] Ridges, Color Mist, Color Bird, Color Lantern, Color Window, Color Sheet);

    private static readonly Look Night = new(
        InkBrush.Down((Color.Parse("#0E1730"), 0), (Color.Parse("#25365F"), 0.5), (Color.Parse("#6A6C97"), 0.8), (Color.Parse("#C79A8E"), 1)),
        InkBrush.Down((Color.Parse("#1E1638"), 0), (Color.Parse("#6B4A78"), 0.55), (Color.Parse("#F0A070"), 1)),
        Color.Parse("#0F182E"), Color.Parse("#FBF1D3"),
        [Color.Parse("#6F7CA6"), Color.Parse("#43527F"), Color.Parse("#25345A"), Color.Parse("#0F1A34")],
        Color.Parse("#B9C3DE"), Color.Parse("#FFFFFF"), Color.Parse("#F0703A"), Color.Parse("#FFD37A"), Color.Parse("#111A31"));

    private static readonly Look Day = new(
        InkBrush.Down((Color.Parse("#FBF5E8"), 0), (Color.Parse("#F6E8CF"), 0.6), (Color.Parse("#EFCDA6"), 1)),
        InkBrush.Down((Color.Parse("#F3E2D6"), 0), (Color.Parse("#EDC3A2"), 0.6), (Color.Parse("#E58E62"), 1)),
        Color.Parse("#FBF5E8"), Color.Parse("#D8452C"),
        [Color.Parse("#B4C1C1"), Color.Parse("#859A9D"), Color.Parse("#4F6A71"), Color.Parse("#243C45")],
        Color.Parse("#FFFAF0"), Color.Parse("#2B3A40"), Color.Parse("#D8452C"), Color.Parse("#FFC659"), Color.Parse("#FBF5E8"));

    private readonly Ridge?[] _ridges = new Ridge?[4];
    private Geometry? _forest;
    private Size _built;
    private double _time, _left;
    private MotionClock.IMotionLoop? _loop;

    static InkScene() => AffectsRender<InkScene>(ScrollProperty, StackedProperty, WordsProperty, QuietProperty);

    public InkScene()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public double Scroll { get => GetValue(ScrollProperty); set => SetValue(ScrollProperty, value); }

    public bool Stacked { get => GetValue(StackedProperty); set => SetValue(StackedProperty, value); }

    public double Words { get => GetValue(WordsProperty); set => SetValue(WordsProperty, value); }

    public bool Quiet { get => GetValue(QuietProperty); set => SetValue(QuietProperty, value); }

    /// <summary>Moves again for a while (the library came back on screen).</summary>
    public void Wake()
    {
        _left = IsHeader ? 10 : MovesFor;
        if (_loop is { IsRunning: true } || TopLevel.GetTopLevel(this) is null) return;
        _loop = MotionClock.Run(this, dt =>
        {
            _left -= dt;
            _time += dt;
            InvalidateVisual();
            return _left > 0;
        });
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

    /// <summary>The mountains are drawn once per size; a frame only moves them.</summary>
    private void Build(double w, double h, double ground)
    {
        if (_built == new Size(w, h)) return;
        _built = new Size(w, h);
        var wide = w + Spare * 2;
        var peaks = Math.Max(3, (int)(wide / 190));
        _ridges[0] = new Ridge(wide, ground - h * 0.06, h * 0.44, peaks + 2, 3, 11);
        _ridges[1] = new Ridge(wide, ground + h * 0.02, h * 0.42, peaks + 1, 5, 23);
        _ridges[2] = new Ridge(wide, ground + h * 0.12, h * 0.38, peaks, 6, 8);
        _ridges[3] = new Ridge(wide, h * 0.96, h * 0.13, peaks, 4, 5);
        // The nearest slope is a pine wood.
        var random = new Random(4);
        var wood = new StreamGeometry();
        using (var g = wood.Open())
        {
            for (var x = 0.0; x < wide; x += 7 + 8 * random.NextDouble())
            {
                var tall = h * (0.05 + 0.07 * random.NextDouble());
                var foot = _ridges[3]!.TopAt(x) + 6;
                g.BeginFigure(new Point(x, foot - tall), true);
                g.LineTo(new Point(x + tall * 0.24, foot));
                g.LineTo(new Point(x - tall * 0.24, foot));
                g.EndFigure(true);
            }
        }
        _forest = wood;
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        var look = ActualThemeVariant == ThemeVariant.Light ? Day : Night;
        // The picture: the whole card, or its top on a phone.
        var tall = Stacked ? Math.Min(h, 190) : h;
        var ground = tall * 0.84;
        Build(w, tall, ground);

        var scroll = Math.Max(0, Scroll);
        var p = Math.Min(1, scroll / 420);
        g.FillRectangle(look.Sky, new Rect(0, 0, w, tall));
        if (p > 0)
            using (g.PushOpacity(p)) g.FillRectangle(look.Dusk, new Rect(0, 0, w, tall));

        // The moon (the sun by day) sinks behind the peaks as the page scrolls.
        var bare = Quiet && w < 640;
        var disc = new Point(Quiet ? w * 0.6 : !Stacked && Words > 0 ? Math.Max(w * 0.6, Words + 90) : w * (IsHeader ? 0.72 : Stacked ? 0.66 : 0.6), tall * (IsHeader ? 0.36 : 0.27) + p * tall * 0.5);
        var round = Math.Clamp(tall * 0.115, 17, 32) * (1 + p * 0.25);
        if (!bare)
        {
            g.DrawEllipse(InkBrush.Glow(look.Disc, 0.42), null, disc, round * 3, round * 3);
            g.DrawEllipse(InkBrush.Fill(look.Disc), null, disc, round, round);
        }

        for (var i = 0; i < 4; i++)
        {
            var speed = Speeds[i];
            var y = scroll * (1 - speed) * -0.35 + p * 40 * speed;
            var x = -Spare + Math.Sin(_time * 0.12 + i) * (3 + i * 4);
            using (g.PushTransform(Matrix.CreateTranslation(x, y)))
            {
                var ink = look.Ridges[i];
                // Ink at the peaks, washed out into mist at the feet.
                var wash = i == 3 ? InkBrush.Fill(ink) : InkBrush.Down((ink, 0), (InkBrush.Mix(ink, look.Mist, 0.55), 1));
                if (i == 2 && !bare)
                {
                    var at = _ridges[2]!.PeakBetween(Spare + w * (Quiet ? 0.42 : Stacked ? 0.72 : 0.74), Spare + w * (Quiet ? 0.54 : 0.9));
                    var top = _ridges[2]!.TopAt(at) + 3;
                    g.DrawEllipse(InkBrush.Glow(look.Window, 0.4), null, new Point(at, top - 20), 46, 46);
                    InkBrush.Pagoda(g, at, top, Math.Clamp(tall / 230, 0.7, 1.25), InkBrush.Fill(ink), InkBrush.Fill(look.Window));
                }
                g.DrawGeometry(wash, null, _ridges[i]!.Shape);
                if (i == 3)
                {
                    g.DrawGeometry(wash, null, _forest!);
                    g.FillRectangle(wash, new Rect(0, tall * 0.96, w + Spare * 2, tall));
                }
            }
            if (i < 3) Mist(g, look, i, w, ground + (i - 1.6) * tall * 0.09 + y);
            if (i == 1 && !Quiet) Birds(g, look, w, tall);
        }
        if (!Quiet) Lanterns(g, look, w, tall);
        if (!IsHeader && (!Stacked || w > 340))
        {
            var wind = Math.Sin(_time * 0.9) + 0.4 * Math.Sin(_time * 2.3);
            for (var i = 0; i < 3; i++)
                InkBrush.Bamboo(g, w - 8 - i * 17, tall + 8, tall * (0.95 - i * 0.2), 4.2 - i * 0.8, -3 + wind * 0.5, look.Ridges[3], 1 - i * 0.18, i);
        }

        // Paper under the words.
        if (IsHeader)
        {
            g.FillRectangle(InkBrush.Across((InkBrush.Fade(look.Sheet, 0.9), 0), (InkBrush.Fade(look.Sheet, 0.62), 0.5), (InkBrush.Fade(look.Sheet, 0.3), 1)), new Rect(0, 0, w, h));
            g.FillRectangle(InkBrush.Down((InkBrush.Fade(look.Sheet, 0), 0), (look.Sheet, 1)), new Rect(0, h * 0.4, w, h * 0.6 + 1));
        }
        else if (Stacked)
        {
            g.FillRectangle(InkBrush.Down((InkBrush.Fade(look.Paper, 0), 0), (InkBrush.Fade(look.Paper, 0.94), 0.4), (look.Paper, 1)), new Rect(0, tall * 0.46, w, tall * 0.54 + 1));
            g.FillRectangle(InkBrush.Fill(look.Paper), new Rect(0, tall, w, Math.Max(0, h - tall)));
        }
        else if (Words > 0)
        {
            g.FillRectangle(InkBrush.Fill(look.Paper, 0.9), new Rect(0, 0, Math.Min(w, Words), h));
            g.FillRectangle(InkBrush.Across((InkBrush.Fade(look.Paper, 0.9), 0), (InkBrush.Fade(look.Paper, 0), 1)), new Rect(Words, 0, 170, h));
        }
        else g.FillRectangle(InkBrush.Across((InkBrush.Fade(look.Paper, 0.96), 0), (InkBrush.Fade(look.Paper, 0.88), 0.62), (InkBrush.Fade(look.Paper, 0), 1)), new Rect(0, 0, Math.Min(w, Math.Max(w * 0.6, 520)), h));
    }

    private void Mist(DrawingContext g, Look look, int layer, double w, double y)
    {
        for (var i = 0; i < 3; i++)
        {
            var wide = w * (0.26 + 0.07 * ((i + layer) % 3));
            var x = (w * (0.2 + i * 0.36 + layer * 0.13) + _time * (5 + layer * 3)) % (w + wide * 2) - wide * 0.5;
            g.DrawEllipse(InkBrush.Glow(look.Mist, 0.34 - layer * 0.05), null, new Point(x, y + i % 2 * 8), wide, 15 + layer * 3);
        }
    }

    private void Birds(DrawingContext g, Look look, double w, double h)
    {
        for (var i = 0; i < 3; i++)
        {
            var x = (w * 0.76 + i * 30 + _time * 9) % (w + 80) - 20;
            InkBrush.Crane(g, x, h * 0.2 + Math.Abs(i - 1) * 13 + 3 * Math.Sin(_time * 0.8 + i), 0.85 - i * 0.12, Math.Sin(_time * 3.1 + i * 1.1) * 0.6 + 0.5, look.Bird, 0.92);
        }
    }

    private void Lanterns(DrawingContext g, Look look, double w, double h)
    {
        var glow = InkBrush.Glow(look.Lantern, 0.55);
        for (var i = 0; i < 7; i++)
        {
            var way = (i * 0.37 + 0.14 + _time * (0.008 + 0.002 * (i % 3))) % 1;
            var from = Stacked ? 0.08 : 0.5;
            var x = w * (from + (0.94 - from) * ((i * 0.618) % 1)) + 7 * Math.Sin(_time * 0.6 + i * 2);
            // They appear out of the mist and go out at the top.
            var light = Math.Clamp(Math.Min(way * 6, (1 - way) * 5), 0, 1);
            using (g.PushOpacity(light)) InkBrush.Lantern(g, x, h * (0.86 - 0.84 * way), 0.62 + 0.4 * (i % 3) / 2, 0.8 + 0.2 * Math.Sin(_time * 2.2 + i), look.Lantern, glow);
        }
    }
}
