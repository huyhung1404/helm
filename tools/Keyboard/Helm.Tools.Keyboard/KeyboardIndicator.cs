using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Helm.Sdk.Shell;
using Helm.Tools.Keyboard.Windows;
using Helm.Typing;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Helm.Tools.Keyboard;

/// <summary>
/// EN / VI / 中 for a moment at the bottom of the screen the app is on, after the shortcut: a small window that never
/// takes the focus or a click.
/// </summary>
internal sealed class KeyboardIndicator(IToolShell shell, Desktop desktop)
{
    private static readonly TimeSpan Showing = TimeSpan.FromSeconds(0.9);

    private Window? _window;
    private TextBlock? _label;
    private DispatcherTimer? _timer;

    /// <summary>From any thread.</summary>
    public void Show(nint hwnd, KeyboardMode mode)
    {
        var bounds = desktop.Bounds(hwnd);
        shell.Post(() => ShowNow(bounds, mode));
    }

    /// <summary>On the UI thread, when the tool stops.</summary>
    public void Close()
    {
        _timer?.Stop();
        _window?.Close();
        _window = null;
    }

    private void ShowNow((int Left, int Top, int Right, int Bottom)? app, KeyboardMode mode)
    {
        var window = _window ??= Create();
        _label!.Text = mode.Label();
        var center = app is { } b ? new PixelPoint((b.Left + b.Right) / 2, (b.Top + b.Bottom) / 2) : default;
        var screen = (app is null ? null : window.Screens.ScreenFromPoint(center)) ?? window.Screens.Primary;
        if (screen is not null)
        {
            var scale = screen.Scaling;
            int width = (int)(96 * scale), height = (int)(64 * scale);
            var area = screen.WorkingArea;
            window.Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Bottom - height - (int)(96 * scale));
        }
        if (!window.IsVisible)
        {
            window.Show();
            PassThrough(window);
        }
        _timer ??= new DispatcherTimer(Showing, DispatcherPriority.Normal, (_, _) =>
        {
            _timer?.Stop();
            _window?.Hide();
        });
        _timer.Stop();
        _timer.Start();
    }

    private Window Create()
    {
        _label = new TextBlock
        {
            FontSize = 30,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return new Window
        {
            Width = 96,
            Height = 64,
            WindowDecorations = WindowDecorations.None,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            CanResize = false,
            Focusable = false,
            Title = "Helm Keyboard",
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 32, 32, 32)),
                CornerRadius = new CornerRadius(14),
                Child = _label,
            },
        };
    }

    /// <summary>Never activated, never under the mouse, not in Alt+Tab.</summary>
    private static void PassThrough(Window window)
    {
        if (window.TryGetPlatformHandle()?.Handle is not { } handle) return;
        var hwnd = handle.ToHwnd();
        var style = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_LAYERED;
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)(uint)style);
    }
}
