using System.Runtime.InteropServices;
using static Helm.Tools.Spaces.Native;

namespace Helm.Tools.Spaces.Tests;

/// <summary>
/// The real Win32 desktop against two windows this test makes (off screen). Off unless HELM_SPACES_WIN32=1: a taskbar
/// button of the test shows for a moment. The desktop it gives Spaces sees only the test's windows and never activates
/// anything, so no other window is touched and the keyboard stays where it is.
/// </summary>
public sealed class Win32DesktopTests(ITestOutputHelper output)
{
    private static readonly bool On = Environment.GetEnvironmentVariable("HELM_SPACES_WIN32") == "1";

    /// <summary>The real desktop, narrowed to the given windows, never activating.</summary>
    private sealed class OnlyThese(IDesktop real, HashSet<nint> mine) : IDesktop
    {
        public IReadOnlyList<WindowInfo> Windows() => real.Windows().Where(w => mine.Contains(w.Handle)).ToList();
        public WindowInfo? Get(nint handle) => mine.Contains(handle) ? real.Get(handle) : null;
        public void Minimize(nint handle) => real.Minimize(Check(handle));
        public void Restore(nint handle) => real.Restore(Check(handle));
        public void RemoveTaskbarButton(nint handle) => real.RemoveTaskbarButton(Check(handle));
        public void AddTaskbarButton(nint handle) => real.AddTaskbarButton(Check(handle));
        public bool Activate(nint handle) => Check(handle) != 0;
        public nint Foreground() => 0;
        public Placement? PlacementOf(nint handle) => real.PlacementOf(Check(handle));
        public void Place(nint handle, Placement placement) => real.Place(Check(handle), placement);
        public string Screens() => real.Screens();
        public LaunchCommand? LaunchFor(WindowRule rule, WindowInfo? window) => null;
        public bool Launch(LaunchCommand command) => false;
        public void Close(nint handle) => real.Close(Check(handle));
        public IReadOnlyList<string> ProjectFolders(LaunchCommand command) => [];
        public LaunchCommand? BrowserWindow(IReadOnlyList<string> urls) => null;
        public (int Parent, string Exe)? ProcessInfo(int processId) => real.ProcessInfo(processId);
        public string? NotificationApp(WindowInfo window) => null;
        public int? NotificationSetting(string app) => null;
        public void SetNotificationSetting(string app, int? value) => throw new InvalidOperationException("tests never touch notification settings");
        private nint Check(nint handle) => mine.Contains(handle) ? handle : throw new InvalidOperationException("not a test window");
    }

    [Fact]
    public async Task Focus_minimizes_the_other_window_and_leave_restores_it()
    {
        if (!On) return;
        var done = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try
            {
                var a = TestWindow("Helm Spaces test A");
                var b = TestWindow("Helm Spaces test B");
                var desktop = new OnlyThese(new Win32Desktop(), [a, b]);
                Assert.Equal(2, desktop.Windows().Count);
                Assert.Equal(Path.GetFileName(Environment.ProcessPath), desktop.Get(a)!.Exe, ignoreCase: true);

                var dir = new FakeDirectory();
                dir.Add("a", 1);
                var c = new SpacesController(desktop, dir, new SpacesLocalState(), _ => { }, ownProcess: -1);
                c.Recover();
                c.AddWindow("a", a);
                c.Focus("a");
                Assert.False(IsIconic(a));
                Assert.True(IsIconic(b));
                c.Leave();
                Assert.False(IsIconic(b));
                DestroyWindow(a);
                DestroyWindow(b);
                done.SetResult(null);
            }
            catch (Exception ex)
            {
                done.SetResult(ex.ToString());
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var problem = await done.Task;
        Assert.True(problem is null, problem);
    }

    [Fact]
    public async Task A_window_goes_back_to_its_place_even_while_minimized()
    {
        if (!On) return;
        var done = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try
            {
                var a = TestWindow("Helm Spaces test place");
                // Minimized from the start: the test window never shows on the screen.
                ShowWindow(a, SW_SHOWMINNOACTIVE);
                var desktop = new Win32Desktop();
                Assert.Matches(@"^-?\d+,-?\d+,\d+,\d+@\d+", desktop.Screens());

                var spot = new Placement(100, 120, 700, 520, false);
                desktop.Place(a, spot);
                Assert.True(IsIconic(a)); // still minimized
                Assert.Equal(spot, desktop.PlacementOf(a));

                var big = spot with { Maximized = true };
                desktop.Place(a, big);
                Assert.True(IsIconic(a));
                Assert.Equal(big, desktop.PlacementOf(a)); // comes back maximized
                DestroyWindow(a);
                done.SetResult(null);
            }
            catch (Exception ex)
            {
                done.SetResult(ex.ToString());
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var problem = await done.Task;
        Assert.True(problem is null, problem);
    }

    /// <summary>Read only: which notification app each open window maps to on this PC, and its stored setting.</summary>
    [Fact]
    public async Task This_pc_s_windows_map_to_notification_apps()
    {
        if (!On) return;
        var lines = new List<string>();
        var thread = new Thread(() =>
        {
            var desktop = new Win32Desktop();
            foreach (var w in desktop.Windows().GroupBy(w => w.Exe).Select(g => g.First()))
            {
                var app = desktop.NotificationApp(w);
                lines.Add($"{w.Exe} -> {app ?? "(none)"} = {(app is null ? "" : desktop.NotificationSetting(app)?.ToString() ?? "default")}");
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await Task.Run(thread.Join, TestContext.Current.CancellationToken);
        foreach (var l in lines) output.WriteLine(l);
    }

    private static WndProc? _proc;

    private static nint TestWindow(string title)
    {
        _proc ??= DefWindowProc;
        var cls = "HelmSpacesTest" + Environment.TickCount64 + title.Length + Random.Shared.Next();
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            hInstance = GetModuleHandle(0),
            lpszClassName = cls,
        };
        RegisterClassEx(ref wc);
        // WS_OVERLAPPEDWINDOW far off every screen, shown without activating.
        var h = CreateWindowEx(0, cls, title, 0x00CF0000, -30000, -30000, 300, 200, 0, 0, wc.hInstance, 0);
        ShowWindow(h, SW_SHOWNOACTIVATE);
        return h;
    }
}
