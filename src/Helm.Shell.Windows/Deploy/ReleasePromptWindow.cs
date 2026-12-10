using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Helm.Core.Deploy;
using Helm.Core.Desktop;
using Helm.Core.Ui;
using Helm.Deploy.Ui;

namespace Helm.Shell.Windows.Deploy;

/// <summary>
/// The batch prompt (<see cref="ReleaseApprovalView"/>) in a see-through window of its own, on top of everything,
/// centred on the monitor under the mouse, like the MCP question. Closing it any way cancels the batch.
/// </summary>
internal sealed class ReleasePromptWindow
{
    private const double CardWidth = 560;
    private const double ShadowSpace = 16;

    private readonly IWindowService _windows;
    private readonly IMonitorService _monitors;
    private readonly Window _window;
    private readonly ReleaseApprovalView _view;
    private ReleaseSession? _session;

    public ReleasePromptWindow(ReleasePromptRequest request, IHandInputGuard? guard, IWindowService windows, IMonitorService monitors)
    {
        _windows = windows;
        _monitors = monitors;
        _view = new ReleaseApprovalView(new ReleaseApprovalModel(request), guard) { Margin = new Thickness(ShadowSpace) };
        _window = new Window
        {
            Title = request.Sandbox ? "Approve batch (test repository)" : "Approve release batch",
            Width = CardWidth + 2 * ShadowSpace,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = true,
            Topmost = true,
            ShowActivated = true,
            WindowDecorations = WindowDecorations.None,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = _view,
        };
        _view.Finished += (_, session) =>
        {
            _session = session;
            _window.Close();
        };
        _view.DragRequested += (_, e) => _window.BeginMoveDrag(e);
        _window.Closing += (_, _) => _view.Cancel();
        _window.Closed += (_, _) => Closed?.Invoke(this, _session);
    }

    /// <summary>Once the window is gone: the open batch, or null.</summary>
    public event EventHandler<ReleaseSession?>? Closed;

    public void Show()
    {
        _window.Position = new PixelPoint(-32000, -32000);
        _window.Show();
        Place();
        Dispatcher.UIThread.Post(Place, DispatcherPriority.Loaded);
        Activate();
    }

    public void Activate()
    {
        _window.Activate();
        if (_window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0) _windows.Activate(hwnd);
    }

    public void Close() => _window.Close();

    private void Place()
    {
        if (_window.TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == 0) return;
        if (_monitors.FromPoint(_windows.GetCursorPosition()) is not { } monitor) return;
        var scale = monitor.Scale;
        var work = monitor.WorkArea;
        _window.MaxHeight = Math.Max(420, work.Height / scale - 40);
        var width = (int)Math.Round(_window.Bounds.Width * scale);
        var height = (int)Math.Round(_window.Bounds.Height * scale);
        _windows.SetWindowPosition(hwnd, new Helm.Core.Geometry.PixelPoint(work.Left + Math.Max(0, (work.Width - width) / 2), work.Top + Math.Max(0, (work.Height - height) / 2)));
    }
}

/// <summary><see cref="IReleasePrompt"/> on Windows: one prompt window at a time, on the UI thread.</summary>
internal sealed class WindowsReleasePrompt(IHandInputGuard? guard, IWindowService windows, IMonitorService monitors) : IReleasePrompt
{
    private ReleasePromptWindow? _open;

    public async Task<ReleaseSession?> AskAsync(ReleasePromptRequest request, CancellationToken ct = default)
    {
        var answer = new TaskCompletionSource<ReleaseSession?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_open is not null)
            {
                // One batch is asked at a time: the earlier prompt comes to the front, this one is refused.
                _open.Activate();
                answer.TrySetResult(null);
                return;
            }
            var window = _open = new ReleasePromptWindow(request, guard, windows, monitors);
            window.Closed += (_, session) =>
            {
                _open = null;
                if (!answer.TrySetResult(session)) session?.Close();
            };
            window.Show();
        });
        await using var registration = ct.Register(() => Dispatcher.UIThread.Post(() => _open?.Close()));
        return await answer.Task.ConfigureAwait(false);
    }
}
