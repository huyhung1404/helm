using Helm.Tools.Keyboard.Windows;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Helm.Tools.Keyboard.Tests;

public class MessageLoopThreadTests
{
    private static readonly WNDPROC s_hostProc = (hwnd, msg, w, l) => PInvoke.DefWindowProc(hwnd, msg, w, l);

    [Fact]
    public unsafe void StartsInsideHelmThatRegisteredItsOwnLoopWindowFirst()
    {
        // Helm 0.107.0: Helm's own message loops had registered "Helm.MessageLoopWindow" before the tool loaded, the
        // tool's copy asked for the same class name and its engine never started.
        fixed (char* name = "Helm.MessageLoopWindow")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = s_hostProc,
                hInstance = PInvoke.GetModuleHandle((string?)null),
                lpszClassName = name,
            };
            PInvoke.RegisterClassEx(wc); // 0 when an earlier test already did it: the class is there either way
        }

        using var first = new MessageLoopThread("first");
        using var second = new MessageLoopThread("second");

        Assert.NotEqual(0, first.WindowHandle);
        Assert.NotEqual(0, second.WindowHandle);
    }
}
