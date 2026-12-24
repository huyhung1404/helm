// The starfield (projection, cruise 0.22 → warp 3.2, how speed builds and eases, streaks turning blue) after:
// Lucian UX/UI Prompt #330 · MIT License (c) 2026 Seokwoooo · https://lucianlabs.dev/uxui-prompt/#330
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv;

public enum WarpStage
{
    Ready,
    Flying,
    Landed,
}

/// <summary>
/// The flight in the switch sheet: the planet now, the planet chosen and the project's ship between them. While the
/// switch runs the stars stretch into warp; when it is done the ship lands. Rests a while after it last changed.
/// </summary>
public sealed class WarpView : Control
{
    public static readonly StyledProperty<int> FromLookProperty = AvaloniaProperty.Register<WarpView, int>(nameof(FromLook));
    public static readonly StyledProperty<int> ToLookProperty = AvaloniaProperty.Register<WarpView, int>(nameof(ToLook));
    public static readonly StyledProperty<WarpStage> StageProperty = AvaloniaProperty.Register<WarpView, WarpStage>(nameof(Stage));
    public static readonly StyledProperty<string> ShipNameProperty = AvaloniaProperty.Register<WarpView, string>(nameof(ShipName), "");

    private const double MovesFor = 25, Cruise = 0.22, Warp = 3.2;

    private struct Star
    {
        public double X, Y, Z, C;
    }

    private static readonly IBrush Space = new ImmutableRadialGradientBrush(
        [new ImmutableGradientStop(0, Color.Parse("#142050")), new ImmutableGradientStop(1, Color.Parse("#060818"))], radius: 0.75);

    private readonly Random _random = new(330);
    private readonly Star[] _stars = new Star[180];
    private double _speed = Cruise, _time, _left, _progress, _swap = 1, _landed;
    private MotionClock.IMotionLoop? _loop;

    public WarpView()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        for (var i = 0; i < _stars.Length; i++) Spawn(ref _stars[i], 0.05 + _random.NextDouble() * 0.95);
    }

    public int FromLook { get => GetValue(FromLookProperty); set => SetValue(FromLookProperty, value); }
    public int ToLook { get => GetValue(ToLookProperty); set => SetValue(ToLookProperty, value); }
    public WarpStage Stage { get => GetValue(StageProperty); set => SetValue(StageProperty, value); }
    public string ShipName { get => GetValue(ShipNameProperty); set => SetValue(ShipNameProperty, value); }

    private void Spawn(ref Star s, double z) =>
        s = new Star { X = (_random.NextDouble() - 0.5) * 2, Y = (_random.NextDouble() - 0.5) * 2, Z = z, C = _random.NextDouble() };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ToLookProperty) _swap = 0;
        if (change.Property == ToLookProperty || change.Property == FromLookProperty || change.Property == StageProperty) Wake();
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
        _loop = MotionClock.Run(this, Tick);
    }

    private bool Tick(double dt)
    {
        dt = Math.Min(dt, 0.05);
        _left -= dt;
        _time += dt;
        var flying = Stage == WarpStage.Flying;
        _speed += ((flying ? Warp : Cruise) - _speed) * (1 - Math.Pow(flying ? 0.25 : 0.12, dt));
        // How long a switch takes is not known: the ship nears the planet and lands when it is really done.
        var goal = Stage switch { WarpStage.Landed => 1, WarpStage.Flying => 0.8, _ => 0 };
        _progress += (goal - _progress) * Math.Min(1, dt * (flying ? 1.6 : 5));
        _swap = Math.Min(1, _swap + dt / 0.45);
        _landed = Stage == WarpStage.Landed ? Math.Min(1, _landed + dt / 1.1) : 0;

        for (var i = 0; i < _stars.Length; i++)
        {
            ref var s = ref _stars[i];
            s.Z -= _speed * dt;
            if (s.Z <= 0.02) Spawn(ref s, 1);
        }
        InvalidateVisual();
        return _left > 0 || flying;
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        using var clip = g.PushClip(new RoundedRect(new Rect(0, 0, w, h), 16));
        g.FillRectangle(Space, new Rect(0, 0, w, h));

        var blue = Math.Clamp((_speed - Cruise) / 1.6, 0, 1);
        foreach (var s in _stars)
        {
            var (x, y) = (w / 2 + s.X / s.Z * 150, h / 2 + s.Y / s.Z * 150);
            if (x < -20 || x > w + 20 || y < -20 || y > h + 20) continue;
            var tail = s.Z + _speed * 0.045;
            var color = Color.FromArgb((byte)(255 * Math.Min(1, (1 - s.Z) * 1.4)), (byte)(255 - blue * 120 * s.C), (byte)(255 - blue * 40), 255);
            g.DrawLine(new Pen(new SolidColorBrush(color), Math.Max(0.6, (1 - s.Z) * 2.6), lineCap: PenLineCap.Round),
                new Point(w / 2 + s.X / tail * 150, h / 2 + s.Y / tail * 150), new Point(x + 0.01, y));
        }

        var r = Math.Min(h * 0.24, w * 0.12);
        var from = new Point(w * 0.2, h * 0.56);
        var to = new Point(w * 0.8, h * 0.5);
        PlanetArt.Draw(g, from, r * (1 - 0.25 * _progress), FromLook, _time * 1.5);
        var bend = new Point(w / 2, h * 0.02);
        Point On(double t) => from * ((1 - t) * (1 - t)) + bend * (2 * t * (1 - t)) + to * (t * t);
        var (start, end) = (0.17, 0.8);
        for (var k = 0; k <= 16; k++)
        {
            // The route: dots flowing toward the planet chosen.
            var t = start + (end - start) * ((k + _time * 1.2 % 1) / 17);
            g.DrawEllipse(new SolidColorBrush(Colors.White, 0.55), null, On(t), 1.6, 1.6);
        }
        var pop = _swap >= 1 ? 1 : 1 + 2.7 * Math.Pow(_swap - 1, 3) + 1.7 * Math.Pow(_swap - 1, 2);
        PlanetArt.Draw(g, to, r * (0.94 + 0.2 * _progress) * pop, ToLook, _time * 1.5 + 2);
        if (_landed is > 0 and < 1)
        {
            var reach = r * (1.2 + 1.3 * (1 - Math.Pow(1 - _landed, 3)));
            g.DrawEllipse(null, new Pen(new SolidColorBrush(PlanetArt.Accent(ToLook), 1 - _landed), 3.5), to, reach, reach);
        }

        var at = start + (end - start) * _progress;
        var here = On(at);
        var next = On(Math.Min(1, at + 0.02));
        PlanetArt.DrawShip(g, here + new Point(0, Stage == WarpStage.Ready ? 2.5 * Math.Sin(_time * 2.2) : 0), Math.Atan2(next.Y - here.Y, next.X - here.X),
            1.35 - 0.25 * _progress, PlanetArt.ShipColor(ShipName), Stage == WarpStage.Flying, _time);
    }
}
