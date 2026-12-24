using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Helm.Core.Ui;

namespace Helm.Tools.Deploy;

public enum VoyageState
{
    /// <summary>At the dock: picked for the next batch, queued, or waiting for another item.</summary>
    Docked,
    Sailing,
    Slow,
    Live,
    Failed,
}

/// <summary>One ship of the scene.</summary>
/// <param name="Way">0 at the dock, 1 at the Live island; a quarter per step, as on <see cref="StageTrack"/>.</param>
public sealed record VoyageItem(string Key, string Name, string Version, Color Color, double Way, VoyageState State);

/// <summary>What a release is in the scene: its colour, how far it has sailed and how its ship looks. Only sums:
/// a batch runs without any screen (its tests, an agent).</summary>
public static class Voyage
{
    private static readonly string[] Colours = ["#22D3EE", "#A78BFA", "#F59E0B", "#F97316", "#34D399", "#F472B6", "#A3E635"];

    /// <summary>A tool's colour: the same everywhere, for a promotion ("keyboard:stable") too.</summary>
    public static string ColourOf(string key) => key.Split(':')[0] switch
    {
        "helm" => "#4DA3FF",
        "flow" => "#22D3EE",
        "review" => "#A78BFA",
        "keyboard" => "#F59E0B",
        "deploy" => "#F97316",
        "spaces" => "#34D399",
        "claude-env" => "#F472B6",
        "novel" => "#A3E635",
        var id => Colours[(int)(id.Aggregate(2166136261u, (h, c) => unchecked((h ^ c) * 16777619u)) % (uint)Colours.Length)],
    };

    /// <summary>Building fills the way from Build to Publish by the steps done; the other stages stand at their step.</summary>
    public static double PositionOf(ItemProgress item) => item.Stage switch
    {
        ItemStage.Waiting or ItemStage.Queued => 0,
        ItemStage.NeedsLook or ItemStage.Publishing => 2,
        ItemStage.Checking => 3,
        ItemStage.Done => 4,
        _ => 1 + Math.Min(0.95, item.Fraction),
    };

    public static VoyageItem Of(ItemProgress item)
    {
        // "Env Switch 0.1.0", "Helm v0.112.0", "Keyboard 0.1.4 → stable": the name, then the version.
        var words = item.Title.Split(' ');
        var at = Array.FindIndex(words, w => w.TrimStart('v') is [>= '0' and <= '9', ..] n && n.Contains('.'));
        var (name, version) = at > 0 ? (string.Join(' ', words[..at]), string.Join(' ', words[at..])) : (item.Title, "");
        return new(item.Key, name, version, Color.Parse(ColourOf(item.Key)), PositionOf(item) / 4, item.Stage switch
        {
            ItemStage.Done => VoyageState.Live,
            ItemStage.Failed or ItemStage.Cancelled or ItemStage.NeedsLook => VoyageState.Failed,
            ItemStage.Waiting or ItemStage.Queued => VoyageState.Docked,
            _ => item.Stalled ? VoyageState.Slow : VoyageState.Sailing,
        });
    }

    public static VoyageItem Of(Candidate c) => new(c.Key, c.Title, c.To, Color.Parse(ColourOf(c.Key)), 0, VoyageState.Docked);
}

/// <summary>
/// The port: a cargo ship per release, at the dock, sailing past the Build, Publish and Verify buoys, and moored at the
/// lighthouse island once it is live. A picture of what the rows say (they carry the words). Always dusk, in both
/// themes. It moves for a while after it shows or changes, then rests.
/// </summary>
public sealed class PortScene : Control
{
    public static readonly StyledProperty<IReadOnlyList<VoyageItem>?> ItemsProperty = AvaloniaProperty.Register<PortScene, IReadOnlyList<VoyageItem>?>(nameof(Items));
    public static readonly StyledProperty<Thickness> InsetProperty = AvaloniaProperty.Register<PortScene, Thickness>(nameof(Inset));
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<PortScene, bool>(nameof(Compact));

    private const double MovesFor = 25;

    private static readonly string[] Gates = ["Build", "Phát hành", "Kiểm tra"];
    private static readonly Color Night = Color.Parse("#0B1F38");

    private static readonly IBrush Sky = Down(("#0B1F38", 0), ("#14506B", 0.5), ("#3E8F8D", 0.74), ("#F3B36B", 0.94), ("#FFD9A0", 1));
    private static readonly IBrush Sea = Down(("#2F9C9A", 0), ("#127080", 0.16), ("#0B4A60", 0.6), ("#07304A", 1));
    private static readonly IBrush Sun = Down(("#FFF3C9", 0), ("#FFB55E", 1));
    private static readonly IBrush Scrim = new ImmutableLinearGradientBrush(
        [new ImmutableGradientStop(0, Color.FromArgb(235, Night.R, Night.G, Night.B)), new ImmutableGradientStop(0.62, Color.FromArgb(205, Night.R, Night.G, Night.B)), new ImmutableGradientStop(1, Color.FromArgb(0, Night.R, Night.G, Night.B))],
        startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(1, 0, RelativeUnit.Relative));

    private static readonly IBrush BeamLeft = Beam(1, 0), BeamRight = Beam(0, 1);

    private static readonly Geometry Hull = Geometry.Parse("M-36,-9 L38,-9 C36,-3 32,3 27,7 L-30,7 C-34,3 -36,-3 -36,-9 Z");
    private static readonly Geometry Gull = Geometry.Parse("M-7,-2 Q-3,-5 0,0 Q3,-5 7,-2");
    private static readonly Geometry Tick = Geometry.Parse("M-3.4,0.2 L-1,2.7 L3.6,-2.5");
    private static readonly string[] Boxes = ["#F7F3E8", "#FFC857", "#E4572E", "#2A9D8F"];

    private readonly Dictionary<string, double> _ways = [];
    private double _time, _left;
    private MotionClock.IMotionLoop? _loop;

    static PortScene() => AffectsRender<PortScene>(ItemsProperty, InsetProperty, CompactProperty);

    public PortScene()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public IReadOnlyList<VoyageItem>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    /// <summary>Room kept free of ships, for the words over the scene.</summary>
    public Thickness Inset { get => GetValue(InsetProperty); set => SetValue(InsetProperty, value); }

    /// <summary>No names (the floating bar).</summary>
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    /// <summary>Where a ship is drawn now, 0 to 1 (for tests).</summary>
    public double? ShownWay(string key) => _ways.TryGetValue(key, out var a) ? a : null;

    private static IBrush Beam(double from, double to) => new ImmutableLinearGradientBrush(
        [new ImmutableGradientStop(0, Color.Parse("#80FFF1B8")), new ImmutableGradientStop(1, Color.Parse("#00FFF1B8"))],
        startPoint: new RelativePoint(from, 0, RelativeUnit.Relative), endPoint: new RelativePoint(to, 0, RelativeUnit.Relative));

    private static IBrush Down(params (string Color, double At)[] stops) => new ImmutableLinearGradientBrush(
        stops.Select(s => new ImmutableGradientStop(s.At, Color.Parse(s.Color))).ToList(),
        startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(0, 1, RelativeUnit.Relative));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ItemsProperty) return;
        // A poll that changed nothing does not wake the scene.
        if (change.OldValue is IReadOnlyList<VoyageItem> old && Items is { } now && old.SequenceEqual(now)) return;
        Wake();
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
        _loop = MotionClock.Run(this, Step);
    }

    private bool Step(double dt)
    {
        _left -= dt;
        _time += dt;
        foreach (var item in Items ?? [])
        {
            var at = _ways.GetValueOrDefault(item.Key);
            at += (item.Way - at) * Math.Min(1, dt * 2.2);
            _ways[item.Key] = Math.Abs(item.Way - at) < 0.001 ? item.Way : at;
        }
        InvalidateVisual();
        return _left > 0;
    }

    public override void Render(DrawingContext g)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        var items = Items ?? [];
        var horizon = Inset.Top + (Compact ? h * 0.36 : 112);
        var (left, right) = (Inset.Left, w);
        var k = Compact ? 0.55 : 1;   // how big the port is drawn

        g.FillRectangle(Sky, new Rect(0, 0, w, horizon + 1));
        var sun = new Point(left + (right - left) * 0.46, horizon);
        using (g.PushClip(new Rect(0, 0, w, horizon)))
        {
            g.DrawEllipse(new SolidColorBrush(Color.Parse("#FFD9A0"), 0.16), null, sun, 62 * k, 62 * k);
            g.DrawEllipse(new SolidColorBrush(Color.Parse("#FFD9A0"), 0.2), null, sun, 45 * k, 45 * k);
            g.DrawEllipse(Sun, null, sun, 30 * k, 30 * k);
            for (var i = 0; i < 4; i++)
            {
                var x = left + ((0.13 + i * 0.27) * (right - left) + _time * (3 + i)) % Math.Max(1, right - left + 90) - 45;
                Cloud(g, new Point(x, horizon - (74 - i % 3 * 17) * k), (0.75 + i % 2 * 0.35) * k);
            }
        }
        g.FillRectangle(Sea, new Rect(0, horizon, w, h - horizon));
        // The sun on the water, then rows of small waves, longer the nearer they are.
        for (var i = 0; i < 7; i++)
        {
            var y = horizon + (5 + i * 7) * k;
            var half = (30 - i * 3 + 5 * Math.Sin(_time * 1.7 + i * 1.3)) * k;
            g.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#FFD08A"), 0.5 - i * 0.06), 2.2 * k, lineCap: PenLineCap.Round), new Point(sun.X - half, y), new Point(sun.X + half, y));
        }
        for (var row = 0; row < 9; row++)
        {
            var t = (row + 0.6) / 9;
            var y = horizon + (h - horizon) * t;
            var length = (8 + 20 * t) * k;
            var gap = length * 4.6;
            var pen = new Pen(new SolidColorBrush(Colors.White, 0.07 + 0.09 * t), 1.4, lineCap: PenLineCap.Round);
            for (var x = -gap + (_time * (5 + 9 * t) + row * 47) % gap; x < w; x += gap)
                g.DrawLine(pen, new Point(x, y + 1.5 * Math.Sin(_time * 1.8 + x * 0.05)), new Point(x + length, y + 1.5 * Math.Sin(_time * 1.8 + x * 0.05)));
        }

        // The way from the dock to the island; the gates stand on it at a quarter each.
        var tight = right - left < 420;
        var dock = left + (Compact ? 34 : tight ? 44 : 62);
        var island = right - (Compact ? 58 : tight ? 44 : 118);
        double X(double way) => dock + (island - dock) * way;
        var top = horizon + (Compact ? 17 : 44);
        var bottom = h - (Compact ? 12 : 26);
        var gap2 = items.Count > 1 ? Math.Min((bottom - top) / (items.Count - 1), Compact ? 26 : 62) : 0;
        var start = items.Count > 1 ? top + ((bottom - top) - gap2 * (items.Count - 1)) / 2 : (top + bottom) / 2 + 6 * k;

        Island(g, new Point(right - (Compact ? 22 : 46), horizon + 10 * k), k);
        for (var i = 0; i < Gates.Length; i++)
        {
            var x = X((i + 1) / 4.0);
            g.DrawLine(new Pen(new SolidColorBrush(Colors.White, 0.32), 1.2, new DashStyle([3, 5], 0)), new Point(x, horizon + 8 * k), new Point(x, h));
            Buoy(g, new Point(x, horizon + 8 * k + 1.2 * Math.Sin(_time * 2 + i)), k);
            // Too narrow for the names: the rows under the scene carry them.
            if (!Compact && !tight) Label(g, Gates[i], new Point(x, horizon - 34));
        }
        if (!Compact) Label(g, "Đã ra", new Point(right - 46, horizon - 86));
        Dock(g, left, horizon, h, k);
        for (var i = 0; i < 3; i++)
            g.DrawGeometry(null, new Pen(new SolidColorBrush(Colors.White, 0.7), 1.3, lineCap: PenLineCap.Round),
                Placed(Gull, sun.X + (70 + i * 26 + 8 * Math.Sin(_time * 0.5 + i)) * k, horizon - (62 + i % 2 * 12 + 3 * Math.Sin(_time + i * 2)) * k, (0.7 + 0.12 * Math.Sin(_time * 5 + i)) * k));

        var size = Compact ? 0.5 : Math.Clamp((items.Count > 1 ? gap2 : 60) / 42, 0.62, 1.05) * Math.Clamp((island - dock) / 330, 0.7, 1);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var bob = 1.6 * Math.Sin(_time * 1.7 + i * 1.9) * size;
            var at = new Point(X(_ways.GetValueOrDefault(item.Key)), start + gap2 * i + bob);
            Ship(g, at, size, item, i);
            if (!Compact) NamePlate(g, at, size, item, left, right);
        }

        // The words' side is night: they stay readable over the horizon.
        if (left > 100) g.FillRectangle(Scrim, new Rect(0, 0, left + 30, h));
    }

    private void NamePlate(DrawingContext g, Point at, double size, VoyageItem item, double left, double right)
    {
        var name = Text(item.Name, 13, FontWeight.SemiBold, Brushes.White, 150);
        var version = Text(item.Version, 12, FontWeight.Normal, new SolidColorBrush(Colors.White, 0.85), 110);
        // One line beside the ship, on the side with room, on a dark plate: readable over waves and buoys.
        var after = at.X < (left + right) / 2;
        var room = after ? right - at.X - 46 * size : at.X - 46 * size - left;
        var both = name.Width + 7 + version.Width + 16 <= room;
        var wide = both ? name.Width + 7 + version.Width : name.Width;
        var x = after ? at.X + 46 * size : at.X - 46 * size - wide - 16;
        var plate = new Rect(x, at.Y - 13 * size - 6, wide + 16, 22);
        g.DrawRectangle(new SolidColorBrush(Night, 0.72), null, plate, 11, 11);
        g.DrawText(name, new Point(x + 8, plate.Center.Y - name.Height / 2));
        if (both) g.DrawText(version, new Point(x + 15 + name.Width, plate.Center.Y - version.Height / 2));
    }

    private void Ship(DrawingContext g, Point at, double size, VoyageItem item, int index)
    {
        var sailing = item.State is VoyageState.Sailing or VoyageState.Slow;
        var failed = item.State == VoyageState.Failed;
        if (sailing)
        {
            for (var i = 0; i < 4; i++)
            {
                // The wake.
                var t = (_time * (item.State == VoyageState.Slow ? 0.25 : 0.7) + i / 4.0) % 1;
                g.DrawLine(new Pen(new SolidColorBrush(Colors.White, 0.55 * (1 - t)), 2 * size, lineCap: PenLineCap.Round),
                    at + new Point((-38 - 34 * t) * size, (6 - i % 2 * 4) * size), at + new Point((-31 - 28 * t) * size, (6 - i % 2 * 4) * size));
            }
        }
        if (sailing || failed)
        {
            for (var i = 0; i < 4; i++)
            {
                var t = (_time * 0.4 + i / 4.0) % 1;
                g.DrawEllipse(new SolidColorBrush(failed ? Color.Parse("#30343F") : Colors.White, 0.5 * (1 - t)), null,
                    at + new Point((-26 - 20 * t) * size, (-33 - 18 * t) * size), (2.5 + 5 * t) * size, (2.5 + 4 * t) * size);
            }
        }
        var tilt = failed ? 0.09 : 0.018 * Math.Sin(_time * 1.4 + index);
        using (g.PushTransform(Matrix.CreateRotation(tilt) * Matrix.CreateScale(size, size) * Matrix.CreateTranslation(at.X, at.Y)))
        {
            var paint = new SolidColorBrush(item.Color);
            var ink = new SolidColorBrush(Color.Parse("#12304A"));
            // Containers: two rows, the item's colour among them.
            for (var c = 0; c < 5; c++)
                for (var r = 0; r < (c == 4 ? 1 : 2); r++)
                    g.DrawRectangle((c + r * 2 + index) % 3 == 0 ? paint : new SolidColorBrush(Color.Parse(Boxes[(c * 3 + r + index) % Boxes.Length])),
                        new Pen(ink, 0.8), new Rect(-15 + c * 9.4, -17 - r * 8, 9, 7.6));
            // The bridge and the funnel.
            g.DrawRectangle(paint, new Pen(ink, 0.8), new Rect(-29, -33, 6, 8));
            g.DrawRectangle(Brushes.White, new Pen(ink, 0.8), new Rect(-32, -26, 14, 17), 1.5, 1.5);
            for (var i = 0; i < 3; i++) g.FillRectangle(new SolidColorBrush(Color.Parse("#FFD166")), new Rect(-30 + i * 3.8, -23, 2.6, 3));
            g.DrawGeometry(paint, new Pen(ink, 0.9), Hull);
            using (g.PushGeometryClip(Hull)) g.FillRectangle(new SolidColorBrush(Color.Parse("#0B2438"), 0.55), new Rect(-40, 1.5, 84, 8));
            g.DrawLine(new Pen(new SolidColorBrush(Colors.White, 0.85), 1.4), new Point(-33, -5.6), new Point(35, -5.6));
            // The bow wave.
            if (sailing) g.DrawLine(new Pen(new SolidColorBrush(Colors.White, 0.8), 2, lineCap: PenLineCap.Round), new Point(29, 7), new Point(39, 4.5));
        }
        Badge(g, at + new Point(37 * size, -23 * size), Math.Max(0.72, size), item.State);
    }

    /// <summary>Not colour alone: a tick once live, "!" when it is slow or stopped.</summary>
    private static void Badge(DrawingContext g, Point at, double scale, VoyageState state)
    {
        if (state is VoyageState.Docked or VoyageState.Sailing) return;
        var fill = Color.Parse(state switch { VoyageState.Live => "#4ADE80", VoyageState.Slow => "#FFC94D", _ => "#FF7B88" });
        var ink = new Pen(new SolidColorBrush(Night), 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using var _ = g.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y));
        g.DrawEllipse(new SolidColorBrush(fill), new Pen(ink.Brush, 1.5), new Point(), 7.6, 7.6);
        if (state == VoyageState.Live)
        {
            g.DrawGeometry(null, ink, Tick);
            return;
        }
        g.DrawLine(ink, new Point(0, -3.6), new Point(0, 0.6));
        g.DrawEllipse(ink.Brush, null, new Point(0, 3.4), 1.1, 1.1);
    }

    private static void Cloud(DrawingContext g, Point at, double size)
    {
        var brush = new SolidColorBrush(Color.Parse("#FFE3C2"), 0.2);
        g.DrawRectangle(brush, null, new Rect(at.X - 34 * size, at.Y, 68 * size, 9 * size), 4.5 * size, 4.5 * size);
        g.DrawRectangle(brush, null, new Rect(at.X - 16 * size, at.Y - 7 * size, 34 * size, 9 * size), 4.5 * size, 4.5 * size);
    }

    private static void Buoy(DrawingContext g, Point at, double k)
    {
        g.DrawLine(new Pen(Brushes.White, 1.4 * k), at + new Point(0, -8 * k), at + new Point(0, -17 * k));
        g.DrawEllipse(new SolidColorBrush(Color.Parse("#FFE08A")), null, at + new Point(0, -18 * k), 2.4 * k, 2.4 * k);
        g.DrawRectangle(new SolidColorBrush(Color.Parse("#E4572E")), null, new Rect(at.X - 5 * k, at.Y - 9 * k, 10 * k, 10 * k), 3 * k, 3 * k);
        g.FillRectangle(Brushes.White, new Rect(at.X - 5 * k, at.Y - 5.5 * k, 10 * k, 2.6 * k));
    }

    /// <summary>The Live island: a striped lighthouse whose light sweeps over the sea.</summary>
    private void Island(DrawingContext g, Point at, double k)
    {
        var lamp = at + new Point(0, -57 * k);
        for (var side = -1; side <= 1; side += 2)
        {
            var angle = 0.13 * Math.Sin(_time * 0.8);
            var beam = new StreamGeometry();
            using (var c = beam.Open())
            {
                c.BeginFigure(lamp, true);
                c.LineTo(lamp + new Point(side * 150 * k, (angle * side * 150 - 13) * k));
                c.LineTo(lamp + new Point(side * 150 * k, (angle * side * 150 + 13) * k));
                c.EndFigure(true);
            }
            g.DrawGeometry(side < 0 ? BeamLeft : BeamRight, null, beam);
        }
        g.DrawEllipse(new SolidColorBrush(Color.Parse("#E8C48A")), null, at + new Point(0, 3 * k), 42 * k, 8 * k);
        g.DrawEllipse(new SolidColorBrush(Color.Parse("#3F9B6C")), null, at + new Point(-3 * k, -1 * k), 31 * k, 8 * k);
        var tower = new StreamGeometry();
        using (var c = tower.Open())
        {
            c.BeginFigure(at + new Point(-8.5 * k, -2 * k), true);
            c.LineTo(at + new Point(-5.5 * k, -51 * k));
            c.LineTo(at + new Point(5.5 * k, -51 * k));
            c.LineTo(at + new Point(8.5 * k, -2 * k));
            c.EndFigure(true);
        }
        g.DrawGeometry(new SolidColorBrush(Color.Parse("#FFF8EC")), null, tower);
        using (g.PushGeometryClip(tower))
            for (var i = 0; i < 3; i++) g.FillRectangle(new SolidColorBrush(Color.Parse("#E4572E")), new Rect(at.X - 10 * k, at.Y - (44 - i * 17) * k, 20 * k, 8.5 * k));
        g.DrawRectangle(new SolidColorBrush(Color.Parse("#FFE08A")), null, new Rect(lamp.X - 4.5 * k, lamp.Y - 4 * k, 9 * k, 10 * k));
        g.DrawRectangle(new SolidColorBrush(Color.Parse("#B23A1E")), null, new Rect(lamp.X - 7 * k, lamp.Y - 8 * k, 14 * k, 4.5 * k), 2 * k, 2 * k);
        g.DrawRectangle(new SolidColorBrush(Color.Parse("#12304A")), null, new Rect(lamp.X - 8 * k, lamp.Y + 6 * k, 16 * k, 2.6 * k));
    }

    /// <summary>The quay on the left, and a crane lowering a container.</summary>
    private void Dock(DrawingContext g, double left, double horizon, double h, double k)
    {
        var edge = left + 12 * k;
        g.FillRectangle(new SolidColorBrush(Color.Parse("#5B6B7B")), new Rect(0, horizon + 3 * k, edge, h));
        g.FillRectangle(new SolidColorBrush(Color.Parse("#FFC857")), new Rect(edge - 3 * k, horizon + 3 * k, 3 * k, h));
        var steel = new Pen(new SolidColorBrush(Color.Parse("#FF8A4C")), 3.2 * k, lineCap: PenLineCap.Round);
        var foot = new Point(left + 4 * k, horizon + 8 * k);
        var tip = new Point(left + 74 * k, horizon - 62 * k);
        var head = new Point(left + 4 * k, horizon - 62 * k);
        g.DrawLine(steel, foot, head + new Point(0, -12 * k));
        g.DrawLine(steel, head + new Point(-12 * k, 0), tip);
        g.DrawLine(new Pen(steel.Brush, 1.3 * k), head + new Point(0, -12 * k), tip);
        var hook = new Point(left + 58 * k, horizon - (30 + 12 * Math.Sin(_time * 0.7)) * k);
        g.DrawLine(new Pen(new SolidColorBrush(Colors.White, 0.8), 1.2 * k), new Point(hook.X, tip.Y), hook);
        g.DrawRectangle(new SolidColorBrush(Color.Parse("#2A9D8F")), new Pen(new SolidColorBrush(Color.Parse("#12304A")), k), new Rect(hook.X - 10 * k, hook.Y, 20 * k, 10 * k));
    }

    private void Label(DrawingContext g, string text, Point at)
    {
        var label = Text(text, 12, FontWeight.SemiBold, Brushes.White, 80);
        var plate = new Rect(at.X - label.Width / 2 - 8, at.Y - 10, label.Width + 16, 20);
        g.DrawRectangle(new SolidColorBrush(Night, 0.72), null, plate, 10, 10);
        g.DrawText(label, new Point(at.X - label.Width / 2, at.Y - label.Height / 2));
    }

    private static Geometry Placed(Geometry shape, double x, double y, double scale)
    {
        var copy = shape.Clone();
        copy.Transform = new MatrixTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        return copy;
    }

    private FormattedText Text(string text, double size, FontWeight weight, IBrush brush, double maxWidth) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight), size, brush)
        {
            MaxTextWidth = Math.Max(20, maxWidth), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };
}
