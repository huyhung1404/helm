using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// One planet, in a card or a tile. While <see cref="IsActive"/> (its card is pointed at or chosen) it turns and swells
/// with a small overshoot; otherwise it eases back and rests without a frame.
/// </summary>
public sealed class PlanetView : Control
{
    public static readonly StyledProperty<int> LookProperty = AvaloniaProperty.Register<PlanetView, int>(nameof(Look));
    public static readonly StyledProperty<bool> IsActiveProperty = AvaloniaProperty.Register<PlanetView, bool>(nameof(IsActive));

    /// <summary>Turns this long after it becomes active, then rests even if it stays so.</summary>
    private const double TurnsFor = 12;

    private double _time = 1.7, _scale = 1, _speed, _left;
    private MotionClock.IMotionLoop? _loop;

    static PlanetView() => AffectsRender<PlanetView>(LookProperty);

    public PlanetView() => IsHitTestVisible = false;

    public int Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty) Wake();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsActive) Wake();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _loop?.Dispose();
        _loop = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void Wake()
    {
        _left = TurnsFor;
        if (_loop is { IsRunning: true } || TopLevel.GetTopLevel(this) is null) return;
        _loop = MotionClock.Run(this, dt =>
        {
            _left -= dt;
            var target = IsActive ? 1.16 : 1;
            // A spring with a little overshoot, like the orbiting icons it is taken from.
            _speed += ((target - _scale) * 170 - _speed * 15) * Math.Min(dt, 0.033);
            _scale += _speed * Math.Min(dt, 0.033);
            _time += dt * (IsActive ? 3 : 1);
            InvalidateVisual();
            if ((IsActive && _left > 0) || Math.Abs(target - _scale) > 0.002 || Math.Abs(_speed) > 0.01) return true;
            (_scale, _speed) = (target, 0);
            return false;
        });
    }

    public override void Render(DrawingContext context) =>
        PlanetArt.Draw(context, new Point(Bounds.Width / 2, Bounds.Height / 2), Math.Min(Bounds.Width, Bounds.Height) * 0.29 * _scale, Look, _time);
}

/// <summary>A project's ship, standing still in its card.</summary>
public sealed class ShipView : Control
{
    public static readonly StyledProperty<string> ShipNameProperty = AvaloniaProperty.Register<ShipView, string>(nameof(ShipName), "");

    static ShipView() => AffectsRender<ShipView>(ShipNameProperty);

    public ShipView() => IsHitTestVisible = false;

    public string ShipName
    {
        get => GetValue(ShipNameProperty);
        set => SetValue(ShipNameProperty, value);
    }

    public override void Render(DrawingContext context) =>
        PlanetArt.DrawShip(context, new Point(Bounds.Width / 2, Bounds.Height / 2), -0.5, Bounds.Width / 34, PlanetArt.ShipColor(ShipName), engine: false, 0);
}
