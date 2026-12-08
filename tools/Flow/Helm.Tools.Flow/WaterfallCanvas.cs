using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;

namespace Helm.Tools.Flow;

/// <summary>
/// The waterfall, drawn rather than built from controls: one row per node, lanes and their bends like
/// <c>git log --graph</c>. It sits in a <see cref="ScrollViewer"/> and draws only the rows in view, so a flow of
/// thousands of nodes opens and scrolls like a short one (no control per node, nothing laid out while scrolling).
/// Text layouts are kept per node until the width, theme or flow changes.
/// </summary>
public sealed class WaterfallCanvas : Control
{
    public static readonly StyledProperty<FlowLayout> LayoutProperty =
        AvaloniaProperty.Register<WaterfallCanvas, FlowLayout>(nameof(Layout), FlowLayout.Empty);

    public static readonly StyledProperty<IReadOnlySet<string>?> PathProperty =
        AvaloniaProperty.Register<WaterfallCanvas, IReadOnlySet<string>?>(nameof(Path));

    public static readonly StyledProperty<string?> FocusNodeProperty =
        AvaloniaProperty.Register<WaterfallCanvas, string?>(nameof(FocusNode));

    public static readonly StyledProperty<IReadOnlyList<FlowNode>> HitsProperty =
        AvaloniaProperty.Register<WaterfallCanvas, IReadOnlyList<FlowNode>>(nameof(Hits), []);

    public static readonly StyledProperty<DateTimeOffset?> NewSinceProperty =
        AvaloniaProperty.Register<WaterfallCanvas, DateTimeOffset?>(nameof(NewSince));

    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<WaterfallCanvas, bool>(nameof(Compact));

    private const double Top = 10;
    private const double Bottom = 40;
    private const double Gutter = 18;
    private const double NodeRadius = 6;

    private readonly Dictionary<string, (TextLayout Title, TextLayout Meta)> _text = new(StringComparer.Ordinal);
    private double _textWidth = -1;
    private ScrollViewer? _scroller;
    private int _hover = -1;
    private HashSet<string> _hitIds = new(StringComparer.Ordinal);
    private Brushes? _brushes;

    static WaterfallCanvas()
    {
        AffectsMeasure<WaterfallCanvas>(LayoutProperty, CompactProperty);
        AffectsRender<WaterfallCanvas>(LayoutProperty, PathProperty, FocusNodeProperty, HitsProperty, NewSinceProperty, CompactProperty);
        FocusableProperty.OverrideDefaultValue<WaterfallCanvas>(true);
    }

    public WaterfallCanvas() => ClipToBounds = true;

    public FlowLayout Layout
    {
        get => GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    /// <summary>The way to the chosen node: drawn full, the rest faded. Null: nothing faded.</summary>
    public IReadOnlySet<string>? Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public string? FocusNode
    {
        get => GetValue(FocusNodeProperty);
        set => SetValue(FocusNodeProperty, value);
    }

    /// <summary>Search matches: ringed.</summary>
    public IReadOnlyList<FlowNode> Hits
    {
        get => GetValue(HitsProperty);
        set => SetValue(HitsProperty, value);
    }

    /// <summary>Nodes written by others after this get a "new" mark.</summary>
    public DateTimeOffset? NewSince
    {
        get => GetValue(NewSinceProperty);
        set => SetValue(NewSinceProperty, value);
    }

    /// <summary>A phone: narrower lanes and rows.</summary>
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    public double RowHeight => Compact ? 58 : 62;

    private double LaneWidth => Compact ? 16 : 22;

    /// <summary>A node was tapped (or Enter pressed on the focused one).</summary>
    public event Action<FlowNode>? NodeInvoked;

    /// <summary>Where a node's row starts, from the top of this control.</summary>
    public double RowTop(int index) => Top + index * RowHeight;

    /// <summary>Scrolls the nearest ScrollViewer so the node sits a third of the way down.</summary>
    public void ScrollTo(string nodeId)
    {
        if (_scroller is null || !Layout.ById.TryGetValue(nodeId, out var row)) return;
        var y = RowTop(row.Index) - _scroller.Viewport.Height / 3;
        _scroller.Offset = new Vector(_scroller.Offset.X, Math.Clamp(y, 0, Math.Max(0, _scroller.Extent.Height - _scroller.Viewport.Height)));
    }

    // ---- life ----------------------------------------------------------------------------------------------------

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        if (_scroller is not null) _scroller.ScrollChanged += OnScrolled;
        ActualThemeVariantChanged += OnThemeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_scroller is not null) _scroller.ScrollChanged -= OnScrolled;
        _scroller = null;
        ActualThemeVariantChanged -= OnThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => InvalidateVisual();

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        _brushes = null;
        ForgetText();
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LayoutProperty || change.Property == NewSinceProperty || change.Property == CompactProperty) ForgetText();
        if (change.Property == HitsProperty) _hitIds = Hits.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
    }

    private void ForgetText()
    {
        foreach (var (title, meta) in _text.Values)
        {
            title.Dispose();
            meta.Dispose();
        }
        _text.Clear();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width;
        return new Size(width, Top + Layout.Rows.Count * RowHeight + Bottom);
    }

    // ---- input ---------------------------------------------------------------------------------------------------

    private int RowAt(Point p)
    {
        var i = (int)Math.Floor((p.Y - Top) / RowHeight);
        return i >= 0 && i < Layout.Rows.Count ? i : -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var row = RowAt(e.GetPosition(this));
        if (row == _hover) return;
        _hover = row;
        Cursor = row >= 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        var row = RowAt(e.GetPosition(this));
        if (row < 0) return;
        Focus();
        NodeInvoked?.Invoke(Layout.Rows[row].Node);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Layout.Rows.Count == 0) return;
        var current = FocusNode is { } id && Layout.ById.TryGetValue(id, out var r) ? r.Index : -1;
        var next = e.Key switch
        {
            Key.Down => Math.Min(current + 1, Layout.Rows.Count - 1),
            Key.Up => Math.Max(current - 1, 0),
            Key.Home => 0,
            Key.End => Layout.Rows.Count - 1,
            _ => int.MinValue,
        };
        if (next != int.MinValue)
        {
            FocusNode = Layout.Rows[next].Node.Id;
            ScrollIntoView(next);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space && current >= 0)
        {
            NodeInvoked?.Invoke(Layout.Rows[current].Node);
            e.Handled = true;
        }
    }

    private void ScrollIntoView(int index)
    {
        if (_scroller is null) return;
        var top = RowTop(index);
        var offset = _scroller.Offset.Y;
        if (top < offset) _scroller.Offset = new Vector(_scroller.Offset.X, top - 8);
        else if (top + RowHeight > offset + _scroller.Viewport.Height) _scroller.Offset = new Vector(_scroller.Offset.X, top + RowHeight - _scroller.Viewport.Height + 8);
    }

    // ---- drawing -------------------------------------------------------------------------------------------------

    private sealed record Brushes(IBrush Text, IBrush Muted, IBrush Accent, IBrush Success, IBrush Danger, IBrush Caution, IBrush Hover, IBrush Stroke,
        IBrush StrokeStrong, IBrush Card, Pen Lane, Pen LaneMain, Pen LaneFaded, Pen Reopen, Pen Ring, Pen Hit);

    private Brushes Paint()
    {
        if (_brushes is not null) return _brushes;
        IBrush Get(string key, IBrush fallback) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;
        var text = Get("TextFillColorPrimaryBrush", Avalonia.Media.Brushes.White);
        var muted = Get("HelmSecondaryText", Avalonia.Media.Brushes.Gray);
        var accent = Get("HelmEyebrow", Avalonia.Media.Brushes.Teal);
        var stroke = Get("HelmGlassStroke", Avalonia.Media.Brushes.Gray);
        var strong = Get("HelmGlassStrokeStrong", accent);
        var danger = Get("HelmDanger", Avalonia.Media.Brushes.IndianRed);
        return _brushes = new Brushes(
            text, muted, accent, Get("HelmSuccess", Avalonia.Media.Brushes.Green), danger, Get("HelmCaution", Avalonia.Media.Brushes.Orange),
            Get("HelmGlassHover", Avalonia.Media.Brushes.Transparent), stroke, strong, Get("HelmSheetBackground", Avalonia.Media.Brushes.Black),
            new Pen(muted, 2) { LineCap = PenLineCap.Round },
            new Pen(accent, 2.5) { LineCap = PenLineCap.Round },
            new Pen(muted, 1.5, new DashStyle([2, 3], 0)) { LineCap = PenLineCap.Round },
            new Pen(accent, 1.5, new DashStyle([3, 4], 0)) { LineCap = PenLineCap.Round },
            new Pen(text, 1.5),
            new Pen(strong, 1.5));
    }

    private double LaneX(int lane) => Gutter + lane * LaneWidth;

    private double TextLeft => LaneX(Math.Max(Layout.LaneCount, 1) - 1) + LaneWidth + 8;

    private double CenterY(int row) => RowTop(row) + 22;

    public override void Render(DrawingContext context)
    {
        var rows = Layout.Rows;
        if (rows.Count == 0) return;
        var paint = Paint();

        // Only what is in view (plus a row each side): the scroller tells where.
        double viewTop = 0, viewBottom = Bounds.Height;
        if (_scroller is not null && this.TranslatePoint(default, _scroller) is { } at)
        {
            viewTop = -at.Y;
            viewBottom = viewTop + _scroller.Viewport.Height;
        }
        var first = Math.Max(0, (int)Math.Floor((viewTop - Top) / RowHeight) - 1);
        var last = Math.Min(rows.Count - 1, (int)Math.Ceiling((viewBottom - Top) / RowHeight) + 1);

        var width = Math.Max(80, Bounds.Width - TextLeft - 12);
        if (Math.Abs(width - _textWidth) > 0.5)
        {
            ForgetText();
            _textWidth = width;
        }

        var path = Path;
        // Row backgrounds: the hovered one and the chosen one.
        for (var i = first; i <= last; i++)
        {
            var node = rows[i].Node;
            if (i == _hover || node.Id == FocusNode)
            {
                var r = new Rect(TextLeft - 10, RowTop(i) + 2, Bounds.Width - TextLeft + 4, RowHeight - 4);
                context.DrawRectangle(paint.Hover, node.Id == FocusNode ? paint.Ring : null, new RoundedRect(r, 10));
            }
        }

        // Edges first, nodes over them. An edge is drawn when any part of it is in view.
        foreach (var edge in Layout.Edges)
        {
            if (edge.ToRow < first || edge.FromRow > last) continue;
            var faded = edge.IsFaded || path is not null && !(path.Contains(rows[edge.FromRow].Node.Id) && path.Contains(rows[edge.ToRow].Node.Id));
            var pen = edge.Kind == FlowEdgeKind.Reopen ? paint.Reopen
                : edge.IsFaded ? paint.LaneFaded
                : rows[edge.ToRow].Lane == 0 && rows[edge.FromRow].Lane == 0 ? paint.LaneMain : paint.Lane;
            using (context.PushOpacity(faded && edge.Kind != FlowEdgeKind.Reopen ? 0.3 : 1))
                DrawEdge(context, edge, pen);
        }
        // A live branch's tail: a short dashed run, it flows on.
        for (var i = first; i <= last; i++)
        {
            var row = rows[i];
            if (!row.IsLiveTail) continue;
            var x = LaneX(row.Lane);
            context.DrawLine(paint.LaneFaded, new Point(x, CenterY(i) + NodeRadius + 3), new Point(x, CenterY(i) + RowHeight * 0.55));
        }

        for (var i = first; i <= last; i++)
        {
            var row = rows[i];
            var dim = row.IsFaded || path is not null && !path.Contains(row.Node.Id);
            using (context.PushOpacity(dim ? 0.38 : 1))
            {
                DrawNode(context, row, paint);
                DrawText(context, row, paint);
            }
        }
    }

    private void DrawEdge(DrawingContext context, FlowEdge edge, IPen pen)
    {
        var x1 = LaneX(edge.FromLane);
        var y1 = CenterY(edge.FromRow);
        var x2 = LaneX(edge.ToLane);
        var y2 = CenterY(edge.ToRow);
        var bend = RowHeight * 0.6;
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(x1, y1), false);
            switch (edge.Kind)
            {
                case FlowEdgeKind.Straight:
                    g.LineTo(new Point(x2, y2));
                    break;
                case FlowEdgeKind.Fork:
                    // Out right under the parent, then down its own lane.
                    var forkEnd = Math.Min(y2, y1 + bend);
                    g.CubicBezierTo(new Point(x1, y1 + bend * 0.6), new Point(x2, forkEnd - bend * 0.6), new Point(x2, forkEnd));
                    if (y2 > forkEnd) g.LineTo(new Point(x2, y2));
                    break;
                case FlowEdgeKind.Merge:
                    // Down its own lane, then in just above the node it joins.
                    var mergeStart = Math.Max(y1, y2 - bend);
                    if (mergeStart > y1) g.LineTo(new Point(x1, mergeStart));
                    g.CubicBezierTo(new Point(x1, mergeStart + bend * 0.6), new Point(x2, y2 - bend * 0.6), new Point(x2, y2));
                    break;
                default:
                    var mid = (y1 + y2) / 2;
                    g.CubicBezierTo(new Point(x1, mid), new Point(x2, mid), new Point(x2, y2));
                    break;
            }
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private void DrawNode(DrawingContext context, FlowRow row, Brushes paint)
    {
        var n = row.Node;
        var c = new Point(LaneX(row.Lane), CenterY(row.Index));
        var main = row.Lane == 0 && !row.IsFaded;
        var fill = main ? paint.Accent : paint.Muted;
        if (_hitIds.Contains(n.Id)) context.DrawEllipse(null, paint.Hit, c, NodeRadius + 5, NodeRadius + 5);
        switch (n.Kind)
        {
            case FlowKind.Start:
                context.DrawEllipse(paint.Card, new Pen(paint.Accent, 2.5), c, NodeRadius + 2, NodeRadius + 2);
                context.DrawEllipse(paint.Accent, null, c, NodeRadius - 2, NodeRadius - 2);
                break;
            case FlowKind.End:
                context.DrawRectangle(paint.Accent, null, new RoundedRect(new Rect(c.X - 6, c.Y - 6, 12, 12), 3));
                break;
            case FlowKind.Decision:
                var d = new StreamGeometry();
                using (var g = d.Open())
                {
                    const double r = NodeRadius + 2;
                    g.BeginFigure(new Point(c.X, c.Y - r), true);
                    g.LineTo(new Point(c.X + r, c.Y));
                    g.LineTo(new Point(c.X, c.Y + r));
                    g.LineTo(new Point(c.X - r, c.Y));
                    g.EndFigure(true);
                }
                context.DrawGeometry(paint.Accent, new Pen(paint.Card, 2), d);
                break;
            case FlowKind.Question:
            case FlowKind.LeftOff:
                var open = n.IsOpen;
                var pen = n.Kind == FlowKind.LeftOff
                    ? new Pen(paint.Caution, 2, new DashStyle([2, 2], 0))
                    : new Pen(paint.Caution, 2);
                context.DrawEllipse(open ? paint.Card : paint.Caution, pen, c, NodeRadius, NodeRadius);
                break;
            case FlowKind.Idea:
                context.DrawEllipse(paint.Card, new Pen(fill, 2), c, NodeRadius - 0.5, NodeRadius - 0.5);
                break;
            case FlowKind.Talk:
                context.DrawEllipse(fill, new Pen(paint.Card, 2), c, NodeRadius - 1.5, NodeRadius - 1.5);
                break;
            default:
                context.DrawEllipse(fill, new Pen(paint.Card, 2), c, NodeRadius, NodeRadius);
                break;
        }
        if (row.IsDropEnd)
        {
            // A cross under a dropped branch's end.
            var y = c.Y + 14;
            var p = new Pen(paint.Danger, 1.6) { LineCap = PenLineCap.Round };
            context.DrawLine(p, new Point(c.X - 4, y - 4), new Point(c.X + 4, y + 4));
            context.DrawLine(p, new Point(c.X + 4, y - 4), new Point(c.X - 4, y + 4));
        }
    }

    private void DrawText(DrawingContext context, FlowRow row, Brushes paint)
    {
        var n = row.Node;
        if (!_text.TryGetValue(n.Id, out var text))
        {
            text = (Title(row, paint), Meta(row, paint));
            _text[n.Id] = text;
        }
        var top = RowTop(row.Index) + 10;
        text.Title.Draw(context, new Point(TextLeft, top));
        text.Meta.Draw(context, new Point(TextLeft, top + text.Title.Height + 2));
    }

    private static readonly Typeface Regular = new(FontFamily.Default);
    private static readonly Typeface SemiBold = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private TextLayout Title(FlowRow row, Brushes paint)
    {
        var n = row.Node;
        var strong = n.Kind is FlowKind.Start or FlowKind.Decision or FlowKind.End;
        return new TextLayout(n.Title, strong ? SemiBold : Regular, Compact ? 14 : 15, paint.Text,
            maxWidth: _textWidth, maxLines: 1, textTrimming: TextTrimming.CharacterEllipsis);
    }

    private TextLayout Meta(FlowRow row, Brushes paint)
    {
        var n = row.Node;
        var parts = new List<string> { FlowKind.Label(n.Kind) };
        if (row.IsBranchStart) parts.Add($"↳ {row.Branch.Name}");
        else if (!row.Branch.IsMain) parts.Add(row.Branch.Name);
        parts.Add(FlowText.When(n.At));
        if (n.By != FlowAuthor.Me) parts.Add(FlowText.Author(n.By));
        if (n.IsOpen) parts.Add(n.Kind == FlowKind.Question ? "waiting for an answer" : "not picked up yet");
        if (NewSince is { } since && n.At > since && n.By != FlowAuthor.Me) parts.Insert(0, "NEW");
        var line = string.Join(" · ", parts);
        IBrush brush = paint.Muted;
        if (row.IsDropEnd)
        {
            line = $"Dropped: {row.Branch.Reason}";
            brush = paint.Danger;
        }
        else if (row.IsBranchStart && row.Branch.Reopens is not null)
        {
            line = $"Reopened · {row.Branch.ReopenReason}";
            brush = paint.Accent;
        }
        return new TextLayout(line, Regular, 12, brush, maxWidth: _textWidth, maxLines: 1, textTrimming: TextTrimming.CharacterEllipsis);
    }
}
