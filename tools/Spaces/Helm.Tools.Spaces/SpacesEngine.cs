using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using static Helm.Tools.Spaces.Native;

namespace Helm.Tools.Spaces;

/// <summary>What the page and the overlay show of the engine: the focused space and every space's open windows.</summary>
public sealed record EngineSnapshot(string? Focused, IReadOnlyDictionary<string, IReadOnlyList<SpaceWindow>> BySpace,
    IReadOnlyList<WindowInfo> Loose, int Hidden)
{
    public static EngineSnapshot Empty { get; } = new(null, new Dictionary<string, IReadOnlyList<SpaceWindow>>(), [], 0);

    /// <summary>This PC's screen set (the key layouts are kept under).</summary>
    public string Screens { get; init; } = "";

    /// <summary>Per space: when its layout for these screens was saved, and how many closed windows can be reopened.</summary>
    public IReadOnlyDictionary<string, (DateTimeOffset? Layout, int Reopenable)> Extras { get; init; } =
        new Dictionary<string, (DateTimeOffset?, int)>();
}

/// <summary>
/// Spaces' engine: one STA thread with a message loop ("Helm.Spaces") that owns the <see cref="SpacesController"/>.
/// Global hotkeys (Ctrl+Alt+1…9 focus a space, Ctrl+Alt+0 leaves focus) and WinEvents (a window shown, gone, renamed,
/// in front, dragged) arrive there; commands from the UI are queued to it. After every change it publishes an
/// <see cref="EngineSnapshot"/>. Stopping leaves focus first, so no window stays hidden while Helm is closed.
/// </summary>
internal sealed class SpacesEngine : IDisposable
{
    private const int HotkeyBase = 0x5300;
    private readonly ISpaceDirectory _directory;
    private readonly Func<SpacesLocalState> _load;
    private readonly Action<SpacesLocalState> _save;
    private readonly ILogger _logger;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<nint> _hooks = [];
    private Thread? _thread;
    private nint _window;
    private nint _shellWindow;
    private uint _shellMessage;
    private WndProc? _wndProc;
    private WinEventProc? _winEventProc;
    private SpacesController? _controller;
    private Win32Desktop? _desktop;
    private (nint Handle, RECT Rect)? _drag;
    private string? _class;

    public SpacesEngine(ISpaceDirectory directory, Func<SpacesLocalState> load, Action<SpacesLocalState> save, ILogger logger)
    {
        _directory = directory;
        _load = load;
        _save = save;
        _logger = logger;
    }

    /// <summary>Raised on the engine thread after every change.</summary>
    public event Action<EngineSnapshot>? SnapshotChanged;

    /// <summary>A window started being dragged (its handle and title) or the drag ended (0, null); engine thread.</summary>
    public event Action<nint, string?>? WindowDrag;

    /// <summary>Hotkeys Windows refused (another app holds them), for the page to say.</summary>
    public IReadOnlyList<int> RefusedHotkeys { get; private set; } = [];

    public Task StartAsync()
    {
        _thread = new Thread(Run) { Name = "Helm.Spaces", IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        return _started.Task;
    }

    /// <summary>Runs <paramref name="action"/> on the engine thread with the controller.</summary>
    public void Post(Action<SpacesController> action)
    {
        _queue.Enqueue(() =>
        {
            if (_controller is { } c) action(c);
        });
        if (_window != 0) PostMessage(_window, WM_APP, 0, 0);
    }

    /// <summary>The spaces changed (an edit, a sync): rematch windows and publish.</summary>
    public void Refresh() => Post(c => c.Refresh());

    /// <summary>A window was dropped on the overlay's space: it goes back where it was and joins the space.</summary>
    public void Drop(nint handle, string spaceId) => Post(c =>
    {
        if (_drag is { } d && d.Handle == handle) Win32Desktop.MoveTo(handle, d.Rect);
        _drag = null;
        c.AddWindow(spaceId, handle);
    });

    public void Dispose()
    {
        if (_window == 0 || _thread is null) return;
        PostMessage(_window, WM_CLOSE, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(5));
    }

    private void Run()
    {
        try
        {
            _desktop = new Win32Desktop();
            _controller = new SpacesController(_desktop, _directory, _load(), _save, Environment.ProcessId);
            _controller.Changed += Publish;
            CreateWindow();
            RegisterHotkeys();
            // Flashes come through the shell hook, which only top-level windows receive (never shown).
            _shellWindow = CreateWindowEx(0, _class!, "Helm Spaces shell hook", 0, 0, 0, 0, 0, 0, 0, GetModuleHandle(0), 0);
            _shellMessage = RegisterWindowMessage("SHELLHOOK");
            if (_shellWindow != 0) RegisterShellHookWindow(_shellWindow);
            Hook(EVENT_SYSTEM_FOREGROUND);
            Hook(EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND);
            Hook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_SHOW);
            Hook(EVENT_OBJECT_NAMECHANGE);
            _controller.Recover();
            _started.TrySetResult();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Spaces could not start");
            _started.TrySetException(ex);
            return;
        }

        while (GetMessage(out var msg, 0, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    private void CreateWindow()
    {
        var instance = GetModuleHandle(0);
        var cls = _class = "Helm.Spaces." + Environment.ProcessId + "." + Environment.TickCount64;
        _wndProc = WindowProc;
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = cls,
        };
        if (RegisterClassEx(ref wc) == 0) throw new InvalidOperationException("RegisterClassEx failed");
        _window = CreateWindowEx(0, cls, "Helm Spaces", 0, 0, 0, 0, 0, HWND_MESSAGE, 0, instance, 0);
        if (_window == 0) throw new InvalidOperationException("CreateWindowEx failed");
    }

    /// <summary>The keys held with the numbers (RegisterHotKey's modifiers).</summary>
    private uint _modifiers = HotkeyStyles.Modifiers(HotkeyStyles.Default);

    /// <summary>Other keys with the numbers: the old ones are let go, the new ones taken (engine thread).</summary>
    public void SetModifiers(uint modifiers, Action<IReadOnlyList<int>> refused) => Post(_ =>
    {
        for (var i = 0; i <= 9; i++) UnregisterHotKey(_window, HotkeyBase + i);
        _modifiers = modifiers;
        RegisterHotkeys();
        refused(RefusedHotkeys);
    });

    private void RegisterHotkeys()
    {
        var refused = new List<int>();
        for (var n = 0; n <= 9; n++)
            if (!RegisterHotKey(_window, HotkeyBase + n, _modifiers | MOD_NOREPEAT, (uint)(0x30 + n))) refused.Add(n);
        RefusedHotkeys = refused;
        if (refused.Count > 0) _logger.LogWarning("Spaces: number keys {Keys} with modifiers {Modifiers} are held by another app", string.Join(",", refused), _modifiers);
    }

    private void Hook(uint min, uint? max = null)
    {
        _winEventProc ??= OnWinEvent;
        var hook = SetWinEventHook(min, max ?? min, 0, _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook != 0) _hooks.Add(hook);
    }

    private nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == _shellMessage && _shellMessage != 0)
        {
            if ((int)wParam == HSHELL_FLASH && lParam != 0) Safely(() => _controller!.WindowFlashed(lParam));
            return 0;
        }
        switch (msg)
        {
            case WM_HOTKEY:
                var n = (int)wParam - HotkeyBase;
                if (n is >= 0 and <= 9) Safely(() => _controller!.Hotkey(n));
                return 0;
            case WM_APP:
                while (_queue.TryDequeue(out var action)) Safely(action);
                return 0;
            case WM_CLOSE when hwnd == _window:
                Safely(() => _controller?.Leave());
                if (_shellWindow != 0)
                {
                    DeregisterShellHookWindow(_shellWindow);
                    DestroyWindow(_shellWindow);
                    _shellWindow = 0;
                }
                foreach (var h in _hooks) UnhookWinEvent(h);
                _hooks.Clear();
                for (var i = 0; i <= 9; i++) UnregisterHotKey(hwnd, HotkeyBase + i);
                DestroyWindow(hwnd);
                return 0;
            case WM_DESTROY when hwnd == _window:
                _window = 0;
                PostQuitMessage(0);
                return 0;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void OnWinEvent(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || idChild != 0 || hwnd == 0 || _controller is not { } c) return;
        Safely(() =>
        {
            switch (ev)
            {
                case EVENT_OBJECT_SHOW:
                    if (Win32Desktop.IsAppWindow(hwnd)) c.WindowShown(hwnd);
                    break;
                case EVENT_OBJECT_DESTROY:
                    c.WindowGone(hwnd);
                    break;
                case EVENT_OBJECT_NAMECHANGE:
                    c.WindowRenamed(hwnd);
                    break;
                case EVENT_SYSTEM_FOREGROUND:
                    c.WindowActivated(hwnd);
                    break;
                case EVENT_SYSTEM_MOVESIZESTART:
                    if (Win32Desktop.IsAppWindow(hwnd) && Win32Desktop.Rect(hwnd) is { } r)
                    {
                        _drag = (hwnd, r);
                        WindowDrag?.Invoke(hwnd, Text(hwnd));
                    }
                    break;
                case EVENT_SYSTEM_MOVESIZEEND:
                    if (_drag?.Handle == hwnd) WindowDrag?.Invoke(hwnd, null);
                    break;
            }
        });
    }

    private void Publish()
    {
        if (_controller is not { } c) return;
        var spaces = _directory.Spaces;
        var bySpace = spaces.ToDictionary(s => s.Id, s => c.WindowsOf(s.Id));
        bySpace[SpacesController.WindowsSpace] = c.WindowsOf(SpacesController.WindowsSpace);
        SnapshotChanged?.Invoke(new EngineSnapshot(c.Focused, bySpace, c.LooseWindows(), c.HiddenCount)
        {
            Screens = _desktop?.Screens() ?? "",
            Extras = spaces.ToDictionary(s => s.Id, s => (c.LayoutSaved(s.Id), c.Reopenable(s.Id).Count)),
        });
    }

    private void Safely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Spaces engine");
        }
    }
}
