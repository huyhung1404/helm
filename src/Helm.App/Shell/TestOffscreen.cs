using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Helm.App.Shell;

/// <summary>
/// "--test-offscreen" (test rigs, CLAUDE.md): a test Helm's windows open off every screen and never take the user's
/// focus; PrintWindow still captures them. Avalonia pulls a negative position back onto a screen, so the window opens
/// invisible (opacity 0), is moved by Win32 once it exists, then shown.
/// </summary>
internal static class TestOffscreen
{
    public static bool IsOn => App.Args.Contains("--test-offscreen", StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<Window> Shown = [];

    /// <summary>Shows the window off-screen once; later calls leave it where it is (never activated).</summary>
    public static void Show(Window window)
    {
        if (!Shown.Add(window)) return;
        window.ShowActivated = false;
        window.Opacity = 0;
        void Moved(object? sender, EventArgs e)
        {
            window.Opened -= Moved;
            if (window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0)
                SetWindowPos(hwnd, 0, -4000, 100, 0, 0, NoSize | NoZOrder | NoActivate);
            window.Opacity = 1;
        }
        window.Opened += Moved;
        window.Show();
    }

    private const uint NoSize = 0x0001;
    private const uint NoZOrder = 0x0004;
    private const uint NoActivate = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
