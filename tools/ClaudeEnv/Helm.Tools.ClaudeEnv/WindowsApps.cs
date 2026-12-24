using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Helm.Tools.ClaudeEnv;

/// <summary>A VS Code window on the desktop.</summary>
public sealed record VsCodeWindow(nint Handle, string Exe, VsCodeWorkspace Workspace);

/// <summary>What Env Switch needs of the running apps (faked in the tests).</summary>
public interface IRunningApps
{
    bool IsRunning(ClaudeSession session);

    void Stop(ClaudeSession session);

    IReadOnlyList<VsCodeWindow> VsCodeWindows();

    /// <summary>Closes the window as its ✕ does and opens its workspace again in the same place.</summary>
    Task ReopenAsync(VsCodeWindow window, Action<string> step, CancellationToken ct);
}

/// <summary>Claude's processes and VS Code's windows on this PC (Win32).</summary>
public sealed partial class WindowsApps(string? vsCodeUserFolder = null, string extraArguments = "") : IRunningApps
{
    /// <summary>How long VS Code may take to close: it asks about unsaved files, and the user answers.</summary>
    private static readonly TimeSpan CloseLimit = TimeSpan.FromMinutes(2), OpenLimit = TimeSpan.FromSeconds(45);

    public bool IsRunning(ClaudeSession session)
    {
        using var process = Find(session);
        return process is not null;
    }

    public void Stop(ClaudeSession session)
    {
        using var process = Find(session);
        try
        {
            // With what it started (its search server, commands it runs): they would be left without it.
            process?.Kill(entireProcessTree: true);
            process?.WaitForExit(5000);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
        {
            if (Find(session) is { } left)
            {
                left.Dispose();
                throw new InvalidOperationException("Đã chuyển cấu hình, nhưng Windows không cho dừng phiên Claude: " + e.Message, e);
            }
        }
    }

    /// <summary>The session's own process, never a later one that got the same id.</summary>
    private static Process? Find(ClaudeSession session)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(session.ProcessId);
        }
        catch (ArgumentException)
        {
            return null;
        }
        try
        {
            if (!process.HasExited && Math.Abs(process.StartTime.ToFileTimeUtc() - session.Started) < TimeSpan.TicksPerSecond) return process;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // Gone meanwhile, or not ours to look at.
        }
        process.Dispose();
        return null;
    }

    public IReadOnlyList<VsCodeWindow> VsCodeWindows()
    {
        var titles = new List<(nint Handle, string Title, string Exe)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, 4 /* GW_OWNER */) != 0 || TextOf(hwnd) is not { Length: > 0 } title) return true;
            // The title first: asking for every window's process costs more.
            if (!title.Contains(" - ", StringComparison.Ordinal)) return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            var exe = ExeOf(pid);
            if (UserFolderOf(exe) is not null) titles.Add((hwnd, title, exe));
            return true;
        }, 0);
        var windows = new List<VsCodeWindow>();
        foreach (var app in titles.GroupBy(t => UserFolderOf(t.Exe)!))
        {
            var known = VsCodeWorkspaces.Read(app.Key);
            foreach (var w in app)
                if (VsCodeWorkspaces.Named(w.Title, known) is { } workspace) windows.Add(new(w.Handle, w.Exe, workspace));
        }
        return windows;
    }

    /// <summary>Where that editor keeps its data; null when the exe is not a VS Code.</summary>
    private string? UserFolderOf(string exe)
    {
        var product = Path.GetFileName(exe).ToLowerInvariant() switch { "code.exe" => "Code", "code - insiders.exe" => "Code - Insiders", "cursor.exe" => "Cursor", _ => null };
        return product is null ? null : vsCodeUserFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), product, "User");
    }

    public async Task ReopenAsync(VsCodeWindow window, Action<string> step, CancellationToken ct)
    {
        var name = window.Workspace.Title;
        var place = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        var placed = GetWindowPlacement(window.Handle, ref place);

        step($"Đang đóng VS Code ({name})…");
        PostMessage(window.Handle, 0x0010 /* WM_CLOSE */, 0, 0);
        var clock = Stopwatch.StartNew();
        while (IsWindow(window.Handle) && IsWindowVisible(window.Handle))
        {
            if (clock.Elapsed > CloseLimit) throw new InvalidOperationException($"Đã chuyển cấu hình, nhưng cửa sổ VS Code {name} chưa đóng nên Helm không mở lại.");
            if (clock.Elapsed > TimeSpan.FromSeconds(4)) step($"VS Code ({name}) chưa đóng: có thể nó đang hỏi lưu file. Đợi thêm {(CloseLimit - clock.Elapsed).TotalSeconds:0} giây…");
            await Task.Delay(200, ct);
        }
        // The last window takes the whole app with it: a new one started too soon would join the one going away.
        await Task.Delay(1500, ct);

        step($"Đang mở lại VS Code ({name})…");
        var arguments = $"{extraArguments} \"{window.Workspace.Path}\"".Trim();
        Start(window.Exe, arguments);
        clock.Restart();
        while (clock.Elapsed < OpenLimit)
        {
            await Task.Delay(400, ct);
            if (VsCodeWindows().FirstOrDefault(w => ProjectFolders.Same(w.Workspace.Path, window.Workspace.Path)) is not { } opened) continue;
            if (placed && place.showCmd != 2 /* minimized */) SetWindowPlacement(opened.Handle, ref place);
            return;
        }
        throw new InvalidOperationException($"Đã chuyển cấu hình và đóng VS Code, nhưng chưa thấy cửa sổ {name} mở lại. Mở tay: {window.Workspace.Path}");
    }

    /// <summary>As the desktop's own user: Helm may run as administrator, VS Code must not because of it.</summary>
    private static void Start(string exe, string arguments)
    {
        if (Environment.IsPrivilegedProcess && StartAsShellUser($"\"{exe}\" {arguments}")) return;
        var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false };
        // Started from a VS Code terminal, these would make the new one run as plain Node.
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("ELECTRON_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("VSCODE_", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(key);
        using var _ = Process.Start(info);
    }

    private static bool StartAsShellUser(string commandLine)
    {
        nint process = 0, shellToken = 0, token = 0;
        try
        {
            if (GetWindowThreadProcessId(GetShellWindow(), out var pid) == 0 || (process = OpenProcess(0x1000, false, pid)) == 0) return false;
            if (!OpenProcessToken(process, 0x2, out shellToken)) return false;
            if (!DuplicateTokenEx(shellToken, 0x1 | 0x2 | 0x8 | 0x80 | 0x100, 0, 2, 1, out token)) return false;
            var startup = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
            if (!CreateProcessWithTokenW(token, 0, null, new StringBuilder(commandLine), 0, 0, null, ref startup, out var started)) return false;
            CloseHandle(started.hThread);
            CloseHandle(started.hProcess);
            return true;
        }
        finally
        {
            foreach (var handle in new[] { token, shellToken, process })
                if (handle != 0) CloseHandle(handle);
        }
    }

    private static string TextOf(nint hwnd)
    {
        var text = new StringBuilder(512);
        GetWindowTextW(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string ExeOf(int pid)
    {
        var process = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (process == 0) return "";
        try
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            return QueryFullProcessImageNameW(process, 0, name, ref size) ? name.ToString() : "";
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private delegate bool EnumProc(nint hwnd, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT { public int length, flags, showCmd, minX, minY, maxX, maxY, left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public nint hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32")] private static extern bool EnumWindows(EnumProc proc, nint data);
    [DllImport("user32")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern nint GetShellWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, StringBuilder text, int max);
    [DllImport("user32", EntryPoint = "PostMessageW")] private static extern bool PostMessage(nint hwnd, uint message, nint w, nint l);
    [DllImport("user32")] private static extern bool GetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT place);
    [DllImport("user32")] private static extern bool SetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT place);
    [DllImport("kernel32")] private static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("advapi32")] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32")] private static extern bool DuplicateTokenEx(nint token, uint access, nint attributes, int level, int type, out nint copy);
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(nint token, uint logon, string? app, StringBuilder commandLine, uint flags, nint environment, string? directory, ref STARTUPINFO startup, out PROCESS_INFORMATION process);
}
