using static Helm.Tools.Spaces.Native;

namespace Helm.Tools.Spaces;

/// <summary>
/// The real desktop: windows with a taskbar button (what Alt+Tab would show on this virtual desktop), minimizing and
/// restoring without activating, and the taskbar buttons through Explorer's TaskbarList. Made and used on the engine's
/// STA thread only.
/// </summary>
internal sealed class Win32Desktop : IDesktop
{
    private static readonly HashSet<string> ShellClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "Windows.UI.Core.CoreWindow"];

    private readonly ITaskbarList _taskbar;
    private readonly Dictionary<int, string> _exeByPid = [];

    public Win32Desktop()
    {
        _taskbar = (ITaskbarList)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090"))!)!;
        _taskbar.HrInit();
    }

    public IReadOnlyList<WindowInfo> Windows()
    {
        var handles = new List<nint>();
        EnumWindows((h, _) =>
        {
            if (IsAppWindow(h)) handles.Add(h);
            return true;
        }, 0);
        var paths = handles.Any(h => Class(h) == "CabinetWClass") ? ExplorerPaths() : null;
        return handles.Select(h => Info(h, paths)).OfType<WindowInfo>().ToList();
    }

    public WindowInfo? Get(nint handle)
    {
        if (!IsWindow(handle) || !IsAppWindow(handle)) return null;
        return Info(handle, Class(handle) == "CabinetWClass" ? ExplorerPaths() : null);
    }

    public void Minimize(nint handle) => ShowWindow(handle, SW_SHOWMINNOACTIVE);

    public void Restore(nint handle)
    {
        if (IsIconic(handle)) ShowWindow(handle, SW_SHOWNOACTIVATE);
    }

    public void RemoveTaskbarButton(nint handle) => _taskbar.DeleteTab(handle);

    public void AddTaskbarButton(nint handle) => _taskbar.AddTab(handle);

    public bool Activate(nint handle)
    {
        if (IsIconic(handle)) ShowWindow(handle, SW_RESTORE);
        if (SetForegroundWindow(handle)) return true;
        // The foreground lock: borrow the foreground thread's input state for a moment.
        var foreground = GetForegroundWindow();
        var theirs = GetWindowThreadProcessId(foreground, out _);
        var mine = GetCurrentThreadId();
        if (theirs == 0 || theirs == mine) return false;
        AttachThreadInput(mine, theirs, true);
        try
        {
            BringWindowToTop(handle);
            return SetForegroundWindow(handle);
        }
        finally
        {
            AttachThreadInput(mine, theirs, false);
        }
    }

    public nint Foreground() => GetForegroundWindow();

    public Placement? PlacementOf(nint handle)
    {
        var wp = new WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(handle, ref wp)) return null;
        var r = wp.rcNormalPosition;
        var maximized = wp.showCmd == SW_SHOWMAXIMIZED || (IsIconic(handle) && (wp.flags & WPF_RESTORETOMAXIMIZED) != 0);
        return new Placement(r.Left, r.Top, r.Right, r.Bottom, maximized);
    }

    public void Place(nint handle, Placement placement)
    {
        var wp = new WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(handle, ref wp)) return;
        wp.rcNormalPosition = new RECT { Left = placement.Left, Top = placement.Top, Right = placement.Right, Bottom = placement.Bottom };
        if (IsIconic(handle))
        {
            // Stays minimized (hidden by Spaces); coming back it lands there, maximized when it was.
            wp.showCmd = SW_SHOWMINNOACTIVE;
            wp.flags = placement.Maximized ? wp.flags | WPF_RESTORETOMAXIMIZED : wp.flags & ~WPF_RESTORETOMAXIMIZED;
        }
        else wp.showCmd = placement.Maximized ? SW_SHOWMAXIMIZED : SW_SHOWNOACTIVATE;
        SetWindowPlacement(handle, ref wp);
    }

    public string Screens()
    {
        var screens = new List<string>();
        EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref RECT _, nint _) =>
        {
            var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfoW(monitor, ref info))
            {
                var dpi = GetDpiForMonitor(monitor, 0, out var x, out _) == 0 ? x : 96;
                var r = info.rcMonitor;
                screens.Add($"{r.Left},{r.Top},{r.Right - r.Left},{r.Bottom - r.Top}@{dpi}");
            }
            return true;
        }, 0);
        return string.Join(';', screens.Order(StringComparer.Ordinal));
    }

    public LaunchCommand? LaunchFor(WindowRule rule, WindowInfo? window) => Relaunch.For(rule, window);

    public bool Launch(LaunchCommand command)
    {
        var line = $"\"{command.File}\" {command.Arguments}".TrimEnd();
        try
        {
            if (Environment.IsPrivilegedProcess) return StartAsShellUser(line, command.WorkingDirectory);
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(command.File, command.Arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = command.WorkingDirectory ?? "",
            });
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    public void Close(nint handle) => PostMessage(handle, WM_CLOSE, 0, 0);

    public IReadOnlyList<string> ProjectFolders(LaunchCommand command) => Relaunch.FoldersOf(command);

    public (int Parent, string Exe)? ProcessInfo(int processId) => ProcessEntry(processId);

    public LaunchCommand? BrowserWindow(IReadOnlyList<string> urls) =>
        Relaunch.DefaultBrowser() is { } exe ? new LaunchCommand(exe, "--new-window " + string.Join(' ', urls.Select(u => "\"" + u.Replace("\"", "%22") + "\""))) : null;

    private const string NotificationSettings = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    public string? NotificationApp(WindowInfo window)
    {
        if (AppIdOf(window.Handle) is { Length: > 0 } id) return id;
        // No id on the window: the app's entry in the settings, by its exe's name ("slack" in com.squirrel.slack.slack).
        var stem = Path.GetFileNameWithoutExtension(window.Exe);
        if (stem.Length < 3) return null;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(NotificationSettings);
        return key?.GetSubKeyNames().FirstOrDefault(n => n.Contains(stem, StringComparison.OrdinalIgnoreCase));
    }

    public int? NotificationSetting(string app)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(NotificationSettings + "\\" + app);
        return key?.GetValue("Enabled") is int value ? value : null;
    }

    public void SetNotificationSetting(string app, int? value)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(NotificationSettings + "\\" + app);
        if (value is { } v) key.SetValue("Enabled", v, Microsoft.Win32.RegistryValueKind.DWord);
        else key.DeleteValue("Enabled", throwOnMissingValue: false);
    }

    /// <summary>Where the window is now (screen pixels), to put it back after a drag onto the overlay.</summary>
    public static RECT? Rect(nint handle) => GetWindowRect(handle, out var r) ? r : null;

    public static void MoveTo(nint handle, RECT r) =>
        SetWindowPos(handle, 0, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, SWP_NOZORDER | SWP_NOACTIVATE);

    /// <summary>A window that has (or would have) a taskbar button: visible, not cloaked, not a tool window, an app's own.</summary>
    public static bool IsAppWindow(nint h)
    {
        if (!IsWindowVisible(h) || IsCloaked(h)) return false;
        var ex = (long)GetWindowLongPtr(h, GWL_EXSTYLE);
        var appWindow = (ex & WS_EX_APPWINDOW) != 0;
        if (!appWindow && ((ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_NOACTIVATE) != 0)) return false;
        if (!appWindow && GetWindow(h, GW_OWNER) != 0) return false;
        if (ShellClasses.Contains(Class(h))) return false;
        return Text(h).Length > 0;
    }

    private WindowInfo? Info(nint h, Dictionary<nint, string>? explorerPaths)
    {
        GetWindowThreadProcessId(h, out var pid);
        if (pid == 0) return null;
        if (!_exeByPid.TryGetValue(pid, out var exe))
        {
            exe = ExeOf(pid);
            if (_exeByPid.Count > 500) _exeByPid.Clear();
            _exeByPid[pid] = exe;
        }
        var cls = Class(h);
        string? path = null;
        if (cls == "CabinetWClass") explorerPaths?.TryGetValue(h, out path);
        return new WindowInfo(h, pid, exe, cls, Text(h), IsIconic(h), path);
    }

    /// <summary>Each Explorer window's folder (its first tab), from the Shell's own list of windows.</summary>
    private static Dictionary<nint, string> ExplorerPaths()
    {
        var map = new Dictionary<nint, string>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            foreach (dynamic w in shell.Windows())
            {
                try
                {
                    nint hwnd = (nint)(long)w.HWND;
                    string url = w.LocationURL;
                    if (map.ContainsKey(hwnd) || string.IsNullOrEmpty(url)) continue;
                    map[hwnd] = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : url;
                }
                catch
                {
                    // A window closing while it is read.
                }
            }
        }
        catch
        {
            // No shell (a test machine): Explorer windows are kept by handle only.
        }
        return map;
    }
}
