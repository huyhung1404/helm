// The steps (a line filling to the next one, a tick on each finished step, a ring round the current one) after:
// Lucian UX/UI Prompt #444 · MIT License (c) 2026 Seokwoooo · https://lucianlabs.dev/uxui-prompt/#444
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Helm.Core.Ui;

namespace Helm.Tools.Deploy;

/// <summary>An item's way out: Queue, Build, Publish, Verify, Live, with the line filled as far as it has come.</summary>
public sealed class StageTrack : Control
{
    public static readonly StyledProperty<double> PositionProperty = AvaloniaProperty.Register<StageTrack, double>(nameof(Position));
    public static readonly StyledProperty<MeterTone> ToneProperty = AvaloniaProperty.Register<StageTrack, MeterTone>(nameof(Tone));
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<StageTrack, bool>(nameof(Compact));

    public static readonly string[] Steps = ["Xếp hàng", "Build", "Phát hành", "Kiểm tra", "Đã ra"];

    private static readonly Geometry Tick = Geometry.Parse("M-3.2,0.2 L-0.9,2.5 L3.4,-2.4");

    private double _shown = -1;
    private MotionClock.IMotionLoop? _loop;

    static StageTrack()
    {
        AffectsRender<StageTrack>(PositionProperty, ToneProperty);
        AffectsMeasure<StageTrack>(CompactProperty);
    }

    public StageTrack()
    {
        IsHitTestVisible = false;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>0 to 4: the step it is at, and how far on the way to the next.</summary>
    public double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    public MeterTone Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    /// <summary>Small dots, no names (the floating bar).</summary>
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 300 : available.Width, Compact ? 12 : 42);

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PositionProperty) Wake();
    }

    private void Wake()
    {
        if (_loop is { IsRunning: true } || TopLevel.GetTopLevel(this) is null) return;
        if (_shown < 0) _shown = 0;
        _loop = MotionClock.Run(this, dt =>
        {
            _shown += (Position - _shown) * Math.Min(1, dt * 6);
            if (Math.Abs(Position - _shown) < 0.004) _shown = Position;
            InvalidateVisual();
            return _shown != Position;
        });
    }

    public override void Render(DrawingContext g)
    {
        var track = Meters.Track(this);
        var fill = Meters.Fill(this, Tone);
        var quiet = this.TryFindResource("HelmSecondaryText", ActualThemeVariant, out var s) && s is IBrush b ? b : Brushes.Gray;
        var strong = TextElement.GetForeground(this) ?? quiet;
        var r = Compact ? 3.5 : 9;
        var y = Compact ? Bounds.Height / 2 : 11;
        // The first and last names are as wide as the others: the dots stand in from the edges.
        var side = Compact ? r + 1 : 22;
        var step = (Bounds.Width - side * 2) / (Steps.Length - 1);
        var shown = Math.Max(0, _shown);
        double X(double at) => side + step * at;
        var gap = Compact ? 3 : 6;

        for (var i = 0; i < Steps.Length - 1; i++)
        {
            var (from, to) = (X(i) + r + gap, X(i + 1) - r - gap);
            var thick = Compact ? 2.5 : 3;
            g.DrawLine(new Pen(track, thick, lineCap: PenLineCap.Round), new Point(from, y), new Point(to, y));
            var part = Math.Clamp(shown - i, 0, 1);
            if (part > 0.01) g.DrawLine(new Pen(fill, thick, lineCap: PenLineCap.Round), new Point(from, y), new Point(from + (to - from) * part, y));
        }
        var current = (int)Math.Floor(Position + 1e-6);
        for (var i = 0; i < Steps.Length; i++)
        {
            var at = new Point(X(i), y);
            var done = i < current || Tone == MeterTone.Done;
            var reached = shown >= i - 0.02;
            if (done && reached)
            {
                g.DrawEllipse(fill, null, at, r, r);
                if (!Compact) g.DrawGeometry(null, new Pen(Meters.Ink(this), 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Moved(at));
            }
            else if (i == current && reached)
            {
                using (g.PushOpacity(0.25)) g.DrawEllipse(null, new Pen(fill, Compact ? 2 : 4), at, r + (Compact ? 1 : 2), r + (Compact ? 1 : 2));
                g.DrawEllipse(null, new Pen(fill, 2), at, r - 1, r - 1);
                g.DrawEllipse(fill, null, at, r * 0.36, r * 0.36);
            }
            else
            {
                g.DrawEllipse(null, new Pen(track, 2), at, r - 1, r - 1);
            }
            if (Compact) continue;
            var now = i == current;
            var text = new FormattedText(Steps[i], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, now ? FontWeight.SemiBold : FontWeight.Normal), 12, now ? strong : quiet);
            g.DrawText(text, new Point(at.X - text.Width / 2, 25));
        }
    }

    private static Geometry Moved(Point at)
    {
        var tick = Tick.Clone();
        tick.Transform = new TranslateTransform(at.X, at.Y);
        return tick;
    }
}

/// <summary>Cards in columns as wide as fit (at least <see cref="MinColumn"/>); each row is as high as its highest card.</summary>
public sealed class CardGrid : Panel
{
    public static readonly StyledProperty<double> MinColumnProperty = AvaloniaProperty.Register<CardGrid, double>(nameof(MinColumn), 380);

    private const double Gap = 12;

    static CardGrid() => AffectsMeasure<CardGrid>(MinColumnProperty);

    public double MinColumn { get => GetValue(MinColumnProperty); set => SetValue(MinColumnProperty, value); }

    private int Columns(double width) => Math.Clamp((int)((width + Gap) / (MinColumn + Gap)), 1, 2);

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? MinColumn : available.Width;
        return new Size(width, Rows(width, c => c.Measure(new Size(ColumnWidth(width), double.PositiveInfinity)), null));
    }

    protected override Size ArrangeOverride(Size final)
    {
        Rows(final.Width, null, (c, r) => c.Arrange(r));
        return final;
    }

    private double ColumnWidth(double width) => (width - Gap * (Columns(width) - 1)) / Columns(width);

    private double Rows(double width, Action<Control>? measure, Action<Control, Rect>? arrange)
    {
        var (columns, column, y) = (Columns(width), ColumnWidth(width), 0.0);
        for (var i = 0; i < Children.Count; i += columns)
        {
            var row = Children.Skip(i).Take(columns).ToList();
            foreach (var c in row) measure?.Invoke(c);
            var high = row.Max(c => c.DesiredSize.Height);
            for (var k = 0; k < row.Count; k++) arrange?.Invoke(row[k], new Rect(k * (column + Gap), y, column, high));
            y += high + Gap;
        }
        return Math.Max(0, y - Gap);
    }
}

/// <summary>Two children beside each other when there is room for it, else one under the other.</summary>
public sealed class SideBySide : Panel
{
    private const double Gap = 24, Under = 14;

    /// <summary>From this width on, beside each other.</summary>
    public double MinWide { get; set; } = 620;

    /// <summary>The first child's share of the width.</summary>
    public double Share { get; set; } = 0.44;

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? MinWide : available.Width;
        var (first, second) = Widths(width);
        Children[0].Measure(new Size(first, double.PositiveInfinity));
        Children[1].Measure(new Size(second, double.PositiveInfinity));
        var (a, b) = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
        return new Size(width, width >= MinWide ? Math.Max(a, b) : a + Under + b);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (first, second) = Widths(final.Width);
        if (final.Width >= MinWide)
        {
            Children[0].Arrange(new Rect(0, 0, first, final.Height));
            Children[1].Arrange(new Rect(first + Gap, 0, second, final.Height));
        }
        else
        {
            var top = Children[0].DesiredSize.Height;
            Children[0].Arrange(new Rect(0, 0, first, top));
            Children[1].Arrange(new Rect(0, top + Under, second, Math.Max(0, final.Height - top - Under)));
        }
        return final;
    }

    private (double First, double Second) Widths(double width)
    {
        if (width < MinWide) return (width, width);
        var first = (width - Gap) * Share;
        return (first, width - Gap - first);
    }
}
