using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Helm.Sdk.Data;

namespace Helm.Tools.Spaces;

/// <summary>
/// The overlay's window: against the left edge of the screen, on top of other windows, not in the taskbar, never
/// activated (it never takes the keyboard). At rest it is only as wide as the pictures, so the rest of the screen edge
/// stays clickable; under the pointer (or while a window is dropped on it) it widens to the cards. It moves up and
/// down by dragging and remembers where. It shows only while a space has open windows. UI thread only.
/// </summary>
internal sealed class OverlayHost
{
    private const double Margin = 6;

    private readonly SpacesService _service;
    private readonly IToolSettingsStore<SpacesSettings> _settings;
    private Window? _window;
    private SpacesOverlayModel? _model;
    private SpacesOverlayView? _view;
    private DispatcherTimer? _shrink;
    private DispatcherTimer? _dragPoll;
    private (nint Handle, string Title)? _drag;

    public OverlayHost(SpacesService service, IToolSettingsStore<SpacesSettings> settings)
    {
        _service = service;
        _settings = settings;
        service.Changed += Update;
        service.WindowDrag += OnWindowDrag;
    }

    /// <summary>
    /// The tool stops (turned off, updated, reloaded): the window closes for good. Until then a late change of the
    /// spaces could open it again from a tool instance Helm no longer runs (two overlays on screen).
    /// </summary>
    public void Stop()
    {
        _stopped = true;
        _service.Changed -= Update;
        _service.WindowDrag -= OnWindowDrag;
        Close();
    }

    private bool _stopped;

    public void Close()
    {
        _dragPoll?.Stop();
        var window = _window;
        _window = null;
        _model = null;
        _view = null;
        window?.Close();
    }

    private void Update()
    {
        if (_stopped) return;
        IReadOnlyList<SpaceCard> cards = [_service.WindowsCard(), .. _service.Cards()];
        var running = cards.Any(c => !c.IsWindows && !c.IsClosed);
        if (!running || !_settings.Current.ShowOverlay)
        {
            Close();
            return;
        }
        if (_model is null) Open(cards);
        else
        {
            _model.Update(cards);
            if (_screen != _settings.Current.OverlayScreen) Snap();
        }
        Fit();
    }

    private void Open(IReadOnlyList<SpaceCard> cards)
    {
        var model = _model = new SpacesOverlayModel(cards, OverlayMode.Idle);
        var view = _view = new SpacesOverlayView(model) { Margin = new Thickness(0, Margin, 0, Margin) };
        var window = _window = new Window
        {
            Title = "Spaces",
            SizeToContent = SizeToContent.Height,
            Width = DeckCard.Tucked + 4,
            CanResize = false,
            ShowInTaskbar = false,
            Topmost = true,
            ShowActivated = false,
            WindowDecorations = WindowDecorations.None,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = view,
        };
        model.FocusRequested += _service.Focus;
        model.LeaveRequested += _service.Leave;
        model.CloseRequested += _service.CloseAll;
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SpacesOverlayModel.Mode)) Fit();
        };
        view.DragRequested += (_, e) =>
        {
            // Windows runs the move until the button is let go; then it goes back against the edge.
            window.BeginMoveDrag(e);
            // Dropped on another screen: that screen becomes the overlay's.
            var all = window.Screens.All.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
            var landed = window.Screens.ScreenFromWindow(window);
            var index = landed is null || landed.IsPrimary ? 0 : all.IndexOf(landed) + 1;
            _settings.Update(s => s.OverlayScreen = index);
            _screen = index;
            Snap();
            _settings.Update(s => s.OverlayY = window.Position.Y);
        };
        window.Closed += (_, _) =>
        {
            if (_window == window) Close();
        };
        window.Position = new PixelPoint(-32000, -32000);
        window.Show();
        Dispatcher.UIThread.Post(Snap, DispatcherPriority.Loaded);
    }

    /// <summary>Wide while the cards are out; as wide as the pictures at rest (after the cards slid back in).</summary>
    private void Fit()
    {
        if (_window is not { } window || _model is not { } model) return;
        var wide = model.Mode != OverlayMode.Idle;
        _shrink?.Stop();
        if (wide)
        {
            window.Width = model.DeckWidth + 4;
            return;
        }
        _shrink = new DispatcherTimer(TimeSpan.FromMilliseconds(240), DispatcherPriority.Normal, (_, _) =>
        {
            _shrink?.Stop();
            if (_model?.Mode == OverlayMode.Idle && _window is { } w) w.Width = DeckCard.Tucked + 4;
        });
        _shrink.Start();
    }

    /// <summary>Against the left edge of the screen it is on, at the saved height (kept on the screen).</summary>
    /// <summary>The screen setting the overlay was last put on.</summary>
    private int _screen = -1;

    /// <summary>The chosen screen: 0 the main one, 1… the others from left to right (missing: the main one).</summary>
    private static Avalonia.Platform.Screen? Chosen(Window window, int index)
    {
        var all = window.Screens.All.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
        return index > 0 && index <= all.Count ? all[index - 1] : window.Screens.Primary;
    }

    private void Snap()
    {
        if (_window is not { } window) return;
        var screenChanged = _screen != _settings.Current.OverlayScreen;
        _screen = _settings.Current.OverlayScreen;
        var screen = Chosen(window, _screen) ?? window.Screens.ScreenFromWindow(window);
        if (screen is null) return;
        if (screenChanged) window.Position = new PixelPoint(-32000, -32000);
        var area = screen.WorkingArea;
        var height = (int)Math.Ceiling(window.Bounds.Height * screen.Scaling);
        var y = _settings.Current.OverlayY ?? area.Y + (int)(area.Height * 0.18);
        if (window.Position.Y > -30000 && window.Position.X > -30000) y = window.Position.Y;
        y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - height));
        window.Position = new PixelPoint(area.X, y);
    }

    /// <summary>A window is dragged: watch the pointer; near the overlay it opens to drop the window on a space.</summary>
    private void OnWindowDrag(nint handle, string? title)
    {
        if (_model is null || _window is null) return;
        if (title is not null)
        {
            _drag = (handle, title);
            _dragPoll ??= new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Input, (_, _) => Poll());
            _dragPoll.Start();
            return;
        }
        _dragPoll?.Stop();
        if (_drag is { } d && _model.Mode == OverlayMode.Dropping && PointerOnDeck() is { } y && _model.SpaceAt(y) is { } space)
            _service.Drop(d.Handle, space);
        _drag = null;
        _model.Dragging(null, null);
    }

    private void Poll()
    {
        if (_drag is not { } d || _model is null) return;
        _model.Dragging(PointerOnDeck() is { } y ? d.Title : null, PointerOnDeck());
    }

    /// <summary>The pointer's height over the deck when it is near the overlay (null: elsewhere).</summary>
    private double? PointerOnDeck()
    {
        if (_window is not { } window || _view is not { } view || !Native.GetCursorPos(out var p)) return null;
        var local = window.PointToClient(new PixelPoint(p.X, p.Y));
        if (local.X < -20 || local.X > _model!.DeckWidth + 40 || local.Y < -20 || local.Y > window.Bounds.Height + 20) return null;
        var deck = view.TranslatePoint(new Point(0, 0), window) ?? default;
        return local.Y - deck.Y - Margin;
    }
}

/// <summary>Starts the engine and the overlay when Spaces is turned on, and stops both (every window shown again) when it is off.</summary>
internal sealed class SpacesBackground(SpacesService service, OverlayHost overlay, SpacesHolder holder, Helm.Sdk.Shell.IToolShell shell) : Helm.Sdk.IToolBackground
{
    public Task StartAsync(CancellationToken ct)
    {
        holder.Service = service;
        return service.StartAsync();
    }

    public Task StopAsync()
    {
        var done = new TaskCompletionSource();
        // The service stops raising first, then the overlay closes for good (no late change can bring it back).
        holder.Service = null;
        service.Dispose();
        shell.Post(() =>
        {
            overlay.Stop();
            done.TrySetResult();
        });
        return done.Task;
    }
}
