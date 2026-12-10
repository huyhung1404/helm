using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Helm.Core.Deploy;

namespace Helm.Core.Ui;

public enum PatternLockState
{
    Idle,
    Drawing,
    /// <summary>The pattern was wrong (or refused): the stroke shows red until <see cref="PatternLock.Clear"/> or a new stroke.</summary>
    Wrong,
    /// <summary>The pattern was taken: the stroke shows green.</summary>
    Right,
    /// <summary>Checking (the key is being made): the stroke stays and pulses nothing; no input.</summary>
    Busy,
}

/// <summary>
/// The 3×3 grid where a pattern is drawn by joining dots, as on a phone's lock screen. Drawn by itself (one small
/// control), with a pointer, a finger or a pen. A straight stroke over a free dot takes it (<see cref="UnlockPattern.Normalize"/>).
/// It tells when a stroke starts and ends; whoever shows it decides if the pattern is right and sets <see cref="State"/>.
/// It has no automation peer on purpose: a pattern is drawn by a hand, never by UI Automation.
/// </summary>
public sealed class PatternLock : Control
{
    public static readonly StyledProperty<PatternLockState> StateProperty =
        AvaloniaProperty.Register<PatternLock, PatternLockState>(nameof(State));

    public static readonly StyledProperty<bool> HideTrailProperty =
        AvaloniaProperty.Register<PatternLock, bool>(nameof(HideTrail));

    private readonly List<int> _dots = [];
    private Point? _pointer;
    private IPointer? _captured;
    private DispatcherTimer? _flash;

    static PatternLock()
    {
        AffectsRender<PatternLock>(StateProperty, HideTrailProperty);
        FocusableProperty.OverrideDefaultValue<PatternLock>(false);
    }

    public PatternLock()
    {
        MinWidth = 180;
        MinHeight = 180;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public PatternLockState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>Only the dot just reached lights up; no lines (someone may be watching).</summary>
    public bool HideTrail
    {
        get => GetValue(HideTrailProperty);
        set => SetValue(HideTrailProperty, value);
    }

    /// <summary>The dots of the last stroke (0–8, row by row).</summary>
    public IReadOnlyList<int> Dots => _dots;

    /// <summary>A stroke began (the first dot was touched).</summary>
    public event EventHandler? Started;

    /// <summary>A stroke ended with its dots (any count: the owner checks them).</summary>
    public event EventHandler<IReadOnlyList<int>>? Completed;

    /// <summary>Back to an empty grid.</summary>
    public void Clear()
    {
        _flash?.Stop();
        _dots.Clear();
        _pointer = null;
        State = PatternLockState.Idle;
        InvalidateVisual();
    }

    /// <summary>Shows the stroke red, then clears it after <paramref name="hold"/>.</summary>
    public void ShowWrong(TimeSpan? hold = null)
    {
        State = PatternLockState.Wrong;
        _flash?.Stop();
        _flash = new DispatcherTimer { Interval = hold ?? TimeSpan.FromSeconds(1.1) };
        _flash.Tick += (_, _) =>
        {
            _flash?.Stop();
            if (State == PatternLockState.Wrong) Clear();
        };
        _flash.Start();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NoneAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = Math.Min(double.IsInfinity(availableSize.Width) ? 260 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 260 : availableSize.Height);
        side = Math.Clamp(side, MinWidth, 320);
        return new Size(side, side);
    }

    // ---- geometry ----

    private double Side => Math.Min(Bounds.Width, Bounds.Height);

    private Point Origin => new((Bounds.Width - Side) / 2, (Bounds.Height - Side) / 2);

    /// <summary>The centre of a dot (0–8).</summary>
    internal Point Centre(int dot)
    {
        var cell = Side / 3;
        return Origin + new Point(cell * (dot % 3 + 0.5), cell * (dot / 3 + 0.5));
    }

    /// <summary>The dot under a point (within 32 % of a cell from its centre), or null.</summary>
    internal int? DotAt(Point p)
    {
        var reach = Side / 3 * 0.32;
        for (var i = 0; i < 9; i++)
        {
            var d = Centre(i) - p;
            if (d.X * d.X + d.Y * d.Y <= reach * reach) return i;
        }
        return null;
    }

    // ---- input ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (State == PatternLockState.Busy || !IsEnabled) return;
        if (_captured is not null) return;
        _flash?.Stop();
        _dots.Clear();
        State = PatternLockState.Drawing;
        _captured = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        Started?.Invoke(this, EventArgs.Empty);
        Reach(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_captured != e.Pointer || State != PatternLockState.Drawing) return;
        Reach(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_captured != e.Pointer) return;
        Finish();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_captured == e.Pointer) Finish();
    }

    /// <summary>Feeds a point of the stroke (tests use it as a hand would).</summary>
    internal void Reach(Point p)
    {
        _pointer = p;
        if (DotAt(p) is { } dot && !_dots.Contains(dot))
        {
            if (_dots.Count > 0 && UnlockPattern.Between(_dots[^1], dot) is { } middle && !_dots.Contains(middle)) _dots.Add(middle);
            _dots.Add(dot);
        }
        InvalidateVisual();
    }

    internal void Finish()
    {
        _captured?.Capture(null);
        _captured = null;
        _pointer = null;
        if (State != PatternLockState.Drawing) return;
        if (_dots.Count == 0)
        {
            Clear();
            return;
        }
        State = PatternLockState.Idle;
        InvalidateVisual();
        Completed?.Invoke(this, _dots.ToArray());
    }

    /// <summary>Starts a stroke without a pointer (tests).</summary>
    internal void Begin()
    {
        _dots.Clear();
        State = PatternLockState.Drawing;
        Started?.Invoke(this, EventArgs.Empty);
    }

    // ---- drawing ----

    public override void Render(DrawingContext context)
    {
        var accent = Brush("HelmEyebrow", Colors.Teal);
        var line = State switch
        {
            PatternLockState.Wrong => Brush("HelmDanger", Colors.IndianRed),
            PatternLockState.Right => Brush("HelmSuccess", Colors.SeaGreen),
            _ => accent,
        };
        var idle = Brush("HelmSecondaryText", Colors.Gray);
        var cell = Side / 3;
        var dotRadius = Math.Max(4, cell * 0.06);
        var ringRadius = cell * 0.22;
        var showTrail = !HideTrail || State == PatternLockState.Wrong;

        // Hit areas: a transparent square keeps the whole grid hit-testable.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Origin, new Size(Side, Side)));

        if (showTrail && _dots.Count > 0)
        {
            var pen = new Pen(WithOpacity(line, 0.75), Math.Max(3, cell * 0.035), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(Centre(_dots[0]), false);
                foreach (var d in _dots.Skip(1)) g.LineTo(Centre(d));
                if (_pointer is { } p && State == PatternLockState.Drawing) g.LineTo(p);
                g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, geometry);
        }

        for (var i = 0; i < 9; i++)
        {
            var centre = Centre(i);
            var used = _dots.Contains(i);
            var lit = used && (showTrail || (_dots.Count > 0 && _dots[^1] == i && State == PatternLockState.Drawing));
            if (lit)
            {
                context.DrawEllipse(WithOpacity(line, 0.14), new Pen(WithOpacity(line, 0.55), 1.5), centre, ringRadius, ringRadius);
                context.DrawEllipse(line, null, centre, dotRadius * 1.5, dotRadius * 1.5);
            }
            else
            {
                context.DrawEllipse(WithOpacity(idle, 0.55), null, centre, dotRadius, dotRadius);
            }
        }
    }

    private IBrush Brush(string key, Color fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : new SolidColorBrush(fallback);

    private static IBrush WithOpacity(IBrush brush, double opacity) =>
        brush is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, opacity * solid.Opacity) : brush;
}
