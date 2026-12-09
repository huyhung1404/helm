using System.Runtime.InteropServices;
using Helm.Typing.Tip.Interop;

namespace Helm.Typing.Tip;

/// <summary>
/// Watches mouse buttons going down on the app's thread (a thread mouse hook, in this app only), before the app sees
/// them. When the input method has a word to hand over first (<see cref="Start"/>'s callback returns true), the click
/// is held back and posted again after the word, so the app handles the word before the click.
/// </summary>
internal static unsafe class MouseWatch
{
    private const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
    private const int WM_NCLBUTTONDOWN = 0x00A1, WM_NCRBUTTONDOWN = 0x00A4, WM_NCMBUTTONDOWN = 0x00A7;

    [ThreadStatic] private static nint _hook;
    [ThreadStatic] private static int _users;
    [ThreadStatic] private static Func<bool>? _beforeClick;

    public static void Start(Func<bool> beforeClick)
    {
        _beforeClick = beforeClick;
        if (_users++ > 0) return;
        _hook = Native.SetWindowsHookEx(Native.WH_MOUSE, &OnMouse, 0, Native.GetCurrentThreadId());
        if (_hook == 0) Log.Info($"no mouse hook: error {Marshal.GetLastPInvokeError()}");
    }

    public static void Stop()
    {
        if (_users == 0 || --_users > 0) return;
        if (_hook != 0) Native.UnhookWindowsHookEx(_hook);
        _hook = 0;
        _beforeClick = null;
    }

    [UnmanagedCallersOnly]
    private static nint OnMouse(int code, nint wParam, nint lParam)
    {
        try
        {
            var message = (int)wParam;
            if (code == 0 && message is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN or WM_NCMBUTTONDOWN
                && _beforeClick?.Invoke() == true)
            {
                var info = (Native.MouseHookInfo*)lParam;
                Native.PostAgain(message, info);
                return 1; // the app gets it again, after the word
            }
        }
        catch (Exception ex)
        {
            Log.Error("mouse", ex);
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }
}
