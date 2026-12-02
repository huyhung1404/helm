using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Helm.Core.Ui;

namespace Helm.Modules.Wallet.Ui;

/// <summary>
/// The month's days as small columns with no axis (a card on the overview): the days so far in the accent, today
/// brighter, the days to come as faint stubs. The columns grow up one after another when shown.
/// </summary>
public sealed class SparkBars : Control
{
    public static readonly StyledProperty<BarChartModel> ModelProperty =
        AvaloniaProperty.Register<SparkBars, BarChartModel>(nameof(Model), BarChartModel.Empty);

    private const double Seconds = 0.5;
    private const double Stagger = 0.015;
    private double _t = double.MaxValue;
    private MotionClock.IMotionLoop? _growing;

    public SparkBars() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public BarChartModel Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Grow();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Grow();
    }

    private void Grow()
    {
        if (VisualRoot is null) return;
        _t = 0;
        var end = Seconds + Stagger * (Model?.Bars.Count ?? 0);
        _growing?.Dispose();
        _growing = MotionClock.Run(this, s =>
        {
            _t += s;
            InvalidateVisual();
            return _t < end;
        });
    }

    public override void Render(DrawingContext context)
    {
        var model = Model ?? BarChartModel.Empty;
        var n = model.Bars.Count;
        if (n == 0 || Bounds.Width < 20 || Bounds.Height < 10) return;
        var dark = WalletTheme.IsDark(this);
        var max = Math.Max(1, model.Bars.Max(b => b.Value));
        var gap = Bounds.Width / n * 0.28;
        var w = Bounds.Width / n - gap;
        var accent = WalletTheme.Accent(this);
        var soft = WalletTheme.AccentSoft(this);
        var stub = WalletTheme.Brush(WalletPalette.Track(dark));
        for (var i = 0; i < n; i++)
        {
            var bar = model.Bars[i];
            var x = i * (w + gap) + gap / 2;
            var k = Math.Clamp((_t - i * Stagger) / Seconds, 0, 1);
            var grown = 1 - Math.Pow(1 - k, 3);
            if (bar.IsEmpty || bar.Value <= 0)
            {
                context.DrawRectangle(stub, null, new Rect(x, Bounds.Height - 3, w, 3), 1.5, 1.5);
                continue;
            }
            var h = Math.Max(3, bar.Value / max * Bounds.Height) * grown;
            context.DrawRectangle(i == model.DefaultIndex ? accent : soft, null, new Rect(x, Bounds.Height - h, w, h), Math.Min(2, w / 2), Math.Min(2, w / 2));
        }
    }
}

/// <summary>
/// The overview's wall: a grid of equal cells (as many columns as fit <see cref="MinCellWidth"/>, at least two), where each
/// card takes <see cref="GetColumnSpan"/> × <see cref="GetRowSpan"/> cells (a goal stands upright, a bill is one cell, this
/// month's spending is a big square). Cards go in their order, each in the first free place that fits it, so a small card
/// fills a gap a big one left. A span wider than the wall is cut to the wall.
/// </summary>
public sealed class CardWall : Panel
{
    public static readonly StyledProperty<double> MinCellWidthProperty = AvaloniaProperty.Register<CardWall, double>(nameof(MinCellWidth), 170);
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<CardWall, double>(nameof(Spacing), 14);
    public static readonly AttachedProperty<int> ColumnSpanProperty = AvaloniaProperty.RegisterAttached<CardWall, Control, int>("ColumnSpan", 1);
    public static readonly AttachedProperty<int> RowSpanProperty = AvaloniaProperty.RegisterAttached<CardWall, Control, int>("RowSpan", 1);

    static CardWall()
    {
        AffectsMeasure<CardWall>(MinCellWidthProperty, SpacingProperty);
        AffectsParentMeasure<CardWall>(ColumnSpanProperty, RowSpanProperty);
    }

    public double MinCellWidth { get => GetValue(MinCellWidthProperty); set => SetValue(MinCellWidthProperty, value); }

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    public static int GetColumnSpan(Control c) => c.GetValue(ColumnSpanProperty);

    public static void SetColumnSpan(Control c, int value) => c.SetValue(ColumnSpanProperty, value);

    public static int GetRowSpan(Control c) => c.GetValue(RowSpanProperty);

    public static void SetRowSpan(Control c, int value) => c.SetValue(RowSpanProperty, value);

    /// <summary>The wall's columns and one cell's size, as last laid out (resizing a card snaps to them).</summary>
    public (int Columns, double Width, double Height) LastCell { get; private set; } = (2, 170, 110);

    private (int Columns, double Width, double Height) Cell(double width)
    {
        var columns = Math.Max(2, (int)Math.Floor((width + Spacing) / (MinCellWidth + Spacing)));
        var w = (width - Spacing * (columns - 1)) / columns;
        return (columns, w, Math.Round(Math.Clamp(w * 0.62, 104, 128)));
    }

    /// <summary>Where each visible card goes: its column, row and spans; and how many rows the wall has.</summary>
    private (List<(Control Child, int Col, int Row, int Cols, int Rows)> Places, int RowCount) Pack(int columns)
    {
        var taken = new List<bool[]>();
        bool Free(int col, int row, int cols, int rows)
        {
            for (var r = row; r < row + rows; r++)
            {
                while (taken.Count <= r) taken.Add(new bool[columns]);
                for (var c = col; c < col + cols; c++)
                    if (taken[r][c]) return false;
            }
            return true;
        }
        var places = new List<(Control, int, int, int, int)>();
        var height = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            var cols = Math.Clamp(GetColumnSpan(child), 1, columns);
            var rows = Math.Max(1, GetRowSpan(child));
            for (var row = 0; ; row++)
            {
                var found = -1;
                for (var col = 0; col + cols <= columns; col++)
                    if (Free(col, row, cols, rows))
                    {
                        found = col;
                        break;
                    }
                if (found < 0) continue;
                for (var r = row; r < row + rows; r++)
                    for (var c = found; c < found + cols; c++) taken[r][c] = true;
                places.Add((child, found, row, cols, rows));
                height = Math.Max(height, row + rows);
                break;
            }
        }
        return (places, height);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        var (columns, w, h) = Cell(width);
        var (places, rows) = Pack(columns);
        foreach (var (child, _, _, cols, span) in places)
            child.Measure(new Size(cols * w + (cols - 1) * Spacing, span * h + (span - 1) * Spacing));
        return new Size(width, rows == 0 ? 0 : rows * h + (rows - 1) * Spacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, w, h) = Cell(finalSize.Width);
        LastCell = (columns, w, h);
        // Every edge on a whole device pixel, never past the wall. Left to the layout's rounding (position and size
        // rounded apart, the size up), a card in the last column could end a pixel outside the wall at 125 % or 150 %,
        // where the page clips it: its right border and corners were cut off.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double Snap(double v) => Math.Floor(v * scale + 1e-6) / scale;
        var wallRight = Snap(finalSize.Width);
        // A hair under the snapped size, so rounding the size up lands on the same pixel, not the next one.
        var hair = 1e-4 / scale;
        foreach (var (child, col, row, cols, span) in Pack(columns).Places)
        {
            var x = col * (w + Spacing);
            var y = row * (h + Spacing);
            var left = Snap(x);
            var top = Snap(y);
            var right = Math.Min(Snap(x + cols * w + (cols - 1) * Spacing), wallRight);
            var bottom = Snap(y + span * h + (span - 1) * Spacing);
            child.Arrange(new Rect(left, top, Math.Max(0, right - left - hair), Math.Max(0, bottom - top - hair)));
        }
        return finalSize;
    }
}
