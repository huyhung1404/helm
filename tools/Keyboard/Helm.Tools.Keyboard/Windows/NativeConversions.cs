using Windows.Win32.Foundation;

namespace Helm.Tools.Keyboard.Windows;

internal static class NativeConversions
{
    public static HWND ToHwnd(this nint handle) => new(handle);
}
