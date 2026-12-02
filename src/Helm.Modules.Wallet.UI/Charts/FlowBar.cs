using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Helm.Core.Ui;

namespace Helm.Modules.Wallet.Ui;

/// <summary>The colour a <see cref="FlowBar"/> or <see cref="RingGauge"/> draws in.</summary>
public enum FlowTone
{
    Accent,
    Income,
    Danger,
    Muted,
}

/// <summary>
/// One amount as a thick rounded bar against the largest amount of its card (the overview's Đã chi / Thu vào). It slides
/// out from the left when shown and glides to a new length when the amount changes; a thin mark can show where another
/// amount stands (last month by this day). Drawn by itself, so only the bar is redrawn while it moves.
/// </summary>
public sealed class FlowBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<FlowBar, double>(nameof(Value));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<FlowBar, double>(nameof(Maximum));
    public static readonly StyledProperty<double> MarkProperty = AvaloniaProperty.Register<FlowBar, double>(nameof(Mark), -1);
    public static readonly StyledProperty<FlowTone> ToneProperty = AvaloniaProperty.Register<FlowBar, FlowTone>(nameof(Tone));

    private const double Seconds = 0.7;
    private double _shown;
    private double _from;
    private double _t = Seconds;
    private MotionClock.IMotionLoop? _moving;

    static FlowBar()
    {
        AffectsRender<FlowBar>(ToneProperty, MarkProperty);
    }

    public FlowBar()
    {
        Height = 12;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>Another amount on the same scale, as a thin mark; below 0 none.</summary>
    public double Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    public FlowTone Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    private double Target => Maximum <= 0 ? 0 : Math.Clamp(Value / Maximum, 0, 1);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shown = 0;
        MoveTo();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == MaximumProperty) MoveTo();
    }

    private void MoveTo()
    {
        if (VisualRoot is null) return;
        _from = _shown;
        _t = 0;
        _moving?.Dispose();
        _moving = MotionClock.Run(this, seconds =>
        {
            _t += seconds;
            var k = Math.Clamp(_t / Seconds, 0, 1);
            _shown = _from + (Target - _from) * (1 - Math.Pow(1 - k, 3));
            InvalidateVisual();
            return k < 1;
        });
    }

    internal static IBrush Brush(Control control, FlowTone tone, bool dark) => tone switch
    {
        FlowTone.Income => control.TryFindResource("HelmSuccess", control.ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.SeaGreen,
        FlowTone.Danger => control.TryFindResource("HelmDanger", control.ActualThemeVariant, out var d) && d is IBrush db ? db : Brushes.IndianRed,
        FlowTone.Muted => WalletTheme.Brush(WalletPalette.Muted(dark)),
        _ => WalletTheme.Accent(control),
    };

    public override void Render(DrawingContext context)
    {
        var dark = WalletTheme.IsDark(this);
        var w = Bounds.Width;
        var h = Bounds.Height;
        var r = h / 2;
        context.DrawRectangle(WalletTheme.Brush(WalletPalette.Track(dark)), null, new Rect(0, 0, w, h), r, r);
        var fill = _shown * w;
        if (fill > 0.5) context.DrawRectangle(Brush(this, Tone, dark), null, new Rect(0, 0, Math.Max(h, fill), h), r, r);
        if (Mark >= 0 && Maximum > 0)
        {
            var x = Math.Round(Math.Clamp(Mark / Maximum, 0, 1) * w);
            context.DrawRectangle(WalletTheme.Primary(this), null, new Rect(Math.Clamp(x - 1, 0, Math.Max(0, w - 2)), -3, 2, h + 6));
        }
    }
}

/// <summary>
/// A share as a ring (the funds used this month): the arc sweeps round from the top when shown and to a new share when it
/// changes; red once it is over. The text in the middle is XAML on top of it.
/// </summary>
public sealed class RingGauge : Control
{
    public static readonly StyledProperty<double> PercentProperty = AvaloniaProperty.Register<RingGauge, double>(nameof(Percent));
    public static readonly StyledProperty<double> PaceProperty = AvaloniaProperty.Register<RingGauge, double>(nameof(Pace), -1);
    public static readonly StyledProperty<bool> IsOverProperty = AvaloniaProperty.Register<RingGauge, bool>(nameof(IsOver));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<RingGauge, double>(nameof(Thickness), 12);

    private const double Seconds = 0.9;
    private double _shown;
    private double _from;
    private double _t = Seconds;
    private MotionClock.IMotionLoop? _moving;

    static RingGauge()
    {
        AffectsRender<RingGauge>(IsOverProperty, PaceProperty, ThicknessProperty);
    }

    public RingGauge() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>0–100 (more draws full and red with <see cref="IsOver"/>).</summary>
    public double Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }

    /// <summary>Where the month is (a tick on the ring); below 0 none.</summary>
    public double Pace { get => GetValue(PaceProperty); set => SetValue(PaceProperty, value); }

    public bool IsOver { get => GetValue(IsOverProperty); set => SetValue(IsOverProperty, value); }

    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shown = 0;
        MoveTo();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PercentProperty) MoveTo();
    }

    private void MoveTo()
    {
        if (VisualRoot is null) return;
        var target = Math.Clamp(Percent, 0, 100) / 100;
        _from = _shown;
        _t = 0;
        _moving?.Dispose();
        _moving = MotionClock.Run(this, seconds =>
        {
            _t += seconds;
            var k = Math.Clamp(_t / Seconds, 0, 1);
            _shown = _from + (target - _from) * (1 - Math.Pow(1 - k, 3));
            InvalidateVisual();
            return k < 1;
        });
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 20) return;
        var dark = WalletTheme.IsDark(this);
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = size / 2 - Thickness / 2 - 1;
        context.DrawEllipse(null, new Pen(WalletTheme.Brush(WalletPalette.Track(dark)), Thickness), center, radius, radius);
        if (_shown > 0.002)
        {
            var brush = IsOver ? FlowBar.Brush(this, FlowTone.Danger, dark) : WalletTheme.Accent(this);
            context.DrawGeometry(null, new Pen(brush, Thickness, lineCap: PenLineCap.Round), Arc(center, radius, Math.Min(_shown, 0.9999)));
        }
        if (Pace >= 0)
        {
            var a = (Math.Clamp(Pace, 0, 100) / 100 * 360 - 90) * Math.PI / 180;
            var inner = radius - Thickness / 2 - 2;
            var outer = radius + Thickness / 2 + 2;
            context.DrawLine(new Pen(WalletTheme.Primary(this), 2), center + new Vector(Math.Cos(a) * inner, Math.Sin(a) * inner),
                center + new Vector(Math.Cos(a) * outer, Math.Sin(a) * outer));
        }
    }

    private static Geometry Arc(Point c, double r, double share)
    {
        var end = (share * 360 - 90) * Math.PI / 180;
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(new Point(c.X, c.Y - r), false);
        ctx.ArcTo(new Point(c.X + Math.Cos(end) * r, c.Y + Math.Sin(end) * r), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise);
        ctx.EndFigure(false);
        return geometry;
    }
}
