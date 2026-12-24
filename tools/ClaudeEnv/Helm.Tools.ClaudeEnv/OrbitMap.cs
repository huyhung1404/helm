// Orbits (two rings turning opposite ways, held under the pointer, the flowing line to the centre, the pulse) after:
// Lucian UX/UI Prompt #306 · MIT License (c) 2026 Seokwoooo · https://lucianlabs.dev/uxui-prompt/#306
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Helm.Core.Ui;

namespace Helm.Tools.ClaudeEnv;

public sealed record OrbitPlanet(string Id, string Name, int Look, bool IsPc, string Line);

public sealed record OrbitShip(string Folder, string Name, string PlanetId, bool Running);

/// <summary>
/// The map: a planet per profile, and round it the ships of the projects that use it. A tap on a ship picks the
/// project, a tap on a planet picks the profile, a ship dragged onto another planet asks to switch. A project whose
/// profile changed flies over. The cards under the map do the same from the keyboard. It moves for a while after it
/// shows, is pointed at or changes, then rests.
/// </summary>
public sealed class OrbitMap : Control
{
    public const int ShipsPerPlanet = 5;
    private const double MovesFor = 25, FlightTime = 1.25, Tilt = -0.2, RowHeight = 292;
    private static readonly double[] RingSeconds = [36, 56];

    private sealed class Ship(OrbitShip info)
    {
        public OrbitShip Info = info;
        public int Ring;
        public double Angle, Scale = 1;
        public Point From;
        public double Flight = 1;   // 0..1 on its way, 1 in orbit
        public Point At;
        public double Heading;
        public double Depth;        // -1 behind its planet, 1 in front
    }

    private readonly record struct Place(Point Center, double Radius);

    private IReadOnlyList<OrbitPlanet> _planets = [];
    private readonly List<Ship> _ships = [];
    private readonly Dictionary<string, double> _bursts = [];
    private double _time, _age, _left, _turn = 1;
    private Ship? _over, _pressed;
    private string? _overPlanet, _pressedPlanet;
    private bool _dragging;
    private Point _pressedAt, _pointer;
    private MotionClock.IMotionLoop? _loop;

    public event Action<string>? ShipPicked;
    public event Action<string>? PlanetPicked;
    public event Action<string, string>? ShipDropped;

    public OrbitMap() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>Shows these; ships that changed planet fly to the new one.</summary>
    public void Show(IReadOnlyList<OrbitPlanet> planets, IReadOnlyList<OrbitShip> ships)
    {
        var resized = planets.Count != _planets.Count;
        _planets = planets;
        _ships.RemoveAll(s => ships.All(n => n.Folder != s.Info.Folder));
        foreach (var info in ships)
        {
            if (_ships.Find(s => s.Info.Folder == info.Folder) is not { } ship)
            {
                _ships.Add(new Ship(info));
                continue;
            }
            if (ship.Info.PlanetId != info.PlanetId && _age > 0) (ship.From, ship.Flight) = (ship.At, 0);
            ship.Info = info;
        }
        foreach (var group in _ships.GroupBy(s => s.Info.PlanetId))
        {
            var all = group.ToList();
            // Up to two on the inner ring, the rest outside, spread evenly.
            var inner = Math.Min(2, all.Count);
            for (var i = 0; i < all.Count; i++)
            {
                var ring = i < inner ? 0 : 1;
                all[i].Ring = ring;
                all[i].Angle = ring == 0 ? 2.5 + i * 2 * Math.PI / inner : 0.6 + (i - inner) * 2 * Math.PI / (all.Count - inner);
            }
        }
        if (resized) InvalidateMeasure();
        Wake();
        InvalidateVisual();
    }

    /// <summary>Where a project's ship is drawn now (for tests; null: not on the map).</summary>
    internal Point? WhereIs(string folder) => _ships.Find(s => s.Info.Folder == folder)?.At;

    internal Point? WhereIsPlanet(string id) => IndexOf(id) is >= 0 and var i ? PlaceOf(i).Center : null;

    /// <summary>Ends the time the map goes on moving (for tests).</summary>
    internal void RestSoon() => _left = 0;

    private int PerRow(double width) => Math.Clamp((int)(width / 150), 1, Math.Max(1, _planets.Count));

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 900 : available.Width;
        return new Size(width, RowHeight * Math.Ceiling(Math.Max(1, _planets.Count) / (double)PerRow(width)));
    }

    private Place PlaceOf(int index)
    {
        var perRow = PerRow(Bounds.Width);
        var (row, column) = (index / perRow, index % perRow);
        var inRow = Math.Min(perRow, _planets.Count - row * perRow);
        var slot = Bounds.Width / inRow;
        var radius = Math.Clamp(slot * 0.19, 30, 50);
        // Not in a line: every other planet sits a little lower.
        return new(new Point((column + 0.5) * slot, row * RowHeight + (column % 2 == 0 ? 112 : 138)), _planets[index].Id == EnvProfile.AccountId ? radius * 1.1 : radius);
    }

    private int IndexOf(string id)
    {
        for (var i = 0; i < _planets.Count; i++) if (_planets[i].Id == id) return i;
        return -1;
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
        _left -= dt;
        _age += dt;
        // The orbits slow to a stop under the pointer (so a ship can be caught) and before the map rests.
        var goal = _over is not null || _dragging || _left <= 0 ? 0 : 1;
        _turn += (goal - _turn) * Math.Min(1, dt * 5);
        if (_turn < 0.004 && goal == 0) _turn = 0;
        _time += dt * Math.Max(_turn, _left > 0 ? 0.35 : 0);

        foreach (var ship in _ships)
        {
            ship.Angle += dt * _turn * 2 * Math.PI / RingSeconds[ship.Ring] * (ship.Ring == 0 ? 1 : -1);
            ship.Scale += ((ship == _over ? 1.22 : 1) - ship.Scale) * Math.Min(1, dt * 14);
            if (ship.Flight >= 1) continue;
            ship.Flight = Math.Min(1, ship.Flight + dt / FlightTime);
            if (ship.Flight >= 1) _bursts[ship.Info.PlanetId] = 0;
        }
        foreach (var id in _bursts.Keys.ToList())
            if ((_bursts[id] += dt / 0.9) >= 1) _bursts.Remove(id);
        InvalidateVisual();
        return _left > 0 || _turn > 0 || _dragging || _bursts.Count > 0 || _ships.Any(s => s.Flight < 1);
    }

    private static (Point At, double Heading, double Depth) Orbit(Place place, int ring, double angle)
    {
        var rx = place.Radius * (ring == 0 ? 1.9 : 2.45);
        var ry = rx * 0.4;
        var (x, y) = (rx * Math.Cos(angle), ry * Math.Sin(angle));
        var way = ring == 0 ? 1 : -1;
        var (dx, dy) = (-rx * Math.Sin(angle) * way, ry * Math.Cos(angle) * way);
        var (c, s) = (Math.Cos(Tilt), Math.Sin(Tilt));
        return (place.Center + new Point(x * c - y * s, x * s + y * c), Math.Atan2(dx * s + dy * c, dx * c - dy * s), Math.Sin(angle));
    }

    private void Locate(Ship ship)
    {
        if (ship == _pressed && _dragging)
        {
            (ship.At, ship.Heading, ship.Depth) = (_pointer, -0.35, 2);
            return;
        }
        var (at, heading, depth) = Orbit(PlaceOf(Math.Max(0, IndexOf(ship.Info.PlanetId))), ship.Ring, ship.Angle);
        if (ship.Flight < 1)
        {
            var t = ship.Flight < 0.5 ? 4 * Math.Pow(ship.Flight, 3) : 1 - Math.Pow(-2 * ship.Flight + 2, 3) / 2;
            var bend = new Point((ship.From.X + at.X) / 2, Math.Max(24, Math.Min(ship.From.Y, at.Y) - 90));
            var next = Curve(ship.From, bend, at, Math.Min(1, t + 0.02));
            var here = Curve(ship.From, bend, at, t);
            (at, depth) = (here, 2);
            if (next != here) heading = Math.Atan2(next.Y - here.Y, next.X - here.X);
        }
        (ship.At, ship.Heading, ship.Depth) = (at, heading, depth);
    }

    private static Point Curve(Point a, Point b, Point c, double t) => a * ((1 - t) * (1 - t)) + b * (2 * t * (1 - t)) + c * (t * t);

    public override void Render(DrawingContext g)
    {
        // The whole map takes the pointer, not only what is drawn.
        g.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_planets.Count == 0) return;
        var dark = ActualThemeVariant != ThemeVariant.Light;
        var ink = dark ? Colors.White : Color.Parse("#14161B");
        Stars(g, ink);
        foreach (var ship in _ships) Locate(ship);

        for (var i = 0; i < _planets.Count; i++)
        {
            var planet = _planets[i];
            var place = PlaceOf(i);
            var accent = PlanetArt.Accent(planet.Look);
            // Planets pop in one after another.
            var grow = Pop((_age - i * 0.11) / 0.6);
            var hot = planet.Id == _overPlanet;
            var radius = place.Radius * grow * (hot ? 1.1 : 1);

            for (var ring = 0; ring < 2; ring++)
            {
                if (!_ships.Any(s => s.Info.PlanetId == planet.Id && s.Ring == ring)) continue;
                var rx = place.Radius * (ring == 0 ? 1.9 : 2.45);
                using (g.PushTransform(Matrix.CreateRotation(Tilt) * Matrix.CreateTranslation(place.Center.X, place.Center.Y)))
                    g.DrawEllipse(null, new Pen(new SolidColorBrush(ink, 0.22), 1, new ImmutableDashStyle([3, 5], 0)), new Point(), rx, rx * 0.4);
            }
            if (planet.IsPc)
            {
                // The PC's own planet sends out a slow pulse.
                var beat = _time / 2.6 % 1;
                g.DrawEllipse(null, new Pen(new SolidColorBrush(accent, 0.7 * (1 - beat)), 2), place.Center, radius * (1.05 + 0.55 * beat), radius * (1.05 + 0.55 * beat));
            }
            foreach (var ship in _ships.Where(s => s.Info.PlanetId == planet.Id && s.Depth < 0)) DrawShip(g, ship, ink);
            PlanetArt.Draw(g, place.Center, radius, planet.Look, _time * 1.6 + i * 3);
            foreach (var ship in _ships.Where(s => s.Info.PlanetId == planet.Id && s.Depth is >= 0 and <= 1)) DrawShip(g, ship, ink);
            if (_bursts.TryGetValue(planet.Id, out var burst)) Burst(g, place, accent, burst);

            var top = i / PerRow(Bounds.Width) * RowHeight;
            var name = Text(planet.Name, 16, FontWeight.Bold, new SolidColorBrush(ink), Bounds.Width / PerRow(Bounds.Width) - 12);
            g.DrawText(name, new Point(place.Center.X - name.Width / 2, top + 230));
            var line = Text(planet.Line, 12.5, FontWeight.Normal, new SolidColorBrush(ink, 0.72), 180);
            g.DrawText(line, new Point(place.Center.X - line.Width / 2, top + 253));
            if (planet.IsPc)
            {
                var tag = Text("CẢ MÁY", 11, FontWeight.Bold, new SolidColorBrush(Color.Parse("#14161B")), 100);
                var box = new Rect(place.Center.X - tag.Width / 2 - 9, top + 6, tag.Width + 18, 21);
                g.DrawRectangle(new SolidColorBrush(accent), null, box, 10.5, 10.5);
                g.DrawText(tag, new Point(box.X + 9, box.Y + (21 - tag.Height) / 2));
            }
        }

        if (_over is { } over && !_dragging && over.Flight >= 1)
        {
            var to = PlaceOf(Math.Max(0, IndexOf(over.Info.PlanetId))).Center;
            var flow = new Pen(new SolidColorBrush(PlanetArt.ShipColor(over.Info.Name)), 2, new ImmutableDashStyle([1.5, 3.5], -_age / 0.6 * 5), PenLineCap.Round);
            g.DrawLine(flow, over.At, to);
            DrawShip(g, over, ink);
        }
        foreach (var ship in _ships.Where(s => s.Depth > 1))
        {
            if (ship.Flight < 1) Trail(g, ship);
            DrawShip(g, ship, ink);
        }
    }

    private void DrawShip(DrawingContext g, Ship ship, Color ink)
    {
        var shown = Math.Clamp((_age - 0.5) / 0.4, 0, 1);
        if (shown <= 0) return;
        var back = ship.Depth < 0;
        using var fade = g.PushOpacity(shown * (back ? 0.75 : 1));
        var scale = (back ? 0.8 : 0.95) * ship.Scale * (ship.Depth > 1 ? 1.2 : 1);
        PlanetArt.DrawShip(g, ship.At, ship.Heading, scale, PlanetArt.ShipColor(ship.Info.Name), ship.Info.Running || ship.Depth > 1, _time);
        if (ship != _over && ship.Depth <= 1) return;
        // The name of the ship pointed at or on its way, on a small plate that reads over anything.
        var text = Text(ship.Info.Name, 12.5, FontWeight.SemiBold, new SolidColorBrush(ink == Colors.White ? Color.Parse("#14161B") : Colors.White), 200);
        var x = Math.Clamp(ship.At.X - text.Width / 2 - 9, 0, Math.Max(0, Bounds.Width - text.Width - 18));
        var plate = new Rect(x, ship.At.Y - 44, text.Width + 18, 24);
        g.DrawRectangle(new SolidColorBrush(ink, 0.95), null, plate, 8, 8);
        g.DrawText(text, new Point(plate.X + 9, plate.Y + (24 - text.Height) / 2));
    }

    private static void Trail(DrawingContext g, Ship ship)
    {
        var color = PlanetArt.ShipColor(ship.Info.Name);
        var (dx, dy) = (Math.Cos(ship.Heading), Math.Sin(ship.Heading));
        for (var k = 1; k <= 9; k++)
            g.DrawEllipse(new SolidColorBrush(color, 0.6 * (1 - k / 10.0)), null, ship.At - new Point(dx, dy) * (14 + k * 9), 5 - k * 0.45, 5 - k * 0.45);
    }

    private static void Burst(DrawingContext g, Place place, Color color, double t)
    {
        var reach = place.Radius * (1.1 + 1.1 * (1 - Math.Pow(1 - t, 3)));
        g.DrawEllipse(null, new Pen(new SolidColorBrush(color, 1 - t), 4 * (1 - t) + 0.5), place.Center, reach, reach);
        for (var k = 0; k < 14; k++)
        {
            var a = k * Math.PI / 7;
            g.DrawEllipse(new SolidColorBrush(k % 2 == 0 ? color : Color.Parse("#FFE08A"), 1 - t), null, place.Center + new Point(Math.Cos(a), Math.Sin(a)) * reach * 1.12, 3.5 * (1 - t), 3.5 * (1 - t));
        }
    }

    private void Stars(DrawingContext g, Color ink)
    {
        for (var k = 0; k < 70; k++)
        {
            // Spread without a pattern the eye finds, the same every time.
            var x = k * 0.6180339 % 1 * Bounds.Width;
            var y = k * 0.7548777 % 1 * Bounds.Height;
            var glow = 0.16 + 0.3 * Math.Pow(Math.Sin(_time * 0.9 + k * 1.7), 2);
            var size = k % 9 == 0 ? 1.9 : 1.1;
            g.DrawEllipse(new SolidColorBrush(k % 5 == 0 ? PlanetArt.Accent(k / 5) : ink, glow), null, new Point(x, y), size, size);
        }
    }

    /// <summary>0 → 1 with a small overshoot.</summary>
    private static double Pop(double t)
    {
        t = Math.Clamp(t, 0, 1) - 1;
        return 1 + 2.7 * t * t * t + 1.7 * t * t;
    }

    private FormattedText Text(string text, double size, FontWeight weight, IBrush brush, double maxWidth) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight), size, brush)
        {
            MaxTextWidth = Math.Max(20, maxWidth), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };

    private Ship? ShipAt(Point p) => _ships.Where(s => s.Flight >= 1 && Distance(s.At, p) < 22).OrderBy(s => Distance(s.At, p)).FirstOrDefault();

    private string? PlanetAt(Point p, double reach)
    {
        for (var i = 0; i < _planets.Count; i++)
            if (PlaceOf(i) is var place && Distance(place.Center, p) < place.Radius * reach) return _planets[i].Id;
        return null;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        if (_pressed is not null && !_dragging && Distance(_pointer, _pressedAt) > 8) _dragging = true;
        if (!_dragging) _over = ShipAt(_pointer);
        _overPlanet = _dragging ? PlanetAt(_pointer, 1.9) : _over is null ? PlanetAt(_pointer, 1.1) : null;
        Cursor = new Cursor(_over is not null || _overPlanet is not null || _dragging ? StandardCursorType.Hand : StandardCursorType.Arrow);
        Wake();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pointer = _pressedAt = e.GetPosition(this);
        _pressed = _over = ShipAt(_pointer);
        _pressedPlanet = _pressed is null ? PlanetAt(_pointer, 1.1) : null;
        if (_pressed is null && _pressedPlanet is null) return;
        e.Pointer.Capture(this);
        e.Handled = true;
        Wake();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (ship, planet, dragged) = (_pressed, _pressedPlanet, _dragging);
        var target = PlanetAt(e.GetPosition(this), dragged ? 1.9 : 1.1);
        Release();
        e.Pointer.Capture(null);
        if (ship is not null && !dragged) ShipPicked?.Invoke(ship.Info.Folder);
        else if (ship is not null && target is not null && target != ship.Info.PlanetId) ShipDropped?.Invoke(ship.Info.Folder, target);
        else if (ship is null && planet is not null && target == planet) PlanetPicked?.Invoke(planet);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Release();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_dragging) return;
        (_over, _overPlanet) = (null, null);
        Wake();
    }

    /// <summary>Lets go of a ship: it flies back to its orbit (and on from there once the switch is confirmed).</summary>
    private void Release()
    {
        if (_dragging && _pressed is { } ship) (ship.From, ship.Flight) = (_pointer, 0);
        (_pressed, _pressedPlanet, _dragging, _over, _overPlanet) = (null, null, false, null, null);
        Wake();
    }
}
