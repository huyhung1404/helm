using Helm.Typing.Tip.Interop;

namespace Helm.Typing.Tip;

/// <summary>
/// Notices a mouse click on the app's thread (a thread mouse hook, in this app only). A word typed as keys is only right
/// as long as the caret stays at its end: after a click the caret may be anywhere, so the word starts over instead of
/// Backspacing into whatever is there now.
/// </summary>
internal static unsafe class MouseWatch
{
    private const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
    private const int WM_NCLBUTTONDOWN = 0x00A1, WM_NCRBUTTONDOWN = 0x00A4, WM_NCMBUTTONDOWN = 0x00A7;

    [ThreadStatic] private static nint _hook;
    [ThreadStatic] private static int _users;
    [ThreadStatic] private static bool _clicked;

    public static void Start()
    {
        if (_users++ > 0) return;
        _clicked = false;
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE, &OnMouse, 0, Native.GetCurrentThreadId());
        if (_hook == 0) Log.Info($"no mouse hook: error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
    }

    public static void Stop()
    {
        if (_users == 0 || --_users > 0) return;
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    /// <summary>Whether a mouse button went down since the last call.</summary>
    public static bool TakeClick()
    {
        var clicked = _clicked;
        _clicked = false;
        return clicked;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint OnMouse(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (int)wParam is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN or WM_NCMBUTTONDOWN)
            _clicked = true;
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }
}
