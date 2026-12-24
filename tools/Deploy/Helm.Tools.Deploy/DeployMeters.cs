using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Helm.Tools.Deploy;

/// <summary>Colours of a meter: the theme's accent, its caution (slow) or its danger (failed).</summary>
public enum MeterTone
{
    Normal,
    Caution,
    Danger,
    Done,
}

/// <summary>A thin rounded progress bar, drawn by itself (no layout when the value changes).</summary>
public sealed class MeterBar : Control
{
    public static readonly StyledProperty<double> FractionProperty = AvaloniaProperty.Register<MeterBar, double>(nameof(Fraction));
    public static readonly StyledProperty<MeterTone> ToneProperty = AvaloniaProperty.Register<MeterBar, MeterTone>(nameof(Tone));

    static MeterBar() => AffectsRender<MeterBar>(FractionProperty, ToneProperty);

    public MeterBar() => Height = 4;

    public double Fraction
    {
        get => GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public MeterTone Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var r = new Rect(Bounds.Size);
        var radius = r.Height / 2;
        context.DrawRectangle(Meters.Track(this), null, r, radius, radius);
        var w = Math.Clamp(Fraction, 0, 1) * r.Width;
        if (w > 0) context.DrawRectangle(Meters.Fill(this, Tone), null, new Rect(0, 0, Math.Max(w, r.Height), r.Height), radius, radius);
    }
}

/// <summary>A ring with the percentage in it (the overlay's collapsed form and its header).</summary>
public sealed class MeterRing : Control
{
    public static readonly StyledProperty<double> FractionProperty = AvaloniaProperty.Register<MeterRing, double>(nameof(Fraction));
    public static readonly StyledProperty<MeterTone> ToneProperty = AvaloniaProperty.Register<MeterRing, MeterTone>(nameof(Tone));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<MeterRing, double>(nameof(Thickness), 3.5);

    static MeterRing() => AffectsRender<MeterRing>(FractionProperty, ToneProperty, ThicknessProperty);

    public double Fraction
    {
        get => GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public MeterTone Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public double Thickness
    {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = side / 2 - Thickness / 2;
        context.DrawEllipse(null, new Pen(Meters.Track(this), Thickness), centre, radius, radius);
        var f = Math.Clamp(Fraction, 0, 1);
        if (f <= 0) return;
        var pen = new Pen(Meters.Fill(this, Tone), Thickness, lineCap: PenLineCap.Round);
        if (f >= 0.999)
        {
            context.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }
        var start = -Math.PI / 2;
        var end = start + f * 2 * Math.PI;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(centre + new Point(Math.Cos(start) * radius, Math.Sin(start) * radius), false);
            g.ArcTo(centre + new Point(Math.Cos(end) * radius, Math.Sin(end) * radius), new Size(radius, radius), 0, f > 0.5, SweepDirection.Clockwise);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }
}

internal static class Meters
{
    public static IBrush Track(Control c) => Find(c, "HelmGlassStroke", Color.FromArgb(0x30, 0x80, 0x80, 0x80));

    /// <summary>A tick on a filled dot: dark on the dark theme's light colours, white on the light theme's.</summary>
    public static IBrush Ink(Control c) => c.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light ? Brushes.White : new SolidColorBrush(Color.Parse("#0B1220"));

    public static IBrush Fill(Control c, MeterTone tone) => tone switch
    {
        MeterTone.Danger => Find(c, "HelmDanger", Colors.IndianRed),
        MeterTone.Caution => Find(c, "HelmCaution", Colors.Orange),
        MeterTone.Done => Find(c, "HelmSuccess", Colors.SeaGreen),
        _ => Find(c, "HelmEyebrow", Colors.Teal),
    };

    private static IBrush Find(Control c, string key, Color fallback) =>
        c.TryFindResource(key, c.ActualThemeVariant, out var v) && v is IBrush b ? b : new SolidColorBrush(fallback);
}
