using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Helm.Sdk.Data;

namespace Helm.Tools.Deploy;

/// <summary>
/// The batch's floating bar in a small window of its own: on top of other windows, not in the taskbar, not activated
/// when it shows (it never takes the keyboard from what Hùng is typing in). It remembers where it was put and whether
/// it was collapsed. UI thread only.
/// </summary>
public sealed class OverlayHost(BatchRunner runner, IToolSettingsStore<DeploySettings> settings, Action openPage)
{
    private Window? _window;
    private DeployOverlayModel? _model;

    public bool IsShown => _window is not null;

    public void Show()
    {
        if (runner.Current is not { } batch) return;
        if (_window is not null && _model?.Batch == batch)
        {
            return;
        }
        Close();
        var model = _model = new DeployOverlayModel(batch) { IsCollapsed = settings.Current.OverlayCollapsed };
        var view = new DeployOverlayView(model) { Margin = new Thickness(14) };
        var window = _window = new Window
        {
            Title = "Deploy",
            SizeToContent = SizeToContent.WidthAndHeight,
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
        view.DragRequested += (_, e) => window.BeginMoveDrag(e);
        model.MoveRequested += (_, corner) => MoveTo(corner);
        model.OpenPageRequested += (_, _) => openPage();
        model.CloseRequested += (_, _) => Close();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DeployOverlayModel.IsCollapsed)) settings.Update(s => s.OverlayCollapsed = model.IsCollapsed);
        };
        window.PositionChanged += (_, e) => settings.Update(s =>
        {
            s.OverlayX = e.Point.X;
            s.OverlayY = e.Point.Y;
        });
        window.Closed += (_, _) =>
        {
            if (_window == window) _window = null;
        };
        if (settings.Current is { OverlayX: { } x, OverlayY: { } y }) window.Position = new PixelPoint(x, y);
        else window.Position = new PixelPoint(-32000, -32000);
        window.Show();
        if (settings.Current.OverlayX is null) Avalonia.Threading.Dispatcher.UIThread.Post(() => MoveTo(OverlayCorner.BottomRight), Avalonia.Threading.DispatcherPriority.Loaded);
        else KeepOnScreen();
    }

    public void Close()
    {
        var window = _window;
        _window = null;
        _model = null;
        window?.Close();
    }

    /// <summary>Puts the bar in a corner of the screen it is on (above the taskbar), 16 px from the edges.</summary>
    public void MoveTo(OverlayCorner corner)
    {
        if (_window is not { } window || Screen(window) is not { } screen) return;
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var w = (int)Math.Ceiling(window.Bounds.Width * scale);
        var h = (int)Math.Ceiling(window.Bounds.Height * scale);
        var gap = (int)(4 * scale);
        var x = corner is OverlayCorner.TopLeft or OverlayCorner.BottomLeft ? area.X + gap : area.Right - w - gap;
        var y = corner is OverlayCorner.TopLeft or OverlayCorner.TopRight ? area.Y + gap : area.Bottom - h - gap;
        window.Position = new PixelPoint(x, y);
    }

    /// <summary>A place saved on a monitor that is gone: back to the bottom right.</summary>
    private void KeepOnScreen()
    {
        if (_window is not { } window) return;
        var screens = window.Screens.All;
        if (!screens.Any(s => s.WorkingArea.Contains(window.Position))) MoveTo(OverlayCorner.BottomRight);
    }

    private static Avalonia.Platform.Screen? Screen(Window window) =>
        window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
}

/// <summary>Closes the overlay when the tool stops (turned off, updated, Helm closing): no window outlives the tool.</summary>
public sealed class OverlayLifetime(OverlayHost overlay, Helm.Sdk.Shell.IToolShell shell) : Helm.Sdk.IToolBackground
{
    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync()
    {
        var done = new TaskCompletionSource();
        shell.Post(() =>
        {
            overlay.Close();
            done.TrySetResult();
        });
        return done.Task;
    }
}
