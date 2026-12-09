using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Helm.Tools.Keyboard.Windows;

/// <summary>The windows Helm Keyboard cares about: which app is in front, and whether a window is an app at all.</summary>
internal sealed class Desktop
{
    private static readonly HashSet<string> s_shellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
        "NotifyIconOverflowWindow", "TaskListThumbnailWnd", "ForegroundStaging", "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame", "TopLevelWindowForOverflowXamlIsland",
    };

    private readonly ConcurrentDictionary<int, (string Name, long Ticks)> _processNames = new();

    public nint GetForegroundWindow() => PInvoke.GetForegroundWindow();

    /// <summary>The program file name of the window's process ("Code.exe"), empty when Windows does not say.</summary>
    public string GetProcessName(nint hwnd)
    {
        var pid = GetProcessId(hwnd);
        if (pid == 0) return string.Empty;
        var now = Environment.TickCount64;
        if (_processNames.TryGetValue(pid, out var cached) && now - cached.Ticks < 30_000) return cached.Name;
        var name = Path.GetFileName(QueryProcessPath(pid));
        _processNames[pid] = (name, now);
        if (_processNames.Count > 512)
        {
            foreach (var stale in _processNames.Where(kv => now - kv.Value.Ticks > 30_000).Select(kv => kv.Key).ToList())
                _processNames.TryRemove(stale, out _);
        }
        return name;
    }

    /// <summary>A window of an app (visible, top level, with a title), not the taskbar, Alt+Tab or the desktop.</summary>
    public bool IsAppWindow(nint hwnd)
    {
        var h = hwnd.ToHwnd();
        if (!PInvoke.IsWindowVisible(h)) return false;
        if (PInvoke.GetAncestor(h, GET_ANCESTOR_FLAGS.GA_ROOT) != h) return false;
        if (h == PInvoke.GetShellWindow() || h == PInvoke.GetDesktopWindow()) return false;
        var ex = (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (ex.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) || ex.HasFlag(WINDOW_EX_STYLE.WS_EX_NOACTIVATE)) return false;
        if (PInvoke.GetWindowTextLength(h) == 0) return false;
        if (IsCloaked(hwnd)) return false;
        return !s_shellClasses.Contains(GetClassName(hwnd));
    }

    /// <summary>The window's bounds in physical pixels (left, top, right, bottom), or null.</summary>
    public (int Left, int Top, int Right, int Bottom)? Bounds(nint hwnd) =>
        PInvoke.GetWindowRect(hwnd.ToHwnd(), out var r) ? (r.left, r.top, r.right, r.bottom) : null;

    /// <summary>The "default beep" for English, the "asterisk" for the others.</summary>
    public static void Sound(bool english) => MessageBeep(english ? 0x0u : 0x40u);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MessageBeep(uint type);

    private static bool IsCloaked(nint hwnd)
    {
        unsafe
        {
            int cloaked;
            var hr = PInvoke.DwmGetWindowAttribute(hwnd.ToHwnd(), DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(int));
            return hr.Succeeded && cloaked != 0;
        }
    }

    private static string GetClassName(nint hwnd)
    {
        Span<char> buffer = stackalloc char[256];
        var length = PInvoke.GetClassName(hwnd.ToHwnd(), buffer);
        return length > 0 ? new string(buffer[..length]) : string.Empty;
    }

    private static int GetProcessId(nint hwnd)
    {
        unsafe
        {
            uint pid;
            PInvoke.GetWindowThreadProcessId(hwnd.ToHwnd(), &pid);
            return (int)pid;
        }
    }

    private static string QueryProcessPath(int pid)
    {
        var handle = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (handle.IsNull) return string.Empty;
        try
        {
            Span<char> buffer = stackalloc char[1024];
            var size = (uint)buffer.Length;
            if (!PInvoke.QueryFullProcessImageName(handle, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, buffer, ref size)) return string.Empty;
            return new string(buffer[..(int)size]);
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }
}
